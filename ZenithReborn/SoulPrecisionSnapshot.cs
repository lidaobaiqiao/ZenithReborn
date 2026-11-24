using System.IO;
using Microsoft.Xna.Framework;

namespace ZenithReborn;

internal enum SoulPrecisionOutcome : byte { None, Unavailable, ArenaBlocked, Cancelled, Dead, HeldChanged, Away, MissingTarget, TimedOut, MissLimit, Cleared }

internal readonly record struct SoulPrecisionSnapshot(long Attempt, int Step, int Target, int Misses, int Frames, int Score,
    Vector2 Origin, SoulPrecisionOutcome Outcome)
{
    public bool Active => Attempt > 0 && Outcome == SoulPrecisionOutcome.None;
    public bool IsDenial => Attempt == 0 && (Outcome is SoulPrecisionOutcome.Unavailable or SoulPrecisionOutcome.ArenaBlocked);
    public bool Valid => Attempt >= 0 && Step is >= 1 and <= SoulPrecisionTrial.Steps && Target is >= 1 and <= 3 &&
        Misses is >= 0 and <= SoulPrecisionTrial.MissLimit + 1 && Frames >= 0 && Frames <= SoulPrecisionTrial.FramesFor(Step) &&
        float.IsFinite(Origin.X) && float.IsFinite(Origin.Y) && Outcome <= SoulPrecisionOutcome.Cleared && (Attempt > 0 || IsDenial) &&
        (Outcome == SoulPrecisionOutcome.Cleared
            ? Step == SoulPrecisionTrial.Steps && Misses <= SoulPrecisionTrial.MissLimit && Score is > 0 and <= SoulPrecisionTrial.MaxTime
            : Score == 0);

    public void Write(BinaryWriter writer)
    {
        writer.Write(Attempt);
        writer.Write((byte)Step);
        writer.Write((byte)Target);
        writer.Write((byte)Misses);
        writer.Write((ushort)Frames);
        writer.Write((ushort)Score);
        writer.Write(Origin.X);
        writer.Write(Origin.Y);
        writer.Write((byte)Outcome);
    }

    public static SoulPrecisionSnapshot Read(BinaryReader reader) => new(reader.ReadInt64(), reader.ReadByte(), reader.ReadByte(),
        reader.ReadByte(), reader.ReadUInt16(), reader.ReadUInt16(), new Vector2(reader.ReadSingle(), reader.ReadSingle()),
        (SoulPrecisionOutcome)reader.ReadByte());
}
