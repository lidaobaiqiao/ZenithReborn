using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 原版远端直伤不经过投射物触发器。按来源隔离魂影与剑靶，其他NPC照走原版。
public sealed class SoulTrialCombat : ModSystem
{
    internal static bool AllowsDerivedStrike(NPC target, int player) => target.ModNPC switch
    {
        SoulGauntletFoe foe => foe.AllowsStrike(player),
        SoulPrecisionTarget => false,
        _ => true
    };

    private static bool AllowsRemoteStrike(NPC target, int player) => target.ModNPC switch
    {
        SoulGauntletFoe foe => foe.AllowsStrike(player),
        SoulPrecisionTarget practice => practice.AllowsStrike(player),
        _ => true
    };

    public override bool HijackGetData(ref byte messageType, ref BinaryReader reader, int playerNumber)
    {
        if (Main.netMode != NetmodeID.Server || messageType != MessageID.DamageNPC) return false;
        long position = reader.BaseStream.Position;
        try
        {
            int index = reader.ReadInt16();
            return index >= 0 && index < Main.maxNPCs && Main.npc[index].active && !AllowsRemoteStrike(Main.npc[index], playerNumber);
        }
        catch (EndOfStreamException) { return false; }
        finally { reader.BaseStream.Position = position; }
    }
}
