using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulPrecisionTrialCheck
{
    private static readonly FieldInfo Clock = typeof(Main).GetField("_gameUpdateCount", BindingFlags.NonPublic | BindingFlags.Static);
    private delegate int TextOriginal(Rectangle area, Color color, string text, bool dramatic, bool dot);
    private static int HeadlessText(TextOriginal original, Rectangle area, Color color, string text, bool dramatic, bool dot) =>
        Main.dedServ ? 100 : original(area, color, text, dramatic, dot);

    internal static void Run(Action<bool, string> check)
    {
        object oldClock = Clock.GetValue(null);
        var oldOwner = Main.player[0];
        var oldView = Main.GameViewMatrix;
        var oldRand = Main.rand;
        var oldScreen = Main.screenPosition;
        int oldMode = Main.netMode, oldLocal = Main.myPlayer, oldX = Main.mouseX, oldY = Main.mouseY;
        using var text = new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText), [typeof(Rectangle), typeof(Color), typeof(string), typeof(bool), typeof(bool)]),
            typeof(SoulPrecisionTrialCheck).GetMethod(nameof(HeadlessText), BindingFlags.NonPublic | BindingFlags.Static));
        try
        {
            var (player, soul) = EarlySwordCheck.Setup(ItemID.IronBroadsword, ItemID.Katana);
            Vector2 arena = new(960, 640);
            player.position = arena;
            var precision = player.GetModPlayer<SoulPrecisionTrial>();
            var survival = player.GetModPlayer<SoulSurvivalTrial>();
            var gauntlet = player.GetModPlayer<SoulGauntletTrial>();
            void At(uint frame) => Clock.SetValue(null, frame);
            NPC Focus() => Targets().Single(npc => (int)npc.ai[1] + 1 == precision.TargetNumber);
            NPC Other() => Targets().First(npc => (int)npc.ai[1] + 1 != precision.TargetNumber);

            At(1000);
            check(!precision.Begin(soul), "未复生剑魂不能开启精确御剑");
            soul.AwakeningMemory = true;
            Main.netMode = NetmodeID.MultiplayerClient;
            check(precision.CanBegin(soul) && !precision.Active && Targets().Length == 0, "多人客户端可以申请试炼，但无法自行生成剑靶");
            Main.netMode = NetmodeID.SinglePlayer;
            player.position = new Vector2(0, -100);
            check(!precision.Begin(soul) && Targets().Length == 0 && precision.LastOutcome.Contains("开阔"), "空间不足时不生成部分剑靶");
            player.position = arena;
            check(survival.Begin(soul) && !precision.CanBegin(soul), "生存试炼占用本场入口");
            survival.Cancel();
            var beforeStart = EarlySwordCheck.Native(player, soul);
            check(precision.Begin(soul) && precision.Step == 1 && precision.SecondsLeft == 5 && Targets().Length == 3,
                "精确御剑实际生成三座剑靶，并从第一步开始计时");
            check(!precision.Begin(soul) && !survival.CanBegin(soul) && !gauntlet.CanBegin(soul), "三类试炼共用互斥入口");
            EarlySwordCheck.Hit(beforeStart, Focus());
            check(precision.Step == 1, "开场前发出的实体剑不能替当前步骤得分");
            var miss = AimNative(player, soul, Other());
            EarlySwordCheck.Hit(miss, Other());
            EarlySwordCheck.Hit(miss, Other());
            EarlySwordCheck.Hit(miss, Focus());
            check(precision.Misses == 1 && precision.Step == 1, "同一主攻剑误击只扣一次，也不能再用它击中正确靶");
            var first = AimNative(player, soul, Focus());
            var extra = Main.projectile[Projectile.NewProjectile(new EntitySource_Parent(first), first.Center, Vector2.Zero,
                ProjectileID.WoodenArrowFriendly, 120, 0f, player.whoAmI)];
            EarlySwordCheck.Hit(extra, Focus());
            check(precision.Step == 1 && precision.Misses == 1, "继承合法来源的附属弹体也不会命中剑靶");
            var source = first.GetGlobalProjectile<SoulSource>();
            source.HostSlot = 16;
            EarlySwordCheck.Hit(first, Focus());
            check(precision.Step == 1, "不存在的主槽不能计为有效命中");
            var previousShot = AimNative(player, soul, Focus());
            EarlySwordCheck.Hit(previousShot, Other());
            check(precision.Misses == 1 && precision.Step == 1, "瞄对靶时先碰到其他靶不会算误击");
            int firstNumber = precision.TargetNumber;
            At(1050);
            int firstFrames = FlyNative(player, soul, Focus(), precision);
            check(firstFrames > 0 && precision.Step == 2 && precision.TargetNumber != firstNumber && Targets().All(npc => npc.life == npc.lifeMax),
                "瞄准后由实体剑原生轨迹实际撞中目标，并标亮另一座剑靶");
            EarlySwordCheck.Hit(previousShot, Focus());
            check(precision.Step == 2 && precision.Misses == 1, "同一步的其他旧剑不能在目标更换后误判或续分");
            At(1100);
            var hand = player.GetModPlayer<FlyingBladeHand>();
            hand.Loaded = 1;
            Aim(Focus());
            check(hand.Launch(soul), "已配置的飞刃族通过真实掷刃入口生成主攻飞刃");
            var flying = Main.projectile.Single(p => p.active && p.ModProjectile is FlyingBladeShot);
            int flyingFrames = FlyProjectile(flying, precision, moveByVelocity: true);
            check(flyingFrames > 0 && precision.Step == 3 && precision.Misses == 1, "实际手掷飞刃轨迹命中标记靶并推进同一试炼");
            for (int step = 3; step <= SoulPrecisionTrial.Steps; step++)
            {
                At((uint)(1000 + 50 * step));
                int number = precision.TargetNumber;
                int attempts = 0;
                while (precision.Active && precision.Step == step && attempts < 4)
                {
                    attempts++;
                    FlyNative(player, soul, Focus(), precision);
                }
                Console.WriteLine($"精确御剑轨迹复核 第{step}步 {number}号靶 尝试{attempts}次 误击{precision.Misses}次");
                check(step == SoulPrecisionTrial.Steps ? !precision.Active : precision.Step == step + 1 && precision.SecondsLeft == 4,
                    $"第{step}步由新出剑实际命中结算，后三步各限时4秒，靶号{number}，当前步{precision.Step}");
            }
            check(precision.Clears == 1 && precision.BestMisses == 1 && precision.BestFrames == 300 &&
                precision.LastOutcome.Contains("定锋者") && Targets().Length == 0, "六步结束后记通关成绩与称号并清除剑靶");

            check(precision.Begin(soul), "通关后能重新布置剑靶");
            for (int step = 1; step <= SoulPrecisionTrial.Steps; step++)
            {
                At((uint)(1300 + 60 * step));
                EarlySwordCheck.Hit(AimNative(player, soul, Focus()), Focus());
            }
            check(precision.Clears == 2 && precision.BestMisses == 0 && precision.BestFrames == 360, "最佳成绩优先比较误击，再比较同场用时");
            At(2000);
            precision.Begin(soul);
            At(2300);
            EarlySwordCheck.Hit(AimNative(player, soul, Focus()), Focus());
            precision.PostUpdate();
            check(!precision.Active && precision.LastOutcome.Contains("超时") && Targets().Length == 0, "步骤时限到达后禁止压线续分并彻底清场");
            precision.Begin(soul);
            for (int i = 0; i <= SoulPrecisionTrial.MissLimit; i++) EarlySwordCheck.Hit(AimNative(player, soul, Other()), Other());
            check(!precision.Active && precision.LastOutcome.Contains("误击超过") && Targets().Length == 0 && precision.Clears == 2,
                "三次独立误击导致失败，既有成绩保留");
            precision.Begin(soul);
            player.position.X += SoulPrecisionTrial.Radius + 1;
            precision.PostUpdate();
            check(!precision.Active && precision.LastOutcome.Contains("离开") && Targets().Length == 0, "越界会终止当前步骤并清场");
            player.position = arena;
            precision.Begin(soul);
            player.selectedItem = 1;
            precision.PostUpdate();
            check(!precision.Active && precision.LastOutcome.Contains("持用") && Targets().Length == 0, "换出剑魂会终止当前步骤并清场");
            player.selectedItem = 0;
            precision.Begin(soul);
            precision.Cancel();
            check(!precision.Active && precision.LastOutcome.Contains("退出") && Targets().Length == 0, "可以主动退出或再次摆靶");
            precision.Begin(soul);
            var tag = new TagCompound();
            precision.SaveData(tag);
            using var stream = new MemoryStream();
            TagIO.ToStream(tag, stream, false);
            stream.Position = 0;
            precision.LoadData(new TagCompound());
            check(precision.Clears == 0 && precision.BestMisses == -1 && precision.BestFrames == 0, "没有新增成绩字段的角色档兼容读取");
            precision.LoadData(TagIO.FromStream(stream, false));
            precision.OnEnterWorld();
            check(!precision.Active && precision.Clears == 2 && precision.BestMisses == 0 && precision.BestFrames == 360 && Targets().Length == 0,
                "TagIO重新载入保留最佳那一次记录，进行中的试炼不恢复");
            check(SoulUIPages.Resolve(SoulUIPages.PrecisionTrial, false) == SoulUIPages.PrecisionTrial &&
                !SoulUIPages.Navigation.Contains(SoulUIPages.PrecisionTrial), "精确御剑从成长记忆进入独立子页");
        }
        finally
        {
            foreach (var projectile in Main.projectile) projectile.active = false;
            foreach (var npc in Main.npc) npc.active = false;
            Clock.SetValue(null, oldClock);
            Main.player[0] = oldOwner;
            Main.GameViewMatrix = oldView;
            Main.rand = oldRand;
            Main.netMode = oldMode;
            Main.myPlayer = oldLocal;
            Main.screenPosition = oldScreen;
            Main.mouseX = oldX;
            Main.mouseY = oldY;
        }
    }

    private static NPC[] Targets() => Main.npc.Where(npc => npc.active && npc.ModNPC is SoulPrecisionTarget).ToArray();

    private static void Aim(NPC target)
    {
        Main.mouseX = (int)target.Center.X;
        Main.mouseY = (int)target.Center.Y;
    }

    private static Projectile AimNative(Player player, SoulItem soul, NPC target)
    {
        Aim(target);
        return EarlySwordCheck.Native(player, soul);
    }

    private static int FlyNative(Player player, SoulItem soul, NPC target, SoulPrecisionTrial precision) =>
        FlyProjectile(AimNative(player, soul, target), precision, moveByVelocity: false);

    private static int FlyProjectile(Projectile shot, SoulPrecisionTrial trial, bool moveByVelocity)
    {
        int step = trial.Step;
        for (int i = 0; i < 160 && shot.active; i++)
        {
            shot.ModProjectile.AI();
            if (!shot.active) break;
            if (moveByVelocity) shot.position += shot.velocity;
            shot.Damage();
            if (!trial.Active || trial.Step != step) return i + 1;
        }
        return 0;
    }
}
