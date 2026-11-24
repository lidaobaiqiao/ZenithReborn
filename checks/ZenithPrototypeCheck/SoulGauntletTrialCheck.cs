using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulGauntletTrialCheck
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
            typeof(SoulGauntletTrialCheck).GetMethod(nameof(HeadlessText), BindingFlags.NonPublic | BindingFlags.Static));
        try
        {
            var (player, soul) = EarlySwordCheck.Setup(ItemID.IronBroadsword);
            Vector2 arena = new(960, 640);
            player.position = arena;
            var trial = player.GetModPlayer<SoulGauntletTrial>();
            var survival = player.GetModPlayer<SoulSurvivalTrial>();
            void At(uint frame) => Clock.SetValue(null, frame);

            At(1000);
            check(!trial.Begin(soul), "未复生时不能开始连战");
            soul.AwakeningMemory = true;
            Main.netMode = NetmodeID.MultiplayerClient;
            check(trial.CanBegin(soul) && !trial.Active && Foes().Length == 0, "客户端可申请连战，未收到快照和实体前不自行生成");
            Main.netMode = NetmodeID.SinglePlayer;
            player.position = new Vector2(0, -100);
            check(!trial.Begin(soul) && !trial.Active && Foes().Length == 0 && trial.LastOutcome.Contains("空间"), "落点无法整波布置时提示换地点且不会生成部分魂影");
            player.position = arena;
            check(survival.Begin(soul) && !trial.Begin(soul), "生存进行中不能开启第二场试炼");
            survival.Cancel();

            check(trial.Begin(soul) && trial.Remaining == 2 && trial.SecondsLeft == 25 && Foes().Length == 2,
                "连战实际生成两只首波NPC并启动限时");
            check(!trial.Begin(soul) && !survival.Begin(soul) && Foes().Length == 2, "连战禁止重复开启和同时进入生存");
            var first = Foes().OrderBy(npc => npc.ai[1]).ToArray();
            check(first[0].lifeMax > first[1].lifeMax && first[1].damage > first[0].damage && first.All(npc => npc.SpawnedFromStatue),
                "首波由不同生命与伤害的追击和突进魂影组成，按试炼目标标记");
            int cooldown = 0;
            var charger = first[1];
            var controller = (SoulGauntletFoe)charger.ModNPC;
            check(!controller.CanHitPlayer(player, ref cooldown), "魂影入场宽限期间无接触伤害");
            for (int i = 0; i < 160; i++) controller.AI();
            check(charger.velocity.Length() > 0 && controller.CanHitPlayer(player, ref cooldown), "入场后实际魂影AI开始追击并允许接触伤害");

            var main = EarlySwordCheck.Native(player, soul);
            int unhurt = first[0].life;
            var foreign = Main.projectile[Projectile.NewProjectile(player.GetSource_Misc("OtherAttack"), first[0].Center, Vector2.Zero,
                ProjectileID.WoodenArrowFriendly, 10000, 0f, player.whoAmI)];
            EarlySwordCheck.Hit(foreign, first[0]);
            check(first[0].life == unhurt, "同角色的无魂来源真实弹体无法伤害试炼魂影");
            var source = main.GetGlobalProjectile<SoulSource>();
            int originalSlot = source.HostSlot;
            source.HostSlot = 16;
            EarlySwordCheck.Hit(main, first[0]);
            check(first[0].life == unhurt, "主攻弹体的失效槽号无法通过连战来源判定");
            source.HostSlot = originalSlot;
            var child = Main.projectile[Projectile.NewProjectile(new EntitySource_Parent(main), first[1].Center, Vector2.Zero,
                ProjectileID.WoodenArrowFriendly, 160, 0f, player.whoAmI)];
            int beforeLoot = Main.item.Count(item => item.active);
            Defeat(main, first[0]);
            check(trial.Remaining == 1 && !first[0].active, "真实主攻致死后只清除已击败魂影");
            Defeat(child, first[1]);
            check(trial.Remaining == 0 && !first[1].active && Main.item.Count(item => item.active) == beforeLoot,
                "真实同魂附属弹体可以击败魂影，整波未产生掉落物");

            At(1090);
            trial.PostUpdate();
            check(trial.Resting && trial.Wave == 1 && Foes().Length == 0, "第一波结束进入独立休整期");
            At(1090 + SoulGauntletTrial.RestFrames - 1);
            trial.PostUpdate();
            check(trial.Resting && trial.SecondsLeft == 1, "休整末帧之前不提前生成下一波");
            At(1090 + SoulGauntletTrial.RestFrames);
            trial.PostUpdate();
            check(!trial.Resting && trial.Wave == 2 && trial.Remaining == 3 && Foes().Min(npc => npc.lifeMax) >= 2600,
                "休整结束后实际生成更强的三个第二波魂影");
            foreach (var foe in Foes()) Defeat(main, foe);
            At(1300);
            trial.PostUpdate();
            At(1300 + SoulGauntletTrial.RestFrames);
            trial.PostUpdate();
            check(trial.Wave == 3 && trial.Remaining == 4 && Foes().Min(npc => npc.lifeMax) >= 3400, "第三波生成四个更强的魂影");
            foreach (var foe in Foes()) Defeat(main, foe);
            At(1500);
            trial.PostUpdate();
            check(!trial.Active && trial.Clears == 1 && trial.BestFrames == 500 && trial.LastOutcome.Contains("破阵者"), "通关记录完整实战及休整用时与称号");

            check(trial.Begin(soul), "通关后可以开启下一场连战");
            At(1500 + SoulGauntletTrial.WaveFrames);
            var late = Foes()[0];
            Defeat(main, late);
            check(late.active && late.life == 1, "波次时间到达后，下一次更新前的命中不能延迟刷新成绩");
            trial.PostUpdate();
            check(!trial.Active && trial.LastOutcome.Contains("超时") && Foes().Length == 0 && trial.Clears == 1, "波次超时后清场且保留已完成成绩");
            trial.Begin(soul);
            var missing = Foes()[0];
            missing.active = false;
            var outsider = new NPC { whoAmI = missing.whoAmI, active = true };
            Main.npc[missing.whoAmI] = outsider;
            trial.PostUpdate();
            check(!trial.Active && trial.LastOutcome.Contains("脱离") && outsider.active && Foes().Length == 0,
                "魂影被非击败移除时终止，清场保留复用其槽号的其他NPC");
            outsider.active = false;
            trial.Begin(soul);
            player.position.X += SoulGauntletTrial.Radius + 1;
            trial.PostUpdate();
            check(!trial.Active && trial.LastOutcome.Contains("离开") && Foes().Length == 0, "玩家越界会清场");
            player.position = arena;
            trial.Begin(soul);
            player.selectedItem = 1;
            trial.PostUpdate();
            check(!trial.Active && trial.LastOutcome.Contains("持用") && Foes().Length == 0, "切离当前剑魂会清场");
            player.selectedItem = 0;
            trial.Begin(soul);
            trial.UpdateDead();
            check(!trial.Active && trial.LastOutcome.Contains("死亡") && Foes().Length == 0, "角色死亡会清场");
            trial.Begin(soul);
            trial.Cancel();
            check(!trial.Active && trial.LastOutcome.Contains("退出") && Foes().Length == 0 && trial.Clears == 1, "主动退出清场且不会重复奖励");

            trial.Begin(soul);
            var tag = new TagCompound();
            trial.SaveData(tag);
            using var stream = new MemoryStream();
            TagIO.ToStream(tag, stream, false);
            stream.Position = 0;
            trial.LoadData(new TagCompound());
            check(trial.Clears == 0 && trial.BestFrames == 0, "旧档缺少连战字段时按无成绩读取");
            trial.LoadData(TagIO.FromStream(stream, false));
            trial.OnEnterWorld();
            check(!trial.Active && Foes().Length == 0 && trial.Clears == 1 && trial.BestFrames == 500 && trial.LastOutcome.Length == 0,
                "角色成绩经过二进制回读保留，进入世界时进行中的连战不恢复");
            check(SoulUIPages.Resolve(SoulUIPages.GauntletTrial, false) == SoulUIPages.GauntletTrial &&
                !SoulUIPages.Navigation.Contains(SoulUIPages.GauntletTrial), "连战独立子页沿用成长记忆入口");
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

    private static NPC[] Foes() => Main.npc.Where(npc => npc.active && npc.ModNPC is SoulGauntletFoe).ToArray();

    private static void Defeat(Projectile projectile, NPC target)
    {
        target.life = 1;
        projectile.active = true;
        EarlySwordCheck.Hit(projectile, target);
    }
}
