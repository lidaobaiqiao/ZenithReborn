using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

internal enum SoulSurvivalOutcome : byte { None, Unavailable, Cancelled, Dead, HeldChanged, Away, HurtLimit, MissedTargets, Cleared }
internal enum SoulTrialMode { Survival, Gauntlet, Precision }

internal readonly record struct SoulSurvivalSnapshot(long Attempt, int Round, int Hits, int Hurts, int Frames, Vector2 Origin, SoulSurvivalOutcome Outcome)
{
    public bool Active => Attempt > 0 && Outcome == SoulSurvivalOutcome.None;
    public bool Valid => Attempt >= 0 && Round is >= 1 and <= SoulSurvivalTrial.Rounds && Hits is >= 0 and <= SoulSurvivalTrial.TargetsRequired &&
        Hurts is >= 0 and <= SoulSurvivalTrial.HurtLimit + 1 && Frames is >= 0 and <= SoulSurvivalTrial.RoundFrames &&
        float.IsFinite(Origin.X) && float.IsFinite(Origin.Y) && Outcome <= SoulSurvivalOutcome.Cleared &&
        (Attempt > 0 || Outcome == SoulSurvivalOutcome.Unavailable) &&
        (Outcome != SoulSurvivalOutcome.Cleared || Round == SoulSurvivalTrial.Rounds && Hits == SoulSurvivalTrial.TargetsRequired && Hurts <= SoulSurvivalTrial.HurtLimit);
}

// 客户端请求只携带选择与实际事件标识，服务器从连接确定玩家。试炼状态仅回给本人。
internal static class SoulTrialNetwork
{
    internal const byte Action = 17;
    private enum Traffic : byte { StartSurvival, CancelSurvival, SurvivalHit, SurvivalState, StartGauntlet, CancelGauntlet, GauntletState,
        StartPrecision, CancelPrecision, PrecisionHit, PrecisionState }

    private static ModPacket Create(Traffic traffic)
    {
        var packet = ModContent.GetInstance<ZenithReborn>().GetPacket();
        packet.Write(Action);
        packet.Write((byte)traffic);
        return packet;
    }

    public static bool RequestStart(SoulItem soul, SoulTrialMode mode = SoulTrialMode.Survival)
    {
        if (!Guid.TryParseExact(soul.SoulId, "N", out Guid id)) return false;
        var packet = Create(mode switch { SoulTrialMode.Gauntlet => Traffic.StartGauntlet, SoulTrialMode.Precision => Traffic.StartPrecision, _ => Traffic.StartSurvival });
        packet.Write(id.ToByteArray());
        packet.Send();
        return true;
    }

    public static void RequestCancel(long attempt, SoulTrialMode mode = SoulTrialMode.Survival)
    {
        var packet = Create(mode switch { SoulTrialMode.Gauntlet => Traffic.CancelGauntlet, SoulTrialMode.Precision => Traffic.CancelPrecision, _ => Traffic.CancelSurvival });
        packet.Write(attempt);
        packet.Send();
    }

    public static void ReportHit(Projectile projectile, SoulSource source, NPC target)
    {
        var trial = Main.LocalPlayer.GetModPlayer<SoulSurvivalTrial>();
        if (!trial.Active || trial.Hits >= SoulSurvivalTrial.TargetsRequired || !SoulPrimaryCombat.IsPrimary(projectile) ||
            !HardOrePlayer.ValidTarget(target, false) || target.SpawnedFromStatue || !source.TryResolve(projectile, out _, out _)) return;
        long token = target.GetGlobalNPC<CavernSwordTarget>().Token;
        if (token <= 0) return;
        var packet = Create(Traffic.SurvivalHit);
        packet.Write(trial.Attempt);
        packet.Write((byte)trial.Round);
        packet.Write(projectile.identity);
        packet.Write((short)target.whoAmI);
        packet.Write(token);
        packet.Send();
    }

    public static void SendSnapshot(int receiver, SoulSurvivalSnapshot state)
    {
        if (!Connected(receiver)) return;
        var packet = Create(Traffic.SurvivalState);
        packet.Write(state.Attempt);
        packet.Write((byte)state.Round);
        packet.Write((byte)state.Hits);
        packet.Write((byte)state.Hurts);
        packet.Write((ushort)state.Frames);
        packet.Write(state.Origin.X);
        packet.Write(state.Origin.Y);
        packet.Write((byte)state.Outcome);
        packet.Send(receiver);
    }

    private static bool Connected(int receiver) => receiver >= 0 && receiver < Main.maxPlayers && Netplay.Clients[receiver]?.IsActive == true;

