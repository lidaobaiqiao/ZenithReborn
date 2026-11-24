using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class FlyingBladeMarkCheck
{
    internal static void Run(Action<bool,string> check)
    {
        var ledger=new FlyingBladeMarkLedger();
        for(int i=0;i<4;i++)check(ledger.Add(0,"a",i,0,out bool burst)&&!burst,"五层前只积印，不提前爆发");
        check(ledger.Layers(0,"a",0)==4,"前四层准确累计");
        check(!ledger.Add(0,"a",0,0,out _),"同一飞刃同一时刻的重复命中被拒绝");
        check(ledger.Add(1,"a",0,0,out _)&&ledger.Layers(0,"a",0)==4,"不同玩家不共用印记层数");
        check(ledger.Add(0,"b",0,0,out _)&&ledger.Layers(0,"b",0)==1,"不同剑魂不共用印记层数");
        check(ledger.Add(0,"a",4,0,out bool triggered)&&triggered&&ledger.Layers(0,"a",0)==0,"第五层消耗全部层数并触发一次爆发");
        check(!ledger.Add(0,"a",5,29,out _),"爆发冷却内不重新积层");
        check(ledger.Add(0,"a",5,30,out _)&&ledger.Layers(0,"a",30)==1,"冷却到期精确恢复积层");
        check(ledger.Add(0,"a",6,210,out _)&&ledger.Layers(0,"a",210)==1,"三秒未续层后旧印记过期");
        ledger.Clear();check(ledger.Layers(0,"a",0)==0,"敌人重生清空旧账本");

        foreach(var projectile in Main.projectile)projectile.active=false;
        foreach(var npc in Main.npc)npc.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var player=new Player{whoAmI=0,active=true,position=new Vector2(1000,1000)};player.ResetEffects();Main.player[0]=player;
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
        for(int i=0;i<10;i++)soul.Hosts[i]=new Item(FlyingBladeFamily.Weapons[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        check(FlyingBladeFamily.Rapid(soul)&&FlyingBladeFamily.Crescendo(soul)&&FlyingBladeFamily.StackFrames(soul)==12,"十把武器获得流刃与裂印，蓄刃间隔十二帧");
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=5;hand.AimOverride=player.Center+new Vector2(300,0);
        hand.Launch(soul);
        var blades=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).ToArray();
        check(blades.Length==5&&blades.All(p=>((FlyingBladeShot)p.ModProjectile).MarkTier==2&&((FlyingBladeShot)p.ModProjectile).SoulId==soul.SoulId),"齐射携带实际剑魂身份和十把阶位快照");
        NPC Target(int slot,int x)
        {
            var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.active=true;npc.whoAmI=slot;
            npc.Center=player.Center+new Vector2(x,0);npc.life=npc.lifeMax=100000;npc.defense=0;npc.HideStrikeDamage=true;Main.npc[slot]=npc;return npc;
        }
        var primary=Target(20,300);var near=Target(21,350);var far=Target(22,650);
        int before=primary.life;
        foreach(var blade in blades){blade.Center=primary.Center;check(FlyingBladeMarks.Execute(blade,primary),"真实来源飞刃通过印记入口");}
        check(primary.life<before&&near.life<100000&&far.life==100000,"第五个真实飞刃触发范围伤害，范围外敌人不受影响");
        check(Main.projectile.Count(p=>p.active&&p.ModProjectile is FlyingBladeMarkBurst)==1,"一次满层只生成一个无伤害表现弹幕");
        var effect=Main.projectile.First(p=>p.active&&p.ModProjectile is FlyingBladeMarkBurst);
        check(effect.ModProjectile.CanDamage()==false&&effect.damage==0,"爆发表现自身不能递归命中或叠印");
        var mark=primary.GetGlobalNPC<FlyingBladeMarks>();
        check(mark.Ledger.Layers(0,soul.SoulId,Main.GameUpdateCount)==0,"爆发完成后层数归零");
        effect.active=false;
        mark.Ledger.Clear();
        try
        {
            Main.netMode=NetmodeID.Server;Main.myPlayer=Main.maxPlayers;
            check(blades.All(blade=>FlyingBladeMarks.Execute(blade,primary)),"专服可替远端拥有者清算五层印记");
            var remote=Main.projectile.Single(p=>p.active&&p.ModProjectile is FlyingBladeMarkBurst);
            check(remote.owner==Main.maxPlayers&&((FlyingBladeMarkBurst)remote.ModProjectile).SourcePlayer==player.whoAmI&&
                remote.ai[0]==((FlyingBladeShot)blades[^1].ModProjectile).HostType&&remote.ai[1]==2&&remote.damage==0,
                "专服爆发使用独立网络拥有者，首包保留来源玩家、宿主、十把阶位与零伤害");
        }
        finally{Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;}
        Main.netMode=NetmodeID.MultiplayerClient;
        check(!FlyingBladeMarks.Execute(blades[0],primary),"联机客户端不能直接执行印记伤害");
        Main.netMode=NetmodeID.SinglePlayer;
        ((FlyingBladeShot)blades[0].ModProjectile).SoulId=Guid.NewGuid().ToString("N");
        check(!FlyingBladeMarks.Execute(blades[0],primary),"不存在的剑魂身份不能借用当前武器触发印记");
    }
}
