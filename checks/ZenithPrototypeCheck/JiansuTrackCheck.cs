using System.Collections;
using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class JiansuTrackCheck
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Assembly Production = typeof(SoulItem).Assembly;
    private static readonly Type Tracks = Production.GetType("ZenithReborn.SoulJiansuTracks");
    private static readonly MethodInfo Read = Tracks.GetMethod("Read", Static);
    private static readonly MethodInfo SetPosition = typeof(SoulItem).GetMethod("TrySetJiansuPosition", Instance);
    private static readonly MethodInfo ToNormalized = Production.GetType("ZenithReborn.SoulJiansuPlacement")
        .GetMethod("ToNormalized", Static);

    internal sealed record Link(int A, int B, string Family);
    internal sealed record State(int SpeedPercent, Link[] Links)
    {
        internal bool Same(State other) => SpeedPercent == other.SpeedPercent && Links.SequenceEqual(other.Links);
    }

    internal static State Snapshot(SoulItem soul)
    {
        object graph = Read.Invoke(null, [soul, null]);
        return new((int)Tracks.GetProperty("SpeedPercent", Instance).GetValue(graph),
            ((IEnumerable)Tracks.GetProperty("Links", Instance).GetValue(graph)).Cast<object>()
            .Select(link => new Link((int)link.GetType().GetProperty("A").GetValue(link),
                (int)link.GetType().GetProperty("B").GetValue(link),
                link.GetType().GetProperty("Family").GetValue(link).ToString())).ToArray());
    }

    internal static void Place(SoulItem soul, int slot, Vector2 position)
    {
        if (SetPosition.Invoke(soul, [slot, ToNormalized.Invoke(null, [position])]) is not true)
            throw new InvalidOperationException($"无法写入测试剑位 {slot} 坐标 {position}");
    }

    internal static object RunUi(SoulItem soul, int width, int height, Action<string> capture)
    {
        var start = JiansuArrangementProbe.Nodes(soul)[0];
        JiansuArrangementProbe.Input(start, width, height, true, true);
        JiansuArrangementProbe.Input(start, width, height, false, false);
        State near = Snapshot(soul);
        capture("同族相邻");
        Vector2 destination = new(500, 300);
        JiansuArrangementProbe.Input(start, width, height, true, true);
        JiansuArrangementProbe.Input(destination, width, height, true, false);
        object seats = typeof(SoulUI).GetMethod("JiansuDisplaySeats", Static).Invoke(null, [soul]);
        object preview = Read.Invoke(null, [soul, seats]);
        int predictedSpeed = (int)Tracks.GetProperty("SpeedPercent", Instance).GetValue(preview);
        capture("拖动预览");
        bool held = near.Same(Snapshot(soul)) && JiansuArrangementProbe.ReadPositions(soul).Length == 0;
        JiansuArrangementProbe.Input(destination, width, height, false, false);
        State far = Snapshot(soul);
        capture("拉远解轨");
        JiansuArrangementProbe.ClickPreset(3, width, height);
        bool restored = near.Same(Snapshot(soul)) && JiansuArrangementProbe.ReadPositions(soul).Length == 0;
        bool topology = near.Links.Any(link => link.A == 0 && link.B == 2 && link.Family == "Ore") &&
            far.Links.All(link => link.A != 0 && link.B != 0) && near.SpeedPercent == 8 && far.SpeedPercent == 0;
        if (!held || !restored || !topology || predictedSpeed != far.SpeedPercent)
            throw new InvalidOperationException($"成轨拖拽回归失败：{JsonSerializer.Serialize(new { held, restored, near, far })}");
        return new { passed = true, held, restored, predictedSpeed, near, far };
    }

    internal static void Run(Action<bool, string> check)
    {
        var soul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached = true;
        soul.Kills = SoulProgress.All;
        soul.Cores = 63;
        soul.Hosts[0] = new Item(ItemID.CopperShortsword);
        soul.Hosts[1] = new Item(ItemID.SilverShortsword);
        soul.Hosts[2] = new Item(ItemID.WoodenSword);
        Place(soul, 0, new(500, 300));
        Place(soul, 1, new(738, 300));
        Place(soul, 2, new(500, 455));
        State near = Snapshot(soul);
        check(near.SpeedPercent == 8 && near.Links.SequenceEqual(new[] { new Link(0, 1, "Ore") }),
            "星轨只连接画布半径内的同族剑，紧邻异族剑不成轨");
        Place(soul, 1, new(742, 300));
        State far = Snapshot(soul);
        check(far.SpeedPercent == 0 && far.Links.Length == 0, "同族剑超出成轨半径立即解轨");

        soul.Hosts[0] = new Item(ItemID.PearlwoodSword);
        soul.Hosts[1] = new Item(ItemID.WoodenSword);
        soul.Hosts[2] = new Item(ItemID.BorealWoodSword);
        soul.Hosts[3] = new Item(ItemID.RichMahoganySword);
        Place(soul, 1, new(655, 300));
        Place(soul, 2, new(500, 455));
        Place(soul, 3, new(655, 455));
        State capped = Snapshot(soul);
        check(capped.SpeedPercent == 12 && capped.Links.Length == 6 &&
            capped.Links.All(link => link.Family == "Wood"), "多族武器使用真实共有族，一对只连一条，四个主攻成轨封顶 12%");
        soul.Kills = 0;
        soul.Cores = 0;
        check(soul.Capacity < 4 && Snapshot(soul).Links.All(link => link.A < soul.Capacity && link.B < soul.Capacity),
            "暂停剑位仍有画布位置且不对成轨或战斗加速作贡献");
        soul.Attached = false;
        check(Snapshot(soul).Links.Length == 0 && Snapshot(soul).SpeedPercent == 0, "未附魂剑不激活星轨");

        soul.Attached = true;
        soul.Kills = SoulProgress.All;
        soul.Cores = 63;
        soul.Hosts[0] = new Item(ItemID.CopperShortsword);
        for (int i = 1; i <= 3; i++) soul.Hosts[i] = new Item();
        soul.SupportHosts[0] = new Item(ItemID.SilverShortsword);
        soul.SupportHosts[1] = new Item(ItemID.GoldShortsword);
        Place(soul, 10, new(900, 455));
        Place(soul, 11, new(1050, 455));
        State supports = Snapshot(soul);
        check(supports.SpeedPercent == 0 && supports.Links.SequenceEqual(new[] { new Link(10, 11, "Ore") }),
            "两把有效支援剑可成轨，支援之间的星轨不给剑魂加速");
        Place(soul, 0, new(975, 300));
        check(Snapshot(soul).SpeedPercent == 4, "同一个主攻通过两条轨道连接支援只加速一次");

        object distant = SwingCheck.TrackTrial(false, out int farAnimation, out int[] farTicks, out var farAttacks);
        object linked = SwingCheck.TrackTrial(true, out int nearAnimation, out int[] nearTicks, out var nearAttacks);
        string report = Environment.GetEnvironmentVariable("ZENITH_CHECK_REPORT");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(report), "jiansu-track-combat.json"),
            JsonSerializer.Serialize(new { distant, linked }, new JsonSerializerOptions { WriteIndented = true }));
        check(nearAnimation > 0 && farAnimation > 0 && nearTicks.Length > farTicks.Length &&
            nearTicks.Zip(farTicks).All(pair => pair.First <= pair.Second) && nearTicks[5] < farTicks[5],
            "真实 ItemCheck 下成轨提早主攻发射，并在相同 150 帧发射更多主攻剑");
        check(farAttacks.Length > 0 && farAttacks.Distinct().OrderBy(x => x.Host)
            .SequenceEqual(nearAttacks.Distinct().OrderBy(x => x.Host)) &&
            farAttacks.SequenceEqual(nearAttacks.Take(farAttacks.Length)),
            "成轨的原生发射保留逐剑实际伤害和轮转顺序");
        foreach (var projectile in Main.projectile) projectile.active = false;
    }
}