    public static void SendGauntletSnapshot(int receiver, SoulGauntletSnapshot state)
    {
        if (!Connected(receiver)) return;
        var packet = Create(Traffic.GauntletState);
        state.Write(packet);
        packet.Send(receiver);
    }

    public static void ReportPrecisionHit(Projectile projectile, NPC target, long attempt, int step)
    {
        long token = target.GetGlobalNPC<CavernSwordTarget>().Token;
        if (token <= 0) return;
        var packet = Create(Traffic.PrecisionHit);
        packet.Write(attempt);
        packet.Write((byte)step);
        packet.Write(projectile.identity);
        packet.Write((short)target.whoAmI);
        packet.Write(token);
        packet.Send();
    }

    public static void SendPrecisionSnapshot(int receiver, SoulPrecisionSnapshot state)
    {
        if (!Connected(receiver)) return;
        var packet = Create(Traffic.PrecisionState);
        state.Write(packet);
        packet.Send(receiver);
    }

    public static void Receive(BinaryReader reader, int sender)
    {
        try
        {
            var traffic = (Traffic)reader.ReadByte();
            if (Main.netMode == NetmodeID.Server)
            {
                if (sender < 0 || sender >= Main.maxPlayers || !Main.player[sender].active) return;
                var trial = Main.player[sender].GetModPlayer<SoulSurvivalTrial>();
                switch (traffic)
                {
                    case Traffic.StartSurvival:
                        byte[] guid = reader.ReadBytes(16);
                        if (guid.Length == 16) trial.RequestBegin(new Guid(guid));
                        break;
                    case Traffic.CancelSurvival:
                        if (reader.ReadInt64() == trial.Attempt) trial.Cancel();
                        break;
                    case Traffic.SurvivalHit:
                        trial.ReceiveHit(reader.ReadInt64(), reader.ReadByte(), reader.ReadInt32(), reader.ReadInt16(), reader.ReadInt64());
                        break;
                    case Traffic.StartGauntlet:
                        byte[] gauntletId = reader.ReadBytes(16);
                        if (gauntletId.Length == 16) Main.player[sender].GetModPlayer<SoulGauntletTrial>().RequestBegin(new Guid(gauntletId));
                        break;
                    case Traffic.CancelGauntlet:
                        var gauntlet = Main.player[sender].GetModPlayer<SoulGauntletTrial>();
                        if (reader.ReadInt64() == gauntlet.Attempt) gauntlet.Cancel();
                        break;
                    case Traffic.StartPrecision:
                        byte[] precisionId = reader.ReadBytes(16);
                        if (precisionId.Length == 16) Main.player[sender].GetModPlayer<SoulPrecisionTrial>().RequestBegin(new Guid(precisionId));
                        break;
                    case Traffic.CancelPrecision:
                        var precision = Main.player[sender].GetModPlayer<SoulPrecisionTrial>();
                        if (reader.ReadInt64() == precision.Attempt) precision.Cancel();
                        break;
                    case Traffic.PrecisionHit:
                        Main.player[sender].GetModPlayer<SoulPrecisionTrial>().ReceiveHit(reader.ReadInt64(), reader.ReadByte(),
                            reader.ReadInt32(), reader.ReadInt16(), reader.ReadInt64());
                        break;
                }
            }
            else if (Main.netMode == NetmodeID.MultiplayerClient && traffic == Traffic.PrecisionState)
            {
                var snapshot = SoulPrecisionSnapshot.Read(reader);
                if (snapshot.Valid) Main.LocalPlayer.GetModPlayer<SoulPrecisionTrial>().ReceiveSnapshot(snapshot);
            }
            else if (Main.netMode == NetmodeID.MultiplayerClient && traffic == Traffic.GauntletState)
            {
                var snapshot = SoulGauntletSnapshot.Read(reader);
                if (snapshot.Valid) Main.LocalPlayer.GetModPlayer<SoulGauntletTrial>().ReceiveSnapshot(snapshot);
            }
            else if (Main.netMode == NetmodeID.MultiplayerClient && traffic == Traffic.SurvivalState)
            {
                var snapshot = new SoulSurvivalSnapshot(reader.ReadInt64(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                    reader.ReadUInt16(), new Vector2(reader.ReadSingle(), reader.ReadSingle()), (SoulSurvivalOutcome)reader.ReadByte());
                if (snapshot.Valid) Main.LocalPlayer.GetModPlayer<SoulSurvivalTrial>().ReceiveSnapshot(snapshot);
            }
        }
        catch (EndOfStreamException) { }
    }
}
