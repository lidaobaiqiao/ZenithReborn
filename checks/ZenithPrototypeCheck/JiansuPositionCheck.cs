using System.Collections.Immutable;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 坐标与旧数据使用同一条物品存档路径，验证布局读取、坏数据回落和复制独立性。
internal static class JiansuPositionCheck
{
    private const string PositionKey = "jiansuPositions";
    private const BindingFlags HiddenInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly MethodInfo SetPosition = typeof(SoulItem).GetMethod("TrySetJiansuPosition", HiddenInstance);
    private static readonly PropertyInfo Positions = typeof(SoulItem).GetProperty("JiansuPositions", HiddenInstance);

    internal static void Run(Action<bool, string> check)
    {
        var soul = NewSoul();
        soul.Attached = true;
        soul.Hosts[0] = new Item(ItemID.CopperShortsword);
        soul.LegendaryHost = new Item(ItemID.Starfury);
        soul.Hosts[10] = new Item(ItemID.BoneSword);
        soul.YujianCharge = 51;
        soul.RefreshStats();

        var legacyTag = Save(soul);
        var legacy = NewSoul();
        legacy.LoadData(legacyTag);
        Vector2 firstDefault = Point(legacy, 0, "Main", 0);
        check(!legacyTag.ContainsKey(PositionKey) && Saved(legacy).IsEmpty &&
            Vector2.Distance(firstDefault, new Vector2(920, 220.16f)) < .001f, "无坐标旧档使用原同心环默认位置");
        check(legacy.SoulId == soul.SoulId && legacy.ItemAt(0).type == ItemID.CopperShortsword &&
            legacy.ItemAt(17).type == ItemID.BoneSword && legacy.LegendaryHost.type == ItemID.Starfury &&
            legacy.YujianCharge == 51, "旧档保留剑魂身份、主攻、旧取回、传奇武器及祝福进度");

        int[] slots = [.. Enumerable.Range(0, 17), .. Enumerable.Range(5, 6).Select(SoulItem.SupportSlotId), 34, 35, 36];
        var expected = slots.Select((slot, index) => (slot, point: new Vector2(index / 25f, 1f - index / 25f))).ToArray();
        byte[] legacyWire = Net(soul);
        check(expected.All(row => Place(soul, row.slot, row.point)), "26 个剑位包含全部主攻、支援、奖励、圣林之冠和传奇编号");
        var restored = (SoulItem)ItemIO.Load(CopyOnDisk(ItemIO.Save(soul.Item))).ModItem;
        check(expected.All(row => Saved(restored).TryGetValue(row.slot, out Vector2 point) && point == row.point) &&
            Saved(restored).Count == slots.Length, "原生物品存盘读回全部坐标，包括 0 和 1 边界");
        check(Point(restored, 0, "Main", 0) == new Vector2(300, 1040), "正式绘制按天幕范围投影已存归一化坐标");
        byte[] layoutWire = Net(restored);
        var remote = NewSoul();
        using (var stream = new MemoryStream(layoutWire))
        {
            using var reader = new BinaryReader(stream);
            remote.NetReceive(reader);
            check(stream.Position == stream.Length && Saved(remote).SequenceEqual(Saved(restored)) &&
                legacyWire.AsSpan(0, legacyWire.Length - 3).SequenceEqual(layoutWire.AsSpan(0, legacyWire.Length - 3)),
                "网络往返保留坐标，既有物品与战斗字段不变");
        }
        var withoutLayout = Save(restored);
        withoutLayout.Remove(PositionKey);
        check(TagBytes(legacyTag).SequenceEqual(TagBytes(withoutLayout)), "移除新字段后所有既有剑魂存档字段逐字节相同");

        var clone = (SoulItem)restored.Item.Clone().ModItem;
        check(Place(clone, 0, new Vector2(.5f)) && Saved(clone)[0] != Saved(restored)[0],
            "克隆后修改剑位不影响原剑魂");
        restored.PreReforge();
        var reforged = NewSoul();
        reforged.PostReforge();
        check(Saved(reforged).SequenceEqual(Saved(restored)), "重铸重建物品保留坐标");
        var compat = typeof(SoulItem).Assembly.GetType("ZenithReborn.HeroPrefixCompat");
        var edited = NewSoul();
        try
        {
            compat.GetMethod("Remember", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, [restored]);
            edited.ApplyPrefix(PrefixID.Legendary);
            check(Saved(edited).SequenceEqual(Saved(restored)), "英雄前缀重建物品保留坐标");
        }
        finally { compat.GetMethod("Clear", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null); }

        var mixed = Save(restored);
        mixed[PositionKey] = new List<TagCompound>
        {
            Row(1, .125f, .25f), Row(1, .75f, .25f), Row(10, 1.1f, .5f), Row(16, .5f, float.NaN),
            Row(17, .25f, .25f), Row(-1, .25f, .25f), Row(int.MaxValue, .25f, .25f),
            new() {["slot"] = 35, ["x"] = .5f}, new() {["slot"] = 36, ["x"] = "x", ["y"] = .5f},
        };
        restored.LoadData(CopyOnDisk(mixed));
        check(Saved(restored).Count == 1 && Saved(restored)[1] == new Vector2(.125f, .25f) &&
            Point(restored, 0, "Main", 0) == firstDefault, "损坏、缺失或取回位条目按剑位回落，重复编号保留首条有效值");
        check(!Place(restored, 24, Vector2.One) && !Place(restored, 0, new Vector2(float.PositiveInfinity, .5f)) &&
            !Place(restored, 0, new Vector2(.5f, -.01f)), "拒绝旧取回槽、无穷值和超出天幕的坐标");
        mixed[PositionKey] = 1;
        restored.LoadData(CopyOnDisk(mixed));
        check(Saved(restored).IsEmpty && !Save(restored).ContainsKey(PositionKey) &&
            Point(restored, 0, "Main", 0) == firstDefault, "错误字段类型清掉旧覆盖值并回落，剑魂其余字段仍可加载");
    }

    private static SoulItem NewSoul() => (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
    private static bool Place(SoulItem soul, int slot, Vector2 point) => SetPosition.Invoke(soul, [slot, point]) is true;
    private static ImmutableSortedDictionary<int, Vector2> Saved(SoulItem soul) =>
        (ImmutableSortedDictionary<int, Vector2>)Positions.GetValue(soul);
    private static TagCompound Row(int slot, float x, float y) => new() {["slot"] = slot, ["x"] = x, ["y"] = y};
    private static Vector2 Point(SoulItem soul, int slot, string role, int ordinal)
    {
        var kind = typeof(SoulItem).Assembly.GetType("ZenithReborn.JiansuRole");
        var layout = typeof(SoulItem).Assembly.GetType("ZenithReborn.SoulJiansuLayout");
        var project = layout.GetMethod("CanvasPosition", BindingFlags.Static | BindingFlags.NonPublic);
        return (Vector2)project.Invoke(null, [soul, slot, Enum.Parse(kind, role), ordinal]);
    }
    private static TagCompound Save(SoulItem soul)
    {
        var tag = new TagCompound();
        soul.SaveData(tag);
        return tag;
    }
    private static byte[] TagBytes(TagCompound tag)
    {
        using var stream = new MemoryStream();
        TagIO.ToStream(tag, stream, false);
        return stream.ToArray();
    }
    private static TagCompound CopyOnDisk(TagCompound tag) => TagIO.FromStream(new MemoryStream(TagBytes(tag)), false);
    private static byte[] Net(SoulItem soul)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        soul.NetSend(writer);
        return stream.ToArray();
    }
}
