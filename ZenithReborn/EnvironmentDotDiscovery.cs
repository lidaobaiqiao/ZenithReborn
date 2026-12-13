using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 只保存当前更新帧的持续伤害参与者；不把混合持续伤害判成某个来源的最后一击。
public sealed class EnvironmentDotDiscovery : GlobalNPC
{
    public override bool InstancePerEntity => true;

    private ulong frame;
    private readonly HashSet<(int Owner, string Soul)> participants = [];

    public override void OnSpawn(NPC npc, Terraria.DataStructures.IEntitySource source)
    {
        participants.Clear();
        frame = Main.GameUpdateCount;
    }

    public static void Capture(NPC npc, int owner, string soulId)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient || npc == null || owner < 0 ||
            owner >= Main.maxPlayers || string.IsNullOrEmpty(soulId)) return;

        // 分节目标的生命扣减和死亡回调落在根节点，参与者也归到同一根节点。
        var state = WoodCombat.Root(npc).GetGlobalNPC<EnvironmentDotDiscovery>();
        if (state.frame != Main.GameUpdateCount)
        {
            state.frame = Main.GameUpdateCount;
            state.participants.Clear();
        }
        state.participants.Add((owner, soulId));
    }

    public static void ReceiveFeedback(BinaryReader reader)
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) return;
        byte[] identity = reader.ReadBytes(16);
        if (identity.Length != 16 || reader.BaseStream.Length - reader.BaseStream.Position < sizeof(int)) return;
        int discovered = reader.ReadInt32() & EnvironmentRules.All;
        if (discovered == 0) return;
        string soulId = new Guid(identity).ToString("N");
        Player player = Main.LocalPlayer;
        for (int slot = 0; slot < 58; slot++)
        {
            if (player.inventory[slot].ModItem is not SoulItem soul || !soul.Attached || soul.SoulId != soulId) continue;
            // 本地玩家的物品由客户端持有。合并服务器确认的新增位，保留本地已有进度及设置。
            soul.EnvironmentCollection |= discovered;
            if (Main.dedServ) return;
            SoulUI.RecordJRealmDiscovery(soul, discovered);
            string names = EnvironmentDiscovery.NewNames(0, discovered);
            if (names.Length > 0) CombatText.NewText(player.Hitbox, new Color(156,233,181), "发现：" + names);
            return;
        }
    }

    public override void OnKill(NPC npc)
    {
        if (EnvironmentDotResolution.IsDeath(npc)) Resolve(npc);
        participants.Clear();
    }

    private void Resolve(NPC npc)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient || frame != Main.GameUpdateCount ||
            npc.friendly || npc.SpawnedFromStatue || npc.lifeMax <= 5) return;

        foreach (var (owner, soulId) in participants)
        {
            if (owner < 0 || owner >= Main.maxPlayers) continue;
            Player player = Main.player[owner];
            if (!player.active || player.dead || player.HeldItem.ModItem is not SoulItem soul ||
                !soul.Attached || soul.SoulId != soulId) continue;

            int slot = player.selectedItem;
            if (slot < 0 || slot >= player.inventory.Length || slot >= 58 ||
                !ReferenceEquals(player.inventory[slot].ModItem, soul)) continue;

            int before = soul.EnvironmentCollection;
            player.GetModPlayer<EnvironmentPlayer>().DiscoverNaturalKill(npc);
            if (Main.netMode == NetmodeID.Server && before != soul.EnvironmentCollection)
            {
                NetMessage.SendData(MessageID.SyncEquipment, -1, -1, null, owner, slot);
                int discovered = soul.EnvironmentCollection & ~before & EnvironmentRules.All;
                if (discovered != 0 && Guid.TryParseExact(soulId, "N", out Guid identity))
                {
                    var packet = ModContent.GetInstance<ZenithReborn>().GetPacket();
                    packet.Write((byte)16);
                    packet.Write(identity.ToByteArray());
                    packet.Write(discovered);
                    packet.Send(owner);
                }
            }
        }
    }
}
