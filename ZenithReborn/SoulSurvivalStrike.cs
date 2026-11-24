using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 服务器收到原版正伤害后才记录近期击中。玩家试炼报告仍须另验剑与敌人的接触。
public sealed class SoulSurvivalStrike : GlobalNPC
{
    public override void HitEffect(NPC npc, NPC.HitInfo hit)
    {
        if (Main.netMode != NetmodeID.Server || hit.Damage <= 0) return;
        int owner = WoodCombat.Root(npc).lastInteraction;
        if (owner >= 0 && owner < Main.maxPlayers && Main.player[owner].active)
            Main.player[owner].GetModPlayer<SoulSurvivalTrial>().ObserveStrike(npc);
    }
}
