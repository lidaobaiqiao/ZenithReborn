using Microsoft.Xna.Framework;
using MonoMod.RuntimeDetour;
using Terraria;
using Terraria.ID;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 使用实际主攻派发与弹体碰撞覆盖两档各七色、支援、同魂冷却和实心墙。
internal static class PhaseSwordCheck
{
    private static readonly int[] FlyingHelpers=[ItemID.FalconBlade,ItemID.BreakerBlade,ItemID.Cutlass];
    private delegate void HitOriginal(EarlySwordPayload self,Projectile projectile,NPC target,NPC.HitInfo hit,int damage);
    private static Projectile[] Cuts()=>Main.projectile.Where(p=>p.active&&p.ModProjectile is PhaseSwordCut).ToArray();

    internal static void Run(Action<bool,string> check)
    {
        foreach(var rule in PhaseSwordRules.All)
        {
            WeaponCatalogue.TryGet(rule.Type,out var catalogue);
            check(catalogue.Types.Count==7&&catalogue.Types.Select(type=>PhaseSwordRules.TryGet(type,out var style)?style.Color:Color.Transparent).Distinct().Count()==7,
                "七色图鉴组都有独立色调且共用阶段合同："+rule.Name);
            foreach(int variant in catalogue.Types)
            {
                Origin(check,rule,variant,flying:false,support:false);
                Origin(check,rule,variant,flying:true,support:false);
                Origin(check,rule,variant,flying:true,support:true);
            }
        }
        SharedCooldown(check);
        CollisionCourse(check,ItemID.OrangePhaseblade);
        CollisionCourse(check,ItemID.RedPhasesaber);
    }

