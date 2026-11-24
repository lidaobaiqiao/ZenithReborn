using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 连接生命周期的隔离反例；真实迟加入、断线和重连由独立三进程场景验收。
internal static class FlyingBladeLifecycleCheck
{
    internal static void Run(Action<bool,string> check)
    {
        var oldOwner=Main.player[0];var oldRand=Main.rand;var oldView=Main.GameViewMatrix;var oldScreen=Main.screenPosition;
        int oldMode=Main.netMode,oldMy=Main.myPlayer;
        try
        {
            int[] hosts=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade];
            var (player,soul)=EarlySwordCheck.Setup(hosts);
            string soulId=soul.SoulId;int damage=soul.BladeDamage(player,soul.Hosts[0]);int[] slots=soul.Active.Select(i=>i.type).ToArray();
            var parent=EarlySwordCheck.Flying(player,soul,ItemID.BluePhaseblade);
            var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=20;npc.active=true;npc.life=npc.lifeMax=1000000;Main.npc[20]=npc;
            var marks=npc.GetGlobalNPC<FlyingBladeMarks>();ulong now=Main.GameUpdateCount;
            for(int i=0;i<3;i++)marks.Ledger.Add(0,soul.SoulId,parent.identity,now,out _,validatedSequence:true);
            marks.Ledger.Add(1,"other-soul",parent.identity+1,now,out _,validatedSequence:true);
            marks.Ledger.Add(1,"other-soul",parent.identity+1,now,out _,validatedSequence:true);
            check(marks.Ledger.Layers(0,soul.SoulId,now)==3&&marks.Ledger.Layers(1,"other-soul",now)==2,"断线前两名玩家的临时印记独立成立");

            var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=5;hand.NextStack=123;
            Main.netMode=NetmodeID.Server;Main.myPlayer=255;hand.PlayerDisconnect();
            check(hand.Loaded==0&&hand.NextStack==0,"断线清空手中蓄刃与下一把计时");
            check(Main.projectile.Where(p=>p.active&&p.owner==0&&p.ModProjectile is FlyingBladeShot).All(p=>((FlyingBladeShot)p.ModProjectile).Retired&&p.damage==0&&!p.friendly&&p.ModProjectile.CanDamage()==false),"断线立即退场全部自有飞刃并停止伤害");
            check(parent.netUpdate,"服务端为断线退场请求真实状态同步");
            check(marks.Ledger.Layers(0,soul.SoulId,now)==0&&marks.Ledger.Layers(1,"other-soul",now)==2,"断线只移除离开玩家的印记，不清除其他玩家");
            check(soul.SoulId==soulId&&soul.BladeDamage(player,soul.Hosts[0])==damage&&soul.Active.Select(i=>i.type).SequenceEqual(slots),"断线处理不改魂身份、逐剑伤害或有效槽位");

            Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=0;player.active=true;hand.Loaded=4;hand.NextStack=88;hand.OnEnterWorld();
            check(hand.Loaded==0&&hand.NextStack==0,"本地重进世界再次清空临时蓄刃");
            int before=Main.projectile.Count(p=>p.active&&p.owner==0&&p.ModProjectile is FlyingBladeShot);
            hand.OnEnterWorld();
            check(Main.projectile.Count(p=>p.active&&p.owner==0&&p.ModProjectile is FlyingBladeShot)==before,"仅重进世界不会自动发射或复活旧刃");
            hand.Loaded=1;hand.AimOverride=player.Center+new Vector2(300,0);
            check(hand.Launch(soul),"重连后仍能经真实Hand入口主动发射新刃");
            var fresh=Main.projectile.Last(p=>p.active&&p.owner==0&&p.ModProjectile is FlyingBladeShot);
            check(!((FlyingBladeShot)fresh.ModProjectile).Retired&&((FlyingBladeShot)parent.ModProjectile).Retired,"新刃正常活动且旧刃保持不可逆退场");
            check(marks.Ledger.Layers(0,soul.SoulId,now)==0,"同魂重连不继承断线前印记层数");
        }
        finally
        {
            foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;
            Main.player[0]=oldOwner;Main.rand=oldRand;Main.GameViewMatrix=oldView;Main.screenPosition=oldScreen;Main.netMode=oldMode;Main.myPlayer=oldMy;
        }
    }
}
