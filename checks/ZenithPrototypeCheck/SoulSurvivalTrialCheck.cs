using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulSurvivalTrialCheck
{
    private static readonly FieldInfo Clock = typeof(Main).GetField("_gameUpdateCount", BindingFlags.NonPublic | BindingFlags.Static);
    private delegate int TextOriginal(Rectangle area, Color color, string text, bool dramatic, bool dot);
    private static int HeadlessText(TextOriginal original, Rectangle area, Color color, string text, bool dramatic, bool dot) =>
        Main.dedServ ? 100 : original(area, color, text, dramatic, dot);

    internal static void Run(Action<bool, string> check)
    {
        object oldClock = Clock.GetValue(null);
        var oldPlayer = Main.player[0];
        var oldView = Main.GameViewMatrix;
        var oldRand = Main.rand;
        var oldScreen = Main.screenPosition;
        int oldMode = Main.netMode, oldLocal = Main.myPlayer, oldX = Main.mouseX, oldY = Main.mouseY;
        using var text = new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText), [typeof(Rectangle), typeof(Color), typeof(string), typeof(bool), typeof(bool)]),
            typeof(SoulSurvivalTrialCheck).GetMethod(nameof(HeadlessText), BindingFlags.NonPublic | BindingFlags.Static));
        try
        {
            var (player, soul) = EarlySwordCheck.Setup(ItemID.IronBroadsword);
            player.position = new Vector2(630, 610);
            Vector2 startPosition = player.position;
            var trial = player.GetModPlayer<SoulSurvivalTrial>();
            void At(uint frame) => Clock.SetValue(null, frame);
            const uint roundLength = SoulSurvivalTrial.RoundFrames;

            At(1000);
            check(!trial.Begin(soul), "未复生剑魂不能开启生存试炼");
            soul.AwakeningMemory = true;
            Main.netMode = NetmodeID.MultiplayerClient;
            check(trial.CanBegin(soul) && !trial.Active, "多人本地满足生存试炼的申请条件，活动状态由服务端回执确定");
            Main.netMode = NetmodeID.SinglePlayer;
            check(trial.Begin(soul) && !trial.Begin(soul) && trial.SecondsLeft == 10, "持用已复生剑魂可单人开始三段试炼，重复开启不会重置");
            var main = EarlySwordCheck.Native(player, soul);
            var extra = Main.projectile[Projectile.NewProjectile(new EntitySource_Parent(main), main.Center, Vector2.Zero,
                ProjectileID.WoodenArrowFriendly, 120, 0, player.whoAmI)];
            check(Hit(main, Target(20, statue: true)) > 0 && Hit(extra, Target(21)) > 0 && trial.Hits == 0,
                "雕像敌人与附属真实弹体都造成伤害，但不会计入生存主攻目标");
            check(Hit(main, Target(22, x: 1500)) > 0 && trial.Hits == 0, "起点范围外的敌人受伤也不会计入目标");

            var enemy = Target(20);
            check(Hit(main, enemy) > 0 && Hit(main, enemy) > 0 && trial.Hits == 1, "同一敌人受多次实际主攻伤害只计一个目标");
            check(Hit(main, Target(20, life: 1)) > 0 && trial.Hits == 2, "旧槽中的新敌人及致死主攻可贡献第二个目标");
            double dealt = player.Hurt(PlayerDeathReason.ByNPC(20), 30, 1, dodgeable: false, knockback: 0);
            check(dealt > 0 && player.statLife < 400 && trial.HurtCount == 1, "玩家实际受伤计入当场上限");

            At(1000 + roundLength - 1);
            trial.PostUpdate();
            check(trial.Active && trial.Round == 1 && trial.SecondsLeft == 1 && trial.Clears == 0, "第一段满时前一帧保留当前段和倒计时");
            At(1000 + roundLength);
            var next = EarlySwordCheck.Native(player, soul);
            check(Hit(next, Target(23)) > 0 && trial.Round == 2 && trial.Hits == 1, "段边界同帧的实际命中进入第二段");
            Hit(next, Target(24));
            At(1000 + 2 * roundLength);
            trial.PostUpdate();
            check(trial.Round == 3 && trial.SecondsLeft == 10 && trial.Hits == 0, "每段需要独立的目标，已命中数不向第三段结转");
            Hit(next, Target(25));
            Hit(next, Target(26));
            At(1000 + 3 * roundLength);
            trial.PostUpdate();
            check(!trial.Active && trial.HasTitle && trial.Clears == 1 && trial.BestHurtCount == 1,
                "第三段到时提交一次成绩和永久称号");

            check(trial.Begin(soul), "通关后可以重新挑战");
            At(1000 + 4 * roundLength);
            trial.PostUpdate();
            check(!trial.Active && trial.LastOutcome.Contains("0/2") && trial.Clears == 1, "首段超时且未达命中数时失败，既有成绩保留");
            trial.Begin(soul);
            for (int i = 0; i < SoulSurvivalTrial.HurtLimit; i++) trial.OnHurt(new Player.HurtInfo { Damage = 1 });
            check(trial.Active && trial.HurtCount == SoulSurvivalTrial.HurtLimit, "允许恰好承受上限次数的伤害");
            trial.OnHurt(new Player.HurtInfo { Damage = 1 });
            check(!trial.Active && trial.LastOutcome.Contains("超出"), "超过受伤上限立即失败");
            trial.Begin(soul);
            player.position += new Vector2(SoulSurvivalTrial.Radius + 1, 0);
            trial.PostUpdate();
            check(!trial.Active && trial.LastOutcome.Contains("离开"), "离开起点范围会终止当前试炼");
            player.position = startPosition;
            trial.Begin(soul);
            player.selectedItem = 1;
            trial.PostUpdate();
            check(!trial.Active && trial.LastOutcome.Contains("持用"), "切换持用物会终止当前试炼");
            player.selectedItem = 0;
            trial.Begin(soul);
            trial.UpdateDead();
            check(!trial.Active && trial.LastOutcome.Contains("死亡"), "死亡回调终止当前试炼");
            trial.Begin(soul);
            trial.Cancel();
            check(!trial.Active && trial.LastOutcome.Contains("退出") && trial.Clears == 1, "可主动退出且不会授予成绩");

            trial.Begin(soul);
            var tag = new TagCompound();
            trial.SaveData(tag);
            using var stream = new MemoryStream();
            TagIO.ToStream(tag, stream, false);
            stream.Position = 0;
            trial.LoadData(new TagCompound());
            check(!trial.HasTitle && trial.BestHurtCount == -1, "没有新增字段的旧角色存档无试炼成绩");
            trial.LoadData(TagIO.FromStream(stream, false));
            trial.OnEnterWorld();
            check(!trial.Active && trial.LastOutcome.Length == 0 && trial.Clears == 1 && trial.BestHurtCount == 1 && trial.HasTitle,
                "成绩和称号经过TagIO回读后保留，正在进行的试炼不会恢复");
            check(SoulUIPages.Resolve(SoulUIPages.SurvivalTrial, false) == SoulUIPages.SurvivalTrial &&
                !SoulUIPages.Navigation.Contains(SoulUIPages.SurvivalTrial), "生存试炼从成长记忆进入并保持原主导航");
        }
        finally
        {
            foreach (var projectile in Main.projectile) projectile.active = false;
            foreach (var npc in Main.npc) npc.active = false;
            Clock.SetValue(null, oldClock);
            Main.player[0] = oldPlayer;
            Main.GameViewMatrix = oldView;
            Main.rand = oldRand;
            Main.netMode = oldMode;
            Main.myPlayer = oldLocal;
            Main.screenPosition = oldScreen;
            Main.mouseX = oldX;
            Main.mouseY = oldY;
        }
    }

    private static NPC Target(int index, bool statue = false, int x = 680, int life = 100000)
    {
        var npc = new NPC();
        npc.SetDefaults(NPCID.Zombie);
        npc.whoAmI = index;
        npc.active = true;
        npc.lifeMax = 100000;
        npc.life = life;
        npc.defense = 0;
        npc.Center = new Vector2(x, 640);
        npc.HideStrikeDamage = true;
        npc.SpawnedFromStatue = statue;
        Main.npc[index] = npc;
        return npc;
    }

    private static int Hit(Projectile shot, NPC npc)
    {
        npc.active = true;
        int before = npc.life;
        EarlySwordCheck.Hit(shot, npc);
        npc.active = false;
        return before - npc.life;
    }
}
