using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static int DrawGauntletTrial(SoulItem soul, Rectangle body, int y)
    {
        int x = body.X + 14, width = body.Width - 28;
        if (InfoAction(new(x, y + 2, width, 32), "返回成长记忆", Accent, glyph: SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.Memories);
            return body.Bottom;
        }
        y += 45;
        y = InfoBlock("魂域试炼 · 连战", $"在开阔处开始，依次击败 2、3、4 个魂影。每波限时{SoulGauntletTrial.WaveFrames / 60}秒，波间休整{SoulGauntletTrial.RestFrames / 60}秒。留在起点{SoulGauntletTrial.Radius / 16}格内，并继续持用同一枚剑魂。",
            x, y, width, Champagne, SoulGlyph.Blade);
        y = InfoLines("魂影会追击或蓄势突进，可用本魂的主攻和附属攻击击败。首次通关获得称号「破阵者」。",
            x, y, width, InfoQuiet, .7f) + 16;

        var trial = Main.LocalPlayer.GetModPlayer<SoulGauntletTrial>();
        if (trial.Clears > 0)
            y = InfoLines($"破阵者 · 通关 {trial.Clears} 次 · 最快 {SoulGauntletTrial.Seconds(trial.BestFrames)} 秒", x, y, width, Champagne, .75f) + 12;
        if (trial.LastOutcome.Length > 0) y = InfoLines(trial.LastOutcome, x, y, width, InfoWhite, .68f) + 12;
        bool canStart = trial.CanBegin(soul);
        if (trial.Active)
        {
            string phase = trial.Resting ? "休整中" : $"第 {trial.Wave}/{SoulGauntletTrial.Waves} 波 · 剩余 {trial.Remaining} 个魂影";
            y = InfoLines($"{phase} · {trial.SecondsLeft} 秒", x, y, width, Accent, .72f) + 12;
        }
        else if (!canStart)
        {
            string reason = SoulTrialAccess.HasActiveTrial(Main.LocalPlayer) ? "请先结束当前的魂域试炼。" : "请选中已复生并有有效主攻的这枚剑魂。";
            y = InfoLines(reason, x, y, width, InfoQuiet, .68f) + 12;
        }
        if (InfoAction(new(x, y, width, 36), trial.Active ? "退出当前连战" : "在这里开始魂域连战", Accent, trial.Active || canStart, SoulGlyph.Check))
        {
            if (trial.Active) trial.Cancel();
            else if (trial.Begin(soul))
            {
                Toggle(soul);
                Main.playerInventory = false;
                return body.Bottom;
            }
        }
        return y + 48;
    }
}