    private static void Origin(Action<bool,string> check,EarlySwordRule rule,int variant,bool flying,bool support)
    {
        int host=support?ItemID.WoodenSword:variant;
        var (player,soul)=EarlySwordCheck.Setup(flying?[host,..FlyingHelpers]:[host]);
        player.Center=new Vector2(1000,1024);
        if(support){soul.SupportHosts[0]=new Item(variant);soul.RefreshStats();}
        var parent=flying?EarlySwordCheck.Flying(player,soul,host):EarlySwordCheck.Native(player,soul);
        var original=Target(20,player.Center+new Vector2(120,0));
        EarlySwordCheck.Hit(parent,original);
        string label=$"{variant}/{(flying?"飞刃":"实体剑")}/{(support?"支援":"自身")}";
        var cut=Cuts().SingleOrDefault();
        int damage=Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*(support?rule.SupportPower:rule.OwnPower)));
        check(cut!=null&&cut.damage==damage&&cut.ai[2]==variant&&cut.Center==original.Center&&cut.timeLeft==rule.Life,
            "实际首击派发指定色与正确伤害："+label);
        if(cut==null)return;
        var source=cut.GetGlobalProjectile<SoulSource>();
        check(source.SourceWeapon==host&&source.HostSlot==0&&source.SoulId==soul.SoulId&&!SoulPrimaryCombat.IsPrimary(cut),
            "继承实际主槽而非支援颜色身份："+label);
        if(!flying)EarlySwordCheck.RoundTrip(check,cut,rule,player);
    }

    private static void SharedCooldown(Action<bool,string> check)
    {
        var (player,soul)=EarlySwordCheck.Setup(ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhasesaber);
        player.Center=new Vector2(1000,1024);
        for(int slot=0;slot<3;slot++)
        {
            var target=Target(20,player.Center+new Vector2(120,0));
            EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul,slot),target);
            target.active=false;
        }
        check(Cuts().Select(cut=>(int)cut.ai[2]).SequenceEqual([ItemID.RedPhaseblade,ItemID.PurplePhasesaber]),
            "两色陨石光剑共享同档冷却，困难档的冷却独立");

        (player,soul)=EarlySwordCheck.Setup(ItemID.OrangePhaseblade);
        player.Center=new Vector2(1000,1024);
        soul.SupportHosts[0]=new Item(ItemID.GreenPhaseblade);
        soul.SupportHosts[5]=new Item(ItemID.WhitePhasesaber);
        soul.RefreshStats();
        var original=Target(20,player.Center+new Vector2(120,0));
        var invalid=EarlySwordCheck.Native(player,soul);
        ((SoulBlade)invalid.ModProjectile).ThinbladeDisabled=true;
        EarlySwordCheck.Hit(invalid,original);
        check(Cuts().Length==0,"残缺主剑不触发任一档相位能力");
        EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),original);
        check(Cuts().SingleOrDefault()?.ai[2]==ItemID.OrangePhaseblade,"同档优先自身颜色，暂停支援不会派发另一档");
    }

    private static void CollisionCourse(Action<bool,string> check,int variant)
    {
        var (player,soul)=EarlySwordCheck.Setup(variant);
        player.Center=new Vector2(1000,1032);
        var original=Target(20,new Vector2(1112,1032));
        EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),original);
        var cut=Cuts().Single();
        var accepted=new List<int>();
        void Observe(HitOriginal originalHit,EarlySwordPayload self,Projectile projectile,NPC npc,NPC.HitInfo hit,int damage)
        {
            originalHit(self,projectile,npc,hit,damage);
            if(ReferenceEquals(projectile,cut)&&damage>0)accepted.Add(WoodCombat.Root(npc).whoAmI);
        }
        using var hits=new Hook(typeof(EarlySwordPayload).GetMethod(nameof(EarlySwordPayload.OnHitNPC)),(HitOriginal originalHit,EarlySwordPayload self,Projectile projectile,NPC npc,NPC.HitInfo hit,int damage)=>
            Observe(originalHit,self,projectile,npc,hit,damage));
        int originalBefore=original.life;
        var first=Target(21,original.Center+new Vector2(27,0));
        Target(22,original.Center+new Vector2(38,0),first.whoAmI);
        var second=Target(23,original.Center+new Vector2(63,0));
        var behind=Target(24,original.Center+new Vector2(93,0));
        var otherLane=Target(25,original.Center+new Vector2(28,40));
        const int wallX=74, wallY=60;
        var wall=Enumerable.Range(wallY,10).Select(y=>Main.tile[wallX,y]).ToArray();
        var old=wall.Select(tile=>(tile.HasTile,tile.TileType)).ToArray();
        bool oldSolid=Main.tileSolid[TileID.Stone];
        try
        {
            Main.tileSolid[TileID.Stone]=true;
            foreach(var value in wall){var tile=value;tile.HasTile=true;tile.TileType=TileID.Stone;}
            bool crystal=variant==ItemID.RedPhasesaber;
            int windup=crystal?PhaseSwordRules.CrystalWindup+PhaseSwordRules.CrystalTravel+PhaseSwordRules.CrystalTurn:PhaseSwordRules.MeteorWindup;
            bool crossedBounds=false;
            void Advance()
            {
                cut.ModProjectile.AI();
                crossedBounds|=cut.ModProjectile.Colliding(cut.Hitbox,behind.Hitbox)==true||cut.ModProjectile.Colliding(cut.Hitbox,otherLane.Hitbox)==true;
                cut.Damage();
            }
            for(int frame=1;frame<windup;frame++)Advance();
            check(first.life==first.lifeMax&&second.life==second.lifeMax&&original.life==originalBefore,"前摇与晶光出程均未伤敌："+variant);
            int life=PhaseSwordRules.TryGet(variant,out var style)?style.Rule.Life:0;
            for(int frame=windup;frame<=life;frame++)Advance();
            int[] expected=crystal?[second.whoAmI,first.whoAmI]:[first.whoAmI];
            check(accepted.SequenceEqual(expected)&&original.life==originalBefore,
                $"实际受击回调按扫掠方向登记不同主体且不重复计分节：{variant}；主体{string.Join(',',accepted)}");
            check(!crossedBounds&&behind.life==behind.lifeMax&&otherLane.life==otherLane.lifeMax,
                "扫掠碰撞和实际伤害均未越墙或出线："+variant);
        }
        finally
        {
            for(int index=0;index<wall.Length;index++){var tile=wall[index];tile.HasTile=old[index].HasTile;tile.TileType=old[index].TileType;}
            Main.tileSolid[TileID.Stone]=oldSolid;
        }
    }

    private static NPC Target(int index,Vector2 center,int root=-1)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=index;npc.active=true;npc.realLife=root;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.width=npc.height=8;
        npc.knockBackResist=0;npc.HideStrikeDamage=true;npc.Center=center;Main.npc[index]=npc;
        return npc;
    }
}
