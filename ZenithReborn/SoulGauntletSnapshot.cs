using System.IO;
using Microsoft.Xna.Framework;

namespace ZenithReborn;

internal enum SoulGauntletOutcome : byte { None, Unavailable, ArenaBlocked, Cancelled, Dead, HeldChanged, Away, MissingFoe, TimedOut, Cleared }

// 仅服务器回给参加者。服务器时间最长79秒，帧数可用16位无符号整数表示。
internal readonly record struct SoulGauntletSnapshot(long Attempt, int Wave, int Remaining, bool Resting,
    int Frames, int Score, Vector2 Origin, SoulGauntletOutcome Outcome)
{
    public bool Active => Attempt > 0 && Outcome == SoulGauntletOutcome.None;
    public bool Valid => Attempt >= 0 && Wave is >= 1 and <= SoulGauntletTrial.Waves && Remaining >= 0 && Remaining <= Wave + 1 &&
        Frames >= 0 && Frames <= (Resting ? SoulGauntletTrial.RestFrames : SoulGauntletTrial.WaveFrames) &&
        Outcome <= SoulGauntletOutcome.Cleared && float.IsFinite(Origin.X) && float.IsFinite(Origin.Y) &&
        (Attempt > 0 || IsDenial) && (!Resting || Wave < SoulGauntletTrial.Waves && Remaining == 0) &&
        (Outcome == SoulGauntletOutcome.Cleared
            ? Wave == SoulGauntletTrial.Waves && !Resting && Remaining == 0 && Score is > 0 and <= SoulGauntletTrial.MaxScoreFrames
            : Score == 0);
    public bool IsDenial => (Outcome is SoulGauntletOutcome.Unavailable or SoulGauntletOutcome.ArenaBlocked) && Attempt == 0;

    public void Write(BinaryWriter writer)
    {
        writer.Write(Attempt);
        writer.Write((byte)Wave);
        writer.Write((byte)Remaining);
        writer.Write(Resting);
        writer.Write((ushort)Frames);
        writer.Write((ushort)Score);
        writer.Write(Origin.X);
        writer.Write(Origin.Y);
        writer.Write((byte)Outcome);
    }

    public static SoulGauntletSnapshot Read(BinaryReader reader) => new(reader.ReadInt64(), reader.ReadByte(), reader.ReadByte(),
        reader.ReadBoolean(), reader.ReadUInt16(), reader.ReadUInt16(), new Vector2(reader.ReadSingle(), reader.ReadSingle()),
        (SoulGauntletOutcome)reader.ReadByte());
}
