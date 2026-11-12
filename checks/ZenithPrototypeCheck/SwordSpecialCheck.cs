using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 实际生成主剑/飞刃，再推进生产AI；不以直接调用共享派发代替释放时机验证。
internal static class SwordSpecialCheck
{
    private static readonly int[] subjects=[ItemID.EnchantedSword,ItemID.Starfury,ItemID.BeeKeeper,
        ItemID.TheHorsemansBlade,ItemID.Seedler,ItemID.InfluxWaver,ItemID.TerraBlade,ItemID.StarWrath,ItemID.Meowmere];
    private static (Player P,SoulItem Soul) Setup(int type)
    {
        foreach(var p in Main.projectile)p.active=false;
        foreach(var n in Main.npc)n.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var player=new Player{whoAmI=0,active=true,position=new(1000,1000)};Main.player[0]=player;player.ResetEffects();
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
        int[] hosts=[type,ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade];
        for(int i=0;i<hosts.Length;i++)soul.Hosts[i]=new Item(hosts[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();return(player,soul);
    }
    private static int Shot(int type)=>type switch {
        ItemID.BeeKeeper=>ProjectileID.Bee,ItemID.TheHorsemansBlade=>ProjectileID.FlamingJack,
        ItemID.Seedler=>ProjectileID.SeedlerNut,_=>new Item(type).shoot};
    private static int Number(int type)=>type is ItemID.BeeKeeper or ItemID.StarWrath?3:1;
    private static float Power(int type)=>type is ItemID.EnchantedSword or ItemID.Starfury?.3f:
        type==ItemID.BeeKeeper?.2f:type==ItemID.StarWrath?.4f:.5f;
    private static Projectile[] Children(int type)=>Main.projectile.Where(p=>p.active&&p.type==Shot(type)).ToArray();
    internal static void Run(Action<bool,string> check)
    {
        Console.WriteLine("ZENITH_SPECIAL_SHOOT "+string.Join("; ",subjects.Select(t=>$"{t}:shoot={new Item(t).shoot}")));
        foreach(int type in subjects)
        {
            var (player,soul)=Setup(type);
            if(type==ItemID.BeeKeeper)
                check(SoulTraits.Active(soul).Any(t=>t.Key=="special-"+type&&t.Title=="蜂群"),"养蜂人实际可释放蜜蜂时，图鉴同时显示有效蜂群特性");
            var parent=Main.projectile[soul.EmitBlade(player,soul.Hosts[0],0,5)];
            var native=(SoulBlade)parent.ModProjectile;native.TargetOffset=new(150,0);native.SpecialDamage=100;
            for(int update=0;update<60&&Children(type).Length==0;update++)native.AI();
            var children=Children(type);
            check(children.Length==Number(type),$"实体主剑AI实际生成预期专属射弹：{type}，原版shoot={new Item(type).shoot}，实际{children.Length}");
            check(children.All(p=>p.damage==Math.Max(1,(int)(100*Power(type)))&&p.CritChance==parent.CritChance),"实体专属保留来源伤害与暴击快照");
            VerifySource(children,parent,soul,check);
            for(int update=0;update<20&&parent.active;update++)native.AI();
            check(Children(type).Length==Number(type),"同一实体剑后续AI不重复生成专属能力");

            (player,soul)=Setup(type);var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=5;hand.AimOverride=player.Center+new Vector2(150,0);
            check(hand.Launch(soul),"四把飞刃成员允许材料主剑混编");
            var flying=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).ToArray();
            parent=flying.Single(p=>p.ai[0]==type);var blade=(FlyingBladeShot)parent.ModProjectile;
            for(int age=0;age<FlyingBladeShot.LaunchEaseFrames-1;age++)foreach(var p in flying)p.ModProjectile.AI();
            check(Children(type).Length==0,"飞刃起飞缓入期间不提前生成专属射弹");
            foreach(var p in flying)p.ModProjectile.AI();children=Children(type);
            check(children.Length==Number(type),"混编飞刃在缓入结束时释放一次原专属能力");
            check(children.All(p=>p.damage==Math.Max(1,(int)(blade.Combat.SpecialDamage*Power(type)))),"飞刃专属使用真实主剑伤害快照而非旋转半伤或统一面板");
            VerifySource(children,parent,soul,check);
            for(int age=0;age<16;age++)foreach(var p in flying)p.ModProjectile.AI();
            check(Children(type).Length==Number(type),"同一飞刃旋转/飞行后续更新不重复放出专属射弹");
            if(type is ItemID.EnchantedSword or ItemID.Starfury)
                check(children.All(p=>p.timeLeft<=30&&p.GetGlobalProjectile<SoulSource>().LeashRadius==400),"灵能专属继续保留30帧和400像素限制");
            if(type==ItemID.Starfury)
            {
                Vector2 direction=(hand.AimOverride-children[0].Center).SafeNormalize(Vector2.UnitY);
                check(Vector2.Dot(direction,children[0].velocity.SafeNormalize(Vector2.UnitY))>.9999f,"星怒从修订的出生点正确瞄准目标");
            }
        }
        VerifySupport(check);VerifyRemote(check);
        foreach(var p in Main.projectile)p.active=false;
    }
    private static void VerifySource(Projectile[] children,Projectile parent,SoulItem soul,Action<bool,string> check)
    {
        var source=parent.GetGlobalProjectile<SoulSource>();
        check(children.All(p=>p.owner==parent.owner&&p.DamageType==DamageClass.Melee&&
            p.GetGlobalProjectile<SoulSource>().SoulId==soul.SoulId&&p.GetGlobalProjectile<SoulSource>().SourceWeapon==source.SourceWeapon&&
            p.GetGlobalProjectile<SoulSource>().HostSlot==source.HostSlot&&p.GetGlobalProjectile<SoulSource>().PrimaryOrdinal==source.PrimaryOrdinal),"专属弹幕继承真实魂、原主槽和主攻来源而非提供者支援槽");
        check(children.All(p=>!SoulPrimaryCombat.IsPrimary(p)),"专属射弹仍为衍生攻击，不能递归进入主攻派发");
    }
    private static void VerifySupport(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.WoodenSword);soul.SupportHosts[0]=new Item(ItemID.EnchantedSword);
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=5;hand.AimOverride=player.Center+new Vector2(150,0);hand.Launch(soul);
        var flying=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).ToArray();
        for(int age=0;age<FlyingBladeShot.LaunchEaseFrames;age++)foreach(var p in flying)p.ModProjectile.AI();
        var children=Children(ItemID.EnchantedSword);
        check(children.Length==1,"跨族飞刃保留有效支援专属能力，多个主剑不绕过共用45帧冷却");
        check(children[0].GetGlobalProjectile<SoulSource>().SourceWeapon==ItemID.WoodenSword&&children[0].GetGlobalProjectile<SoulSource>().HostSlot==0,"支援专属的战斗归属仍是实际发射它的主槽");
    }
    private static void VerifyRemote(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.EnchantedSword);var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=5;hand.AimOverride=player.Center+new Vector2(150,0);hand.Launch(soul);
        var flying=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).ToArray();
        Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=1;Main.player[1]=new Player{whoAmI=1,active=true};
        try
        {
            for(int age=0;age<FlyingBladeShot.LaunchEaseFrames+5;age++)foreach(var p in flying)p.ModProjectile.AI();
            check(Children(ItemID.EnchantedSword).Length==0,"旁观端推进飞刃AI不重复创建专属弹幕");
        }
        finally{Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;}
    }
}
