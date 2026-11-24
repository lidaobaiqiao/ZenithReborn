using Terraria;
using Terraria.ID;

namespace ZenithReborn;

internal static class SoulTrialAccess
{
    public static bool CanStart(Player player, SoulItem soul, bool multiplayer = false) =>
        (multiplayer ? Main.netMode == NetmodeID.Server || player.whoAmI == Main.myPlayer :
            Main.netMode == NetmodeID.SinglePlayer && player.whoAmI == Main.myPlayer) &&
        player.active && !player.dead && IsHolding(player, soul) && soul.Active.Any() &&
        !HasActiveTrial(player);

    public static bool HasActiveTrial(Player player) => player.GetModPlayer<SoulSurvivalTrial>().Active ||
        player.GetModPlayer<SoulGauntletTrial>().Active || player.GetModPlayer<SoulPrecisionTrial>().Active;

    public static bool IsHolding(Player player, SoulItem soul) => soul is { Attached: true, Awakened: true } &&
        ReferenceEquals(player.HeldItem.ModItem, soul);
}
