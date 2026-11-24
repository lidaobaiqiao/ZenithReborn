using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static int DrawSurvivalTrial(SoulItem soul, Rectangle body, int y)
    {
        int x = body.X + 14, width = body.Width - 28;
        if (InfoAction(new(x,y+2,width,32), "返回成长记忆", Accent, glyph: SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.Memories);
            return body.Bottom;
        }
        y += 45;
        y = InfoBlock("魂域试炼 · 生存", $"在附近有敌人的地点开始。每段{SoulSurvivalTrial.RoundFrames/60}秒，主攻须命中{SoulSurvivalTrial.TargetsRequired}个不同敌人，连续通过{SoulSurvivalTrial.Rounds}段。整场最多受伤{SoulSurvivalTrial.HurtLimit}次，且要留在起点{SoulSurvivalTrial.Radius/16}格内并继续持用这枚剑魂。",
            x,y,width,Champagne,SoulGlyph.Blade);
        y = InfoLines("目标取自世界中的真实敌人。主攻弹体须有实际主槽，训练假人和雕像敌人不计入。",
            x,y,width,InfoQuiet,.7f)+16;

        var trial = Main.LocalPlayer.GetModPlayer<SoulSurvivalTrial>();
        string score = trial.HasTitle ? $"已获得称号「守域者」 · 通关 {trial.Clears} 次" : "首次通关可获得称号「守域者」。";
        if (trial.BestHurtCount >= 0) score += $" · 最少受伤 {trial.BestHurtCount} 次";
        y = InfoLines(score,x,y,width,Champagne,.75f)+12;
        if (trial.LastOutcome.Length > 0) y = InfoLines(trial.LastOutcome,x,y,width,InfoWhite,.68f)+12;
        if (trial.Active)
            y = InfoLines($"第 {trial.Round}/{SoulSurvivalTrial.Rounds} 段 · {trial.SecondsLeft} 秒 · 命中 {trial.Hits}/{SoulSurvivalTrial.TargetsRequired} · 受伤 {trial.HurtCount}/{SoulSurvivalTrial.HurtLimit}",
                x,y,width,Accent,.72f)+12;
        else if (SoulTrialAccess.HasActiveTrial(Main.LocalPlayer))
            y = InfoLines("请先结束当前的魂域试炼。",x,y,width,InfoQuiet,.68f)+12;
        else if (!trial.CanBegin(soul))
            y = InfoLines("请在背包选中已复生并有有效主攻的这枚剑魂。",x,y,width,InfoQuiet,.68f)+12;
        if (InfoAction(new(x,y,width,36),trial.Active?"退出当前试炼":"在这里开始生存试炼",Accent,trial.Active||trial.CanBegin(soul),SoulGlyph.Check))
        {
            if (trial.Active) trial.Cancel();
            else if (trial.Begin(soul))
            {
                Toggle(soul);
                Main.playerInventory=false;
                return body.Bottom;
            }
        }
        return y+48;
    }
}
