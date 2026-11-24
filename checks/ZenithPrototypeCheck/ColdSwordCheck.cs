using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 实际主攻和附属碰撞覆盖来源、同魂冷却、分岔、内外圈、分节与实心墙。
internal static class ColdSwordCheck
{
    private static readonly int[] FlyingHelpers=[ItemID.FalconBlade,ItemID.BreakerBlade,ItemID.Cutlass,ItemID.Keybrand];
    private static readonly Vector2 Origin=new(1112,1032);
    private static Projectile[] Children()=>Main.projectile.Where(p=>p.active&&p.ModProjectile is FrostbrandFork or IceSickleField).ToArray();

    internal static void Run(Action<bool,string> check)
    {
        foreach(var rule in ColdSwordRules.All)
        foreach(bool flying in new[]{false,true})
        foreach(bool support in new[]{false,true})
            Source(check,rule,flying,support);
        ForkCollision(check);
        FieldCollision(check);
    }

    private static void Source(Action<bool,string> check,EarlySwordRule rule,bool flying,bool support)
    {
        int host=support?ItemID.WoodenSword:rule.Type;
        var (player,soul)=EarlySwordCheck.Setup(flying?[host,..FlyingHelpers]:[host]);
        player.Center=Origin-new Vector2(112,0);
        if(support){soul.SupportHosts[0]=new Item(rule.Type);soul.RefreshStats();}
        Projectile Parent()=>flying?EarlySwordCheck.Flying(player,soul,host):EarlySwordCheck.Native(player,soul);
        var target=Target(20,Origin);
        Projectile parent=Parent();
        EarlySwordCheck.Hit(parent,target);
        var child=Children().SingleOrDefault();
        string label=$"{rule.Name}/{(flying?"飞刃":"实体剑")}/{(support?"支援":"自身")}";
        int damage=Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*(support?rule.SupportPower:rule.OwnPower)));
        check(child!=null&&child.damage==damage&&child.Center==target.Center&&child.timeLeft==rule.Life,
            "寒霜首击派发真实落点、伤害快照与寿命："+label);
        if(child==null)return;
        var source=child.GetGlobalProjectile<SoulSource>();
        check(source.SourceWeapon==host&&source.HostSlot==0&&source.PrimaryOrdinal==0&&source.SoulId==soul.SoulId&&
              !SoulPrimaryCombat.IsPrimary(child),"寒霜附属继承真实主槽与剑魂，且不递归："+label);
        if(!flying)EarlySwordCheck.RoundTrip(check,child,rule,player);
        parent.active=false;
        EarlySwordCheck.Hit(Parent(),target);
        check(Children().Length==1,"同一剑魂的提供者处于冷却："+label);
    }

    private static Projectile Start(int weapon)
    {
        var (player,soul)=EarlySwordCheck.Setup(weapon);
        player.Center=Origin-new Vector2(112,0);
        var original=Target(20,Origin);
        EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),original);
        return Children().Single();
    }

    private static void ForkCollision(Action<bool,string> check)
    {
        var fork=Start(ItemID.Frostbrand);
        NPC original=Main.npc[20];
        int previousLife=original.life;
        Vector2 low=Vector2.UnitX.RotatedBy(-ColdSwordRules.ForkAngle),high=Vector2.UnitX.RotatedBy(ColdSwordRules.ForkAngle);
        var top=Target(21,Origin+low*54);
        Target(22,Origin+low*66,top.whoAmI);
        var bottom=Target(23,Origin+high*72);
        var behind=Target(24,Origin+low*120);
        var middle=Target(25,Origin+Vector2.UnitX*79);
        WithWall(75,()=>
        {
            bool escaped=false;
            for(int age=1;age<18;age++)
            {
                fork.ModProjectile.AI();
                escaped|=fork.ModProjectile.Colliding(fork.Hitbox,behind.Hitbox)==true||
                    fork.ModProjectile.Colliding(fork.Hitbox,middle.Hitbox)==true;
                fork.Damage();
                if(age<ColdSwordRules.ForkWindup)
                    check(top.life==top.lifeMax&&bottom.life==bottom.lifeMax,"双棱裂锋前摇不造成伤害");
            }
            check(top.life<top.lifeMax&&bottom.life<bottom.lifeMax&&original.life==previousLife,
                "真实双棱分别命中两路目标，并跳过原目标与重复分节");
            check(!escaped&&behind.life==behind.lifeMax&&middle.life==middle.lifeMax,"双棱不打到墙后或分岔之间");
        });
    }

    private static void FieldCollision(Action<bool,string> check)
    {
        var field=Start(ItemID.IceSickle);
        var inside=Target(21,Origin-new Vector2(24,0));
        var outside=Target(22,Origin+new Vector2(0,50));
        var wallTarget=Target(23,Origin+new Vector2(54,0));
        var excess=Target(24,Origin-new Vector2(55,0));
        WithWall(72,()=>
        {
            int firstLife=inside.life;
            bool blocked=false;
            for(int age=1;age<30;age++)
            {
                field.ModProjectile.AI();
                blocked|=field.ModProjectile.Colliding(field.Hitbox,wallTarget.Hitbox)==true;
                field.Damage();
                if(age==ColdSwordRules.FirstPulse-1)
                    check(inside.life==inside.lifeMax&&outside.life==outside.lifeMax,"驻霜回旋预告期间不伤敌");
                if(age==ColdSwordRules.SecondPulse-1)
                {
                    firstLife=inside.life;
                    check(firstLife<inside.lifeMax&&outside.life==outside.lifeMax,"第一圈只命中停在内圈的敌人");
                }
            }
            check(field.Center==Origin&&inside.life==firstLife&&outside.life<outside.lifeMax,
                "镰影停在原落点，第二圈伤及外圈且原主体不重复受击");
            check(!blocked&&wallTarget.life==wallTarget.lifeMax&&excess.life==excess.lifeMax,
                "霜环受实墙截断，两圈共用两个主体预算");
        });
    }

    private static NPC Target(int slot,Vector2 position,int root=-1)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.active=true;npc.whoAmI=slot;npc.realLife=root;
        npc.width=npc.height=8;npc.life=npc.lifeMax=1000000;npc.defense=0;npc.knockBackResist=0;
        npc.HideStrikeDamage=true;npc.Center=position;Main.npc[slot]=npc;
        return npc;
    }

    private static void WithWall(int column,Action action)
    {
        var tiles=Enumerable.Range(59,11).Select(row=>Main.tile[column,row]).ToArray();
        var before=tiles.Select(tile=>(tile.HasTile,tile.TileType)).ToArray();
        bool oldSolid=Main.tileSolid[TileID.Stone];
        try
        {
            Main.tileSolid[TileID.Stone]=true;
            foreach(var handle in tiles){var tile=handle;tile.HasTile=true;tile.TileType=TileID.Stone;}
            action();
        }
        finally
        {
            for(int index=0;index<tiles.Length;index++)
            {var tile=tiles[index];tile.HasTile=before[index].HasTile;tile.TileType=before[index].TileType;}
            Main.tileSolid[TileID.Stone]=oldSolid;
        }
    }
}
