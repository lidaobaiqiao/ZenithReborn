using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class FlyingBladeCrossCheck
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var p in Main.projectile)p.active=false;
        foreach(var n in Main.npc)n.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var player=new Player{whoAmI=0,active=true,position=new Vector2(1000,1000)};player.ResetEffects();Main.player[0]=player;
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
        int[] hosts=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,
            ItemID.WoodenSword,ItemID.BorealWoodSword,ItemID.PalmWoodSword,ItemID.RichMahoganySword,ItemID.Starfury,ItemID.CopperShortsword];
        for(int i=0;i<hosts.Length;i++)soul.Hosts[i]=new Item(hosts[i]);
        soul.SupportHosts[0]=new Item(ItemID.IceBlade);player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=10;hand.AimOverride=player.Center+new Vector2(150,0);
        check(hand.Launch(soul),"四把飞刃成员授权混编主剑掷出");
        var shots=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).ToArray();
        check(shots.Length==10&&shots.All(p=>p.GetGlobalProjectile<SoulSource>().HostSlot>=0&&p.GetGlobalProjectile<SoulSource>().PrimaryOrdinal>=0),"所有混编飞刃在生成时取得真实槽位与主攻序号");
        var copper=shots.First(p=>((FlyingBladeShot)p.ModProjectile).HostType==ItemID.CopperShortsword);
        var blade=(FlyingBladeShot)copper.ModProjectile;var source=copper.GetGlobalProjectile<SoulSource>();
        check(source.SourceWeapon==ItemID.CopperShortsword&&source.HostSlot==9&&source.PrimaryOrdinal==9,"飞刃来源位置保持原主槽，不能按齐射节点伪造前四把");
        check(blade.SoulId==source.SoulId&&source.SoulId==soul.SoulId,"飞刃身份与共享来源只有一个真值");
        NPC Target(int slot)
        {
            var n=new NPC();n.SetDefaults(NPCID.Zombie);n.active=true;n.whoAmI=slot;n.life=n.lifeMax=100000;n.HideStrikeDamage=true;
            n.Center=player.Center+new Vector2(150,0);Main.npc[slot]=n;return n;
        }
        var first=Target(20);copper.Center=first.Center;
        var modifiers=first.GetIncomingStrikeModifiers(DamageClass.Melee,1);
        blade.ModifyHitNPC(first,ref modifiers);blade.OnHitNPC(first,default,20);
        check(WoodCombat.HasSalt(first,0,soul.SoulId),"飞刃首击施加当前木质组合的盐蚀");
        check(first.HasBuff(BuffID.Frostburn),"飞刃保留有效冰雪刃支援特性");
        check(Main.projectile.Any(p=>p.active&&p.ModProjectile is OreFlyingSword),"混编矿石主剑的飞刃首击仍能积攒百炼飞剑");
        check(Main.projectile.Count(p=>p.active&&p.ModProjectile is HolyHeavenStar)==1,"神圣天堂不因主剑改用飞刃而失去落星");
        var blessing=player.GetModPlayer<BlessingPlayer>();soul.YujianCharge=0;blessing.PostUpdate();
        check(soul.YujianCharge==1,"飞刃合法主命中仍记录御剑充能，且不自动开启");
        var contribution=first.GetGlobalNPC<WoodCombat>().Contributions[(0,soul.SoulId)];contribution.Time[2]=100;
        int ore=Main.projectile.Count(p=>p.active&&p.ModProjectile is OreFlyingSword);
        modifiers=first.GetIncomingStrikeModifiers(DamageClass.Melee,1);
        blade.ModifyHitNPC(first,ref modifiers);blade.OnHitNPC(first,default,20);
        check(contribution.Time[2]==100,"旋转持续帧不重复刷新首击木质收益");
        check(Main.projectile.Count(p=>p.active&&p.ModProjectile is OreFlyingSword)==ore,"同一飞刃持续帧不补积百炼飞剑");
        var second=Target(21);modifiers=second.GetIncomingStrikeModifiers(DamageClass.Melee,1);
        blade.ModifyHitNPC(second,ref modifiers);blade.OnHitNPC(second,default,20);
        check(WoodCombat.HasSalt(second,0,soul.SoulId),"同一飞刃可以向新根敌人施加一次首击特性");
        check(Main.projectile.Count(p=>p.active&&p.ModProjectile is OreFlyingSword)==ore,"穿过新敌人也不能绕过每把飞刃一次矿石预算");
        int effect=Projectile.NewProjectile(copper.GetSource_FromThis(),first.Center,Vector2.Zero,ModContent.ProjectileType<FlyingBladeMarkBurst>(),0,0,0);
        check(!SoulPrimaryCombat.IsPrimary(Main.projectile[effect]),"带来源的爆发衍生弹幕仍不属于主攻，不能递归派发");
        soul.Hosts[7]=new Item(ItemID.CopperShortsword);
        int native=Projectile.NewProjectile(new SoulPrimarySpawn(player,soul,soul.Hosts[9]),player.Center,Vector2.Zero,
            ModContent.ProjectileType<SoulBlade>(),20,0,0,ItemID.CopperShortsword);
        var nativeSource=Main.projectile[native].GetGlobalProjectile<SoulSource>();
        check(nativeSource.HostSlot==9&&nativeSource.PrimaryOrdinal==9,"首次生成即按真实对象识别重复类型的第十槽，不冒用前四把");
        soul.EnvironmentCollection|=EnvironmentRules.Bit(SwordEnvironment.Caverns);
        soul.SetEnvironmentDomain(SwordEnvironment.Caverns);player.GetModPlayer<EnvironmentPlayer>().RefreshEnvironmentStats();
        source.OnHitNPC(copper,first,default,20);
        var environment=first.GetGlobalNPC<EnvironmentTarget>().Find(0,soul.SoulId);
        check(environment!=null&&environment.Rock==1,"飞刃首击进入共用来源的洞穴环境机制");
        source.OnHitNPC(copper,first,default,20);
        check(environment.Rock==1,"环境主攻收益同一飞刃只记首击，不随旋转帧伤重复积层");
        void RoundTripSource(string id)
        {
            source.SoulId=id;using var stream=new MemoryStream();
            source.SendExtraAI(copper,default,new BinaryWriter(stream));source.SoulId="";stream.Position=0;
            source.ReceiveExtraAI(copper,default,new BinaryReader(stream));
        }
        RoundTripSource("invalid-id");
        check(source.SoulId==""&&blade.SoulId=="","共享来源拒绝非法魂身份，不能覆盖飞刃 GUID 校验");
        RoundTripSource(soul.SoulId);
        check(blade.SoulId==soul.SoulId&&source.HostSlot==9,"合法共享来源网络往返恢复同一身份和真实主槽");
    }
}
