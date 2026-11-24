using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 从实际主攻碰撞取得新攻击，用每帧弹体碰撞验收选靶、墙体和高生命门槛。
internal static class FalconBreakerCheck
{
    private static readonly Vector2 Anchor=new(1112,1032);
    private static readonly int[] FlyingHelpers=[ItemID.Cutlass,ItemID.Keybrand,ItemID.PsychoKnife];

    internal static void Run(Action<bool,string> check)
    {
        foreach(var rule in FalconBreakerRules.All)
            foreach(bool flying in new[]{false,true})
                foreach(bool support in new[]{false,true})
                    Source(check,rule,flying,support);
        WingTargets(check);
        BreakerThreshold(check);
    }

    private static Projectile[] Attacks(EarlySwordKind kind)=>Main.projectile.Where(p=>p.active&&p.GetGlobalProjectile<EarlySwordPayload>().Kind==kind).ToArray();

    private static (Player Player,SoulItem Soul) Loadout(int host,bool flying)
    {
        var (player,soul)=EarlySwordCheck.Setup(flying?[host,..FlyingHelpers]:[host]);
        player.Center=Anchor-new Vector2(120,0);
        return (player,soul);
    }

    private static void Source(Action<bool,string> check,EarlySwordRule rule,bool flying,bool support)
    {
        int host=support?ItemID.WoodenSword:rule.Type;
        var (player,soul)=Loadout(host,flying);
        if(support){soul.SupportHosts[0]=new Item(rule.Type);soul.RefreshStats();}
        var parent=flying?EarlySwordCheck.Flying(player,soul,host):EarlySwordCheck.Native(player,soul);
        var original=Target(20,Vector2.Zero);
        Target(21,new Vector2(64,-16));
        EarlySwordCheck.Hit(parent,original);
        string label=$"{rule.Name}/{(flying?"飞刃":"实体剑")}/{(support?"支援":"自身")}";
        var child=Attacks(rule.Kind).SingleOrDefault();
        int damage=Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*(support?rule.SupportPower:rule.OwnPower)));
        check(child!=null&&child.damage==damage&&child.CritChance==37&&child.Center==Anchor,
            "实际首击派发与伤害快照："+label);
        if(child==null)return;
        var source=child.GetGlobalProjectile<SoulSource>();
        check(source.SoulId==soul.SoulId&&source.SourceWeapon==host&&source.HostSlot==0&&source.PrimaryOrdinal==0&&
            !SoulPrimaryCombat.IsPrimary(child),"保留真实主槽并隔离附属预算："+label);
        if(!flying)EarlySwordCheck.RoundTrip(check,child,rule,player);
    }

    private static void WingTargets(Action<bool,string> check)
    {
        var (player,soul)=Loadout(ItemID.FalconBlade,false);
        var original=Target(20,Vector2.Zero);
        Target(21,new Vector2(15,0),original.whoAmI);
        var nearest=Target(22,new Vector2(65,12));
        var farther=Target(23,new Vector2(-82,-38));
        var parent=EarlySwordCheck.Native(player,soul);
        EarlySwordCheck.Hit(parent,original);
        var wing=Attacks(EarlySwordKind.Falcon).Single();
        check(Math.Abs(wing.ai[2]-Vector2.Distance(nearest.Center,original.Center))<.01f,
            "选取最近可见的其他主体，忽略更近的原目标分节");
        int before=original.life;
        Advance(wing,1);
        check(nearest.life==nearest.lifeMax,"翼迹准备帧没有伤害");
        Advance(wing,12);
        check(original.life==before&&nearest.life<nearest.lifeMax&&farther.life==farther.lifeMax,
            "实际弧斩只命中一个其他主体");

        (player,soul)=Loadout(ItemID.FalconBlade,false);
        original=Target(20,Vector2.Zero);
        var behind=Target(21,new Vector2(83,0));
        WithWall(72,()=>EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),original));
        check(Attacks(EarlySwordKind.Falcon).Length==0,"仅有墙后敌人时不生成追斩，也不消耗冷却");
        var exposed=Target(22,new Vector2(-32,-46));
        EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),original);
        check(Attacks(EarlySwordKind.Falcon).SingleOrDefault() is { } next&&Math.Abs(next.ai[2]-Vector2.Distance(exposed.Center,Anchor))<.01f&&
            behind.life==behind.lifeMax,"无目标的首击没有阻止下一次合法追斩");
    }

    private static void BreakerThreshold(Action<bool,string> check)
    {
        var (player,soul)=Loadout(ItemID.BreakerBlade,false);
        var original=Target(20,Vector2.Zero);
        original.life=original.lifeMax*3/4;
        EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),original);
        check(original.life<original.lifeMax*3/4&&Attacks(EarlySwordKind.Breaker).Length==0,
            "毁灭刃使用首击后的生命比例，跌破75%不触发");
        original.life=original.lifeMax;
        var neighbor=Target(21,new Vector2(-26,0));
        var behind=Target(22,new Vector2(42,0));
        EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),original);
        var fall=Attacks(EarlySwordKind.Breaker).Single();
        int before=original.life,neighborBefore=neighbor.life,behindBefore=behind.life;
        Advance(fall,BreakerFall.ImpactAge-1);
        check(original.life==before&&neighbor.life==neighborBefore,"重刃预警与下落阶段不扣血");
        WithWall(71,()=>
        {
            Advance(fall,1);
            check(fall.ModProjectile.Colliding(fall.Hitbox,behind.Hitbox)==false,"墙后敌人即使在冲击范围内也没有碰撞");
            Advance(fall,7);
        });
        check(original.life<before&&neighbor.life<neighborBefore&&behind.life==behindBefore,
            "实际砸击伤到原主体及一个邻敌，墙后保持安全");
        check(fall.GetGlobalProjectile<EarlySwordPayload>().CanHitNPC(fall,Target(23,new Vector2(-12,0)))==false,
            "重击达到两个不同主体后拒绝第三个");
    }

    private static void Advance(Projectile shot,int frames)
    {
        for(int index=0;index<frames&&shot.active;index++){shot.ModProjectile.AI();shot.Damage();}
    }

    private static NPC Target(int slot,Vector2 offset,int root=-1)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=slot;npc.active=true;npc.realLife=root;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.width=npc.height=8;npc.noGravity=true;
        npc.knockBackResist=0;npc.HideStrikeDamage=true;npc.Center=Anchor+offset;Main.npc[slot]=npc;
        return npc;
    }

    private static void WithWall(int column, Action action)
    {
        var wall=Enumerable.Range(60,10).Select(row=>Main.tile[column,row]).ToArray();
        var old=wall.Select(tile=>(tile.HasTile,tile.TileType)).ToArray();
        bool solid=Main.tileSolid[TileID.Stone];
        try
        {
            Main.tileSolid[TileID.Stone]=true;
            foreach(var part in wall){var tile=part;tile.HasTile=true;tile.TileType=TileID.Stone;}
            action();
        }
        finally
        {
            for(int index=0;index<wall.Length;index++){var tile=wall[index];tile.HasTile=old[index].HasTile;tile.TileType=old[index].TileType;}
            Main.tileSolid[TileID.Stone]=solid;
        }
    }
}
