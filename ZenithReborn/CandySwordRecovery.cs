using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 糖棒剑的回复只走真实拥有端的剑魂治疗入口，预算按次限制。
internal static class CandySwordRecovery
{
    internal static void OnHit(Player player, SoulItem soul, EarlySwordProvider provider, NPC target)
    {
        NPC root = WoodCombat.Root(target);
        if (player.dead || player.statLife >= player.statLifeMax2 || player.HasBuff(BuffID.MoonLeech) ||
            target.SpawnedFromStatue || root.SpawnedFromStatue || root.lifeMax <= 5)
            return;

        var cooldown = player.GetModPlayer<SoulWeaponProcState>();
        if (!cooldown.Ready(soul, provider.Rule.Type, provider.Cooldown, Main.GameUpdateCount)) return;

        float budget = provider.Heal;
        player.GetModPlayer<WoodPlayer>().HealFromSoul(soul, provider.Heal, ref budget);
    }
}
