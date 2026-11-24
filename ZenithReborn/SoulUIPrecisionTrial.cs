using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static int DrawPrecisionTrial(SoulItem soul, Rectangle body, int y)
    {
        int x = body.X + 14, width = body.Width - 28;
        if (InfoAction(new(x, y + 2, width, 32), "返回成长记忆", Accent, glyph: SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.Memories);
            return body.Bottom;
        }
        y += 45;
        y = InfoBlock("魂域试炼 · 精确御剑", $"在开阔处摆出三座剑靶。每步用新发出的主攻剑击中有金框和箭头的剑靶，通过{SoulPrecisionTrial.Steps}步即可通关。前三步各限时5秒，后三步各限时4秒。全程最多误击{SoulPrecisionTrial.MissLimit}次。",
            x, y, width, Champagne, SoulGlyph.Blade);
        y = InfoLines($"用准星选靶后出剑，须实际击中所选剑靶。实体剑和手掷飞刃均可计分，附属攻击和上一步留下的剑不计。须保持持用同一枚剑魂，留在起点{SoulPrecisionTrial.Radius / 16}格内。首次通关获得「定锋者」。",
            x, y, width, InfoQuiet, .7f) + 16;

        var trial = Main.LocalPlayer.GetModPlayer<SoulPrecisionTrial>();
        if (trial.Clears > 0)
            y = InfoLines($"定锋者 · 通关 {trial.Clears} 次 · 最佳一场误击 {trial.BestMisses} 次、用时 {trial.BestFrames / 60d:0.00} 秒", x, y, width, Champagne, .75f) + 12;
        if (trial.LastOutcome.Length > 0) y = InfoLines(trial.LastOutcome, x, y, width, InfoWhite, .68f) + 12;
        bool canStart = trial.CanBegin(soul);
        if (trial.Active)
            y = InfoLines($"第 {trial.Step}/{SoulPrecisionTrial.Steps} 步 · {trial.TargetNumber} 号靶 · 剩余 {trial.SecondsLeft} 秒", x, y, width, Accent, .72f) + 12;
        else if (!canStart)
        {
            string reason = SoulTrialAccess.HasActiveTrial(Main.LocalPlayer) ? "请先结束当前的魂域试炼。" : "请选中已复生并有有效主攻的这枚剑魂。";
            y = InfoLines(reason, x, y, width, InfoQuiet, .68f) + 12;
        }
        if (InfoAction(new(x, y, width, 36), trial.Active ? "退出精确御剑" : "在这里开始精确御剑", Accent, trial.Active || canStart, SoulGlyph.Check))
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
