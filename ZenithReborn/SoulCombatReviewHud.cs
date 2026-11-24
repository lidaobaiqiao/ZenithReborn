using Terraria;

namespace ZenithReborn;

internal static class SoulCombatReviewHud
{
    internal static SoulBattleHudEntry? Entry()
    {
        if (Main.LocalPlayer.GetModPlayer<SoulCombatReview>().Progress is not { } progress) return null;
        int seconds = (progress.FramesLeft + 59) / 60;
        return progress.Phase switch
        {
            SoulCombatReviewPhase.Waiting => new("实战记录 · 等待首击", $"首次有效命中后开始计时 · 剩余 {seconds} 秒", seconds <= 5),
            SoulCombatReviewPhase.Recording => new("实战记录 · 记录中", $"持续战斗 · 剩余 {seconds} 秒", seconds <= 3),
            SoulCombatReviewPhase.Completed => new("实战记录 · 已完成", "在配阵笔记查看两场结果"),
            SoulCombatReviewPhase.Interrupted => new("实战记录 · 已结束", progress.Message, true),
            _ => null
        };
    }
}
