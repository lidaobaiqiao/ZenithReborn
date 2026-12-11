using System.Collections.Immutable;
using Microsoft.Xna.Framework;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 坐标按稳定剑位编号保存，供绘制和战斗共用；没有覆盖值的剑位使用当前阵型。
public partial class SoulItem
{
    private const string JiansuPositionTag = "jiansuPositions";

    // 快照不可变，物品克隆和重铸可共享旧快照，不会共享后续编辑。
    internal ImmutableSortedDictionary<int, Vector2> JiansuPositions { get; set; } = ImmutableSortedDictionary<int, Vector2>.Empty;
    private static ImmutableSortedDictionary<int, Vector2> reforgeJiansuPositions = ImmutableSortedDictionary<int, Vector2>.Empty;
    internal SoulJiansuPreset JiansuPreset { get; set; }
    private static SoulJiansuPreset reforgeJiansuPreset;

    internal void ApplyJiansuPreset(SoulJiansuPreset preset)
    {
        JiansuPreset = preset;
        JiansuPositions = JiansuPositions.Clear();
    }

    internal bool TrySetJiansuPosition(int slot, Vector2 position)
    {
        if (!CanPositionJiansuSlot(slot) || !IsNormalizedJiansuPosition(position))
            return false;
        JiansuPositions = JiansuPositions.SetItem(slot, position);
        return true;
    }

    private bool CanPositionJiansuSlot(int slot) => slot is >= 0 and < 17 || slot == LegendarySlotId ||
        IsCrownSlot(slot) || slot >= 25 && SupportOrdinal(slot) < Math.Max(SoulSupport.MaximumGrants, 5 + AdditionalSupports.Count);

    private static bool IsNormalizedJiansuPosition(Vector2 position) =>
        position.X is >= 0f and <= 1f && position.Y is >= 0f and <= 1f;

    private void SaveJiansuPositions(TagCompound tag)
    {
        if (JiansuPreset != SoulJiansuPreset.Ring) tag["jiansuPreset"] = (byte)JiansuPreset;
        else tag.Remove("jiansuPreset");
        if (JiansuPositions.IsEmpty)
        {
            tag.Remove(JiansuPositionTag);
            return;
        }
        tag[JiansuPositionTag] = JiansuPositions.Select(entry => new TagCompound
        {
            ["slot"] = entry.Key,
            ["x"] = entry.Value.X,
            ["y"] = entry.Value.Y,
        }).ToList();
    }

    private void LoadJiansuPositions(TagCompound tag)
    {
        JiansuPreset = tag.TryGet<object>("jiansuPreset", out var preset) && preset is byte id && id <= (byte)SoulJiansuPreset.Edge
            ? (SoulJiansuPreset)id : SoulJiansuPreset.Ring;
        var positions = ImmutableSortedDictionary.CreateBuilder<int, Vector2>();
        if (tag.TryGet<object>(JiansuPositionTag, out var value) && value is IList<TagCompound> rows)
        {
            foreach (var row in rows)
            {
                if (!row.TryGet<object>("slot", out var slotValue) || slotValue is not int slot ||
                    !row.TryGet<object>("x", out var xValue) || xValue is not float x ||
                    !row.TryGet<object>("y", out var yValue) || yValue is not float y)
                    continue;
                var point = new Vector2(x, y);
                if (CanPositionJiansuSlot(slot) && IsNormalizedJiansuPosition(point) && !positions.ContainsKey(slot))
                    positions.Add(slot, point);
            }
        }
        JiansuPositions = positions.ToImmutable();
    }

    private void SendJiansuPositions(BinaryWriter writer)
    {
        writer.Write((byte)JiansuPreset);
        writer.Write((ushort)JiansuPositions.Count);
        foreach (var point in JiansuPositions)
        {
            writer.Write((ushort)point.Key);
            writer.Write(point.Value.X);
            writer.Write(point.Value.Y);
        }
    }

    private void ReceiveJiansuPositions(BinaryReader reader)
    {
        byte preset = reader.ReadByte();
        int count = reader.ReadUInt16();
        if (count > 4096 + 26) throw new InvalidDataException("剑宿坐标数超出剑位上限");
        var positions = ImmutableSortedDictionary.CreateBuilder<int, Vector2>();
        for (int i = 0; i < count; i++)
        {
            int slot = reader.ReadUInt16();
            var point = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            if (CanPositionJiansuSlot(slot) && IsNormalizedJiansuPosition(point) && !positions.ContainsKey(slot))
                positions.Add(slot, point);
        }
        JiansuPreset = preset <= (byte)SoulJiansuPreset.Edge ? (SoulJiansuPreset)preset : SoulJiansuPreset.Ring;
        JiansuPositions = positions.ToImmutable();
    }
}
