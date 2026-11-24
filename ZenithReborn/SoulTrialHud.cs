using Terraria;

namespace ZenithReborn;

// 试炼各自提供只读信息，战斗提示层统一安排显示位置。
internal static class SoulTrialHud
{
    internal static bool SuppressMinimap => Main.LocalPlayer.GetModPlayer<SoulPrecisionTrial>().Active;

    internal static SoulBattleHudEntry? Entry()
    {
        var survival = Main.LocalPlayer.GetModPlayer<SoulSurvivalTrial>();
        var gauntlet = Main.LocalPlayer.GetModPlayer<SoulGauntletTrial>();
        var precision = Main.LocalPlayer.GetModPlayer<SoulPrecisionTrial>();
        if (survival.Active)
        {
            int distance = (int)MathF.Ceiling(survival.DistanceFromCenter / 16f);
            int radius = SoulSurvivalTrial.Radius / 16;
            return new($"生存试炼  {survival.Round}/{SoulSurvivalTrial.Rounds}  ·  {survival.SecondsLeft} 秒",
                $"目标 {survival.Hits}/{SoulSurvivalTrial.TargetsRequired}  ·  受伤 {survival.HurtCount}/{SoulSurvivalTrial.HurtLimit}  ·  离起点 {distance}/{radius} 格",
                survival.HurtCount == SoulSurvivalTrial.HurtLimit || distance >= radius - 3);
        }
        if (gauntlet.Active)
        {
            int distance = (int)MathF.Ceiling(gauntlet.DistanceFromCenter / 16f);
            int radius = SoulGauntletTrial.Radius / 16;
            string state = gauntlet.Resting ? $"休整  ·  第 {gauntlet.Wave + 1} 波前" : $"第 {gauntlet.Wave}/{SoulGauntletTrial.Waves} 波  ·  剩余 {gauntlet.Remaining} 个魂影";
            return new($"魂域连战  ·  {gauntlet.SecondsLeft} 秒", $"{state}  ·  离起点 {distance}/{radius} 格",
                distance >= radius - 3 || !gauntlet.Resting && gauntlet.SecondsLeft <= 5);
        }
        if (precision.Active)
        {
            int distance = (int)MathF.Ceiling(precision.DistanceFromCenter / 16f);
            int radius = SoulPrecisionTrial.Radius / 16;
            return new($"精确御剑 {precision.Step}/{SoulPrecisionTrial.Steps}  ·  {precision.TargetNumber} 号靶  ·  {precision.SecondsLeft} 秒",
                $"误击 {precision.Misses}/{SoulPrecisionTrial.MissLimit}  ·  离起点 {distance}/{radius} 格",
                distance >= radius - 3 || precision.SecondsLeft <= 1 || precision.Misses == SoulPrecisionTrial.MissLimit);
        }
        return null;
    }
}
