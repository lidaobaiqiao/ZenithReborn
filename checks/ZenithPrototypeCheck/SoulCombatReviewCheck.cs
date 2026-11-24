using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulCombatReviewCheck
{
    private static readonly FieldInfo Clock = typeof(Main).GetField("_gameUpdateCount", BindingFlags.NonPublic | BindingFlags.Static);
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static int HeadlessText(TextOriginal original,Rectangle area,Color color,string text,bool dramatic,bool dot) =>
        Main.dedServ ? 100 : original(area,color,text,dramatic,dot);

    // 拆开记录的帧界线，但伤害、源身份及回调均由实际弹体碰撞产生。
    internal static void Run(Action<bool,string> check)
    {
        object oldClock = Clock.GetValue(null);
        var oldOwner=Main.player[0];var oldView=Main.GameViewMatrix;var oldRand=Main.rand;
        int oldMode=Main.netMode,oldLocal=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY;
        Vector2 oldScreen=Main.screenPosition;
        using var text = new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText), [typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(SoulCombatReviewCheck).GetMethod(nameof(HeadlessText),BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            void At(uint frame) => Clock.SetValue(null,frame);
            NPC Target(int index, bool statue=false)
            {
                var npc=new NPC();npc.SetDefaults(NPCID.Zombie);
                npc.whoAmI=index;npc.active=true;npc.life=npc.lifeMax=100000;npc.defense=0;
                npc.Center=new Vector2(680,640);npc.HideStrikeDamage=true;npc.SpawnedFromStatue=statue;
                Main.npc[index]=npc;
                return npc;
            }
            int Hit(Projectile shot,NPC npc)
            {
                int before = npc.life;
                EarlySwordCheck.Hit(shot,npc);
                npc.active=false;
                return before-npc.life;
            }

            var (player,soul)=EarlySwordCheck.Setup(ItemID.IronBroadsword);
            player.position=new Vector2(630,610);
            var review=player.GetModPlayer<SoulCombatReview>();
            At(2000);
            check(review.Begin(soul) && !review.Begin(soul), "同一角色只允许一场记录，重复开始不会重置计时");
            check(review.Progress is { Phase: SoulCombatReviewPhase.Waiting, FramesLeft: 2700 }, "战斗提示从45秒等待首击开始");
            var main = EarlySwordCheck.Native(player,soul);
            check(Hit(main,Target(20,true))>0 && review.Status(soul).Contains("等待"), "雕像敌人的实际伤害不会开始计时");
            At(2150);
            int primary = Hit(main,Target(21));
            var derived=Main.projectile[Projectile.NewProjectile(new EntitySource_Parent(main),main.Center,Vector2.Zero,
                ProjectileID.WoodenArrowFriendly,120,0,player.whoAmI)];
            int extra=Hit(derived,Target(22));
            check(primary>0 && extra>0 && review.Status(soul).Contains("记录中"), "真实主攻和继承来源的附属命中均产生伤害并开始计时");
            check(review.Progress is { Phase: SoulCombatReviewPhase.Recording, FramesLeft: SoulCombatReview.DurationFrames }, "首次有效命中把战斗提示切换为完整20秒倒计时");
            var source=derived.GetGlobalProjectile<SoulSource>();
            source.HostSlot=16;
            check(Hit(derived,Target(23))>0, "缺少实际来源槽的测试弹体仍可能碰撞受伤");
            source.HostSlot=0;
            At(2150+59);
            int sameSecond=Hit(main,Target(26));
            At(2150+60);
            int nextSecond=Hit(main,Target(27));
            At(2150+SoulCombatReview.DurationFrames-1);
            int lastSecond=Hit(main,Target(28));
            review.PostUpdate();
            check(review.IsRunning(soul) && review.Recent(soul).Count==0, "满20秒前一帧不会提交结果");
            At(2150+SoulCombatReview.DurationFrames);
            Hit(derived,Target(24));
            var result=review.Recent(soul).Single();
            long primaryTotal=(long)primary+sameSecond+nextSecond+lastSecond;
            check(!review.IsRunning(soul) && result.Lines.Single()==new SoulCombatReviewLine(0,ItemID.IronBroadsword,primaryTotal,extra,5),
                "末帧之外和无效主槽不计入，真实主攻与附属金额分别记在发射槽");
            bool completedNotice=review.Progress is { Phase: SoulCombatReviewPhase.Completed, FramesLeft: 0 };
            At(2150+SoulCombatReview.DurationFrames+239);
            bool lastNoticeFrame=review.Progress is { Phase: SoulCombatReviewPhase.Completed };
            At(2150+SoulCombatReview.DurationFrames+240);
            check(completedNotice && lastNoticeFrame && review.Progress is null && review.Recent(soul).Count==1,
                "完成提示只显示四秒，结果仍留在配阵笔记");
            check(sameSecond>0 && nextSecond>0 && lastSecond>0 && result.HitSeconds==3 &&
                result.DamagePerSecond==(primaryTotal+extra)/20d && result.PrimaryDamage==primaryTotal && result.DerivedDamage==extra,
                "第0、1、19秒各占一格命中秒数，均伤按完整20秒计算");
            check(result.TargetTypes.SequenceEqual(new[]{(int)NPCID.Zombie}) && result.Build.Single().Weapon==ItemID.IronBroadsword,
                "记录包含真实敌人种类和当时武器配置");

            At(3600);check(review.Begin(soul), "完成后可以开始下一场");
            soul.Hosts[0] = new Item(ItemID.CopperShortsword);
            At(3615);review.PostUpdate();
            check(!review.IsRunning(soul) && review.Status(soul).Contains("配阵") && ReferenceEquals(review.Recent(soul).Single(),result),
                "改动武器中止记录，保留上次完成的结果");
            At(4000);check(review.Begin(soul), "可用另一套实际配阵重新记录");
            var next=EarlySwordCheck.Native(player,soul);
            int later=Hit(next,Target(25));
            At(4000+SoulCombatReview.DurationFrames);review.PostUpdate();
            check(later>0 && review.Recent(soul).Count==2 && review.Recent(soul)[0].Build.Single().Weapon==ItemID.CopperShortsword,
                "不同实战配阵各有独立结果，按最近顺序展示");
            check(review.Begin(soul), "同魂可以再开一场等待记录");
            player.selectedItem=1;review.PostUpdate();
            check(!review.IsRunning(soul) && review.Recent(soul).Count==2, "切走持用剑魂取消当前记录，既有结果保持");
            check(review.Progress is { Phase: SoulCombatReviewPhase.Interrupted } cancelled && cancelled.Message.Contains("切换"),
                "切走持用剑魂在战斗界面显示实际结束原因");
            check(!review.Begin(soul), "未持用剑魂时不能开始这枚剑魂的记录");
            player.selectedItem=0;
            At(6000);check(review.Begin(soul), "可再次开始等待有效命中");
            At(8700);review.PostUpdate();
            check(!review.IsRunning(soul) && review.Status(soul).Contains("超时") && review.Recent(soul).Count==2,
                "无命中等待满45秒后清理当前记录，不产生空成绩");
            check(review.Progress is { Phase: SoulCombatReviewPhase.Interrupted } timeout && timeout.Message.Contains("超时"),
                "超时有明确的战斗提示");
            review.OnEnterWorld();
            check(review.Progress is null && review.Recent(soul).Count==0 && SoulUIPages.Resolve(SoulUIPages.CombatReview,false)==SoulUIPages.CombatReview,
                "重进世界后清理会话样本，页面仍可独立进入");
        }
        finally
        {
            foreach(var projectile in Main.projectile)projectile.active=false;
            foreach(var npc in Main.npc)npc.active=false;
            Clock.SetValue(null,oldClock);Main.player[0]=oldOwner;Main.GameViewMatrix=oldView;Main.rand=oldRand;
            Main.netMode=oldMode;Main.myPlayer=oldLocal;Main.screenPosition=oldScreen;Main.mouseX=oldX;Main.mouseY=oldY;
        }
    }
}
