using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulProjectileTrafficCheck
{
    internal static void Run(Action<bool,string> check)
    {
        var quota=new SoulSpawnQuota();var host=new BlessingHost("魂",0,ItemID.CopperShortsword);
        check(Enumerable.Range(0,6).All(_=>quota.Take(host,false,0))&&!quota.Take(host,false,0),"同来源主剑短时突发有界");
        check(quota.Take(host,true,0)&&quota.Take(host with{Slot=1},false,0),"百炼与不同主槽各有有限预算");
        check(!quota.Take(host,false,2)&&quota.Take(host,false,3),"流量令牌按帧恢复而非每个新身份重置");
        check(quota.Take(host,false,603),"长间隔恢复额度");
        quota.Clear();check(quota.Take(host,false,0),"生命周期重置流量状态");
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var player=new Player{whoAmI=0,active=true};Main.player[0]=player;player.ResetEffects();
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;soul.Hosts[0]=new Item(ItemID.CopperShortsword);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        Projectile Remote(int type)
        {var p=new Projectile();p.SetDefaults(type);p.owner=0;p.ai[0]=ItemID.CopperShortsword;p.damage=1;return p;}
        byte[] Source(string id,int slot=0,int type=ItemID.CopperShortsword,int ordinal=0)
        {using var stream=new MemoryStream();using var w=new BinaryWriter(stream);w.Write(id);w.Write(0f);w.Write(type);w.Write(ordinal);w.Write(slot);return stream.ToArray();}
        void Receive(Projectile p,byte[] bytes)
        {using var stream=new MemoryStream(bytes);p.GetGlobalProjectile<SoulSource>().ReceiveExtraAI(p,default,new BinaryReader(stream));}
        Main.netMode=NetmodeID.Server;float oldMax=Netplay.Clients[0].SpamProjectileMax;
        try
        {
            var p=Remote(ModContent.ProjectileType<SoulBlade>());Netplay.Clients[0].SpamProjectile=1;
            Receive(p,Source(soul.SoulId));check(Netplay.Clients[0].SpamProjectile==0,"真实槽位首包只退回本实体一次创建计数");
            Netplay.Clients[0].SpamProjectile=1;Receive(p,Source(soul.SoulId));check(Netplay.Clients[0].SpamProjectile==1,"后续更新不得重复退回洪泛计数");
            p=Remote(ModContent.ProjectileType<SoulBlade>());Receive(p,Source("伪造身份"));check(Netplay.Clients[0].SpamProjectile==1,"伪造魂身份不获得流量额度");
            p=Remote(ModContent.ProjectileType<SoulBlade>());Receive(p,Source(soul.SoulId,10));check(Netplay.Clients[0].SpamProjectile==1,"支援或无效槽不能冒充主攻");
            p=Remote(ModContent.ProjectileType<SoulBlade>());Receive(p,Source(soul.SoulId,-1));check(Netplay.Clients[0].SpamProjectile==1,"负槽号拒绝而非索引数组崩溃");
            p=Remote(ModContent.ProjectileType<SoulBlade>());Receive(p,Source(soul.SoulId,ordinal:1));check(Netplay.Clients[0].SpamProjectile==1,"来源序号必须与真实主槽一致");
            p=Remote(ModContent.ProjectileType<SoulBlade>());p.damage=int.MaxValue;Receive(p,Source(soul.SoulId));check(Netplay.Clients[0].SpamProjectile==1,"异常伤害不获得合法创建额度");
            p=Remote(ProjectileID.EnchantedBeam);Receive(p,Source(soul.SoulId));check(Netplay.Clients[0].SpamProjectile==1,"未登记弹幕保留原版洪泛规则");
            soul.Hosts[0]=new Item(ItemID.EnchantedSword);soul.RefreshStats();
            p=Remote(ModContent.ProjectileType<LivingArmament>());p.ai[0]=0;Netplay.Clients[0].SpamProjectile=1;
            Receive(p,Source(soul.SoulId,type:ItemID.EnchantedSword));
            check(Netplay.Clients[0].SpamProjectile==0&&player.GetModPlayer<SoulProjectileTraffic>().LivingAccepted==1,"剑灵召唤体真实首包通过独立来源配额");
            p=Remote(ProjectileID.EnchantedBeam);Netplay.Clients[0].SpamProjectile=1;Receive(p,Source(soul.SoulId,type:ItemID.EnchantedSword));
            check(Netplay.Clients[0].SpamProjectile==0&&player.GetModPlayer<SoulProjectileTraffic>().LivingAccepted==2,"剑灵原版子弹继承真实主槽并只退一次计数");
            p=Remote(ProjectileID.EnchantedBeam);Netplay.Clients[0].SpamProjectile=1;Receive(p,Source(soul.SoulId,type:ItemID.CopperShortsword));
            check(Netplay.Clients[0].SpamProjectile==1,"剑灵子弹不能使用其他武器的来源");
            p=Remote(ModContent.ProjectileType<LivingArmament>());p.ai[0]=1;Receive(p,Source(soul.SoulId,type:ItemID.EnchantedSword));
            check(Netplay.Clients[0].SpamProjectile==1,"召唤体槽号必须与真实寄宿槽一致");
            p=Remote(ProjectileID.EnchantedBeam);p.damage=int.MaxValue;Receive(p,Source(soul.SoulId,type:ItemID.EnchantedSword));
            check(Netplay.Clients[0].SpamProjectile==1,"剑灵子弹异常伤害仍受原版保护");
            p=Remote(ModContent.ProjectileType<OreFlyingSword>());Receive(p,Source(soul.SoulId,type:ItemID.EnchantedSword));
            check(Netplay.Clients[0].SpamProjectile==1,"剑灵身份不能为其他模组弹体退回流量");
            check(Netplay.Clients[0].SpamProjectileMax==oldMax,"服务器洪泛阈值保持原值");
        }
        finally{Main.netMode=NetmodeID.SinglePlayer;Netplay.Clients[0].SpamProjectile=0;}
    }
}
