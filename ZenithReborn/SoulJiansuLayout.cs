using Microsoft.Xna.Framework;
using Terraria;
using static ZenithReborn.SoulJiansuPlacement;

namespace ZenithReborn;

internal enum JiansuRole { Main, Support, Reward, Legendary }

internal readonly record struct JiansuSeat(int Id, Item Item, bool Unlocked, JiansuRole Role, int Ordinal, Vector2 Position);

// 寄宿界面、单机战斗和专服从同一组已落定的剑位生成画布坐标。
internal static class SoulJiansuLayout
{
    private static readonly Vector2[] JMainAnchors =
    [
        new(.50f,.16f), new(.35f,.29f), new(.65f,.29f), new(.36f,.12f), new(.64f,.12f),
        new(.25f,.20f), new(.75f,.20f), new(.25f,.40f), new(.75f,.40f), new(.50f,.34f),
    ];
    private static readonly Vector2[] JSupportAnchors =
    [
        new(.44f,.50f), new(.57f,.50f), new(.62f,.63f), new(.40f,.63f), new(.30f,.55f),
        new(.70f,.55f), new(.32f,.74f), new(.68f,.74f), new(.42f,.78f), new(.58f,.78f), new(.50f,.69f),
    ];
    private static readonly Vector2[] JRewardAnchors = [new(.83f,.22f), new(.86f,.38f), new(.86f,.52f), new(.86f,.76f)];
    // 北斗前十个点与 B2 稿的三主、四辅、两奖和传奇点一一对应。
    private static readonly Vector2[] JDipperMain =
    [
        new(.20f,.24f), new(.31f,.28f), new(.42f,.37f), new(.20f,.43f), new(.31f,.47f),
        new(.40f,.57f), new(.48f,.65f), new(.57f,.73f), new(.70f,.77f), new(.77f,.88f),
    ];
    private static readonly Vector2[] JDipperSupport =
    [
        new(.50f,.46f), new(.58f,.35f), new(.70f,.38f), new(.68f,.55f), new(.80f,.44f), new(.79f,.51f),
        new(.74f,.27f), new(.62f,.24f), new(.51f,.26f), new(.56f,.58f), new(.66f,.65f),
    ];
    private static readonly Vector2[] JDipperRewards = [new(.63f,.88f), new(.86f,.66f), new(.24f,.78f), new(.37f,.84f)];
    private static readonly Vector2[] JEdgeMain =
    [
        new(.50f,.15f), new(.45f,.24f), new(.55f,.24f), new(.41f,.32f), new(.59f,.32f),
        new(.44f,.40f), new(.56f,.40f), new(.44f,.48f), new(.56f,.48f), new(.50f,.56f),
    ];
    private static readonly Vector2[] JEdgeSupport =
    [
        new(.36f,.56f), new(.64f,.56f), new(.29f,.60f), new(.71f,.60f), new(.38f,.65f), new(.62f,.65f),
        new(.46f,.64f), new(.54f,.64f), new(.46f,.72f), new(.54f,.72f), new(.50f,.80f),
    ];
    private static readonly Vector2[] JEdgeRewards = [new(.33f,.71f), new(.67f,.71f), new(.41f,.81f), new(.59f,.81f)];

    internal static JiansuSeat[] Read(SoulItem soul) => Resolve(soul, -1, default);

    // 预览也要使用松手后的占位优先级及坐标精度，不能让临时让位改变星轨。
    internal static JiansuSeat[] PreviewMove(SoulItem soul, int slot, Vector2 position) =>
        Resolve(soul, slot, ToNormalized(position));

    private static JiansuSeat[] Resolve(SoulItem soul, int moving, Vector2 target)
    {
        var result = new List<JiansuSeat>();
        var slots = soul.SlotAvailability;
        foreach (int id in soul.VisibleSlotIds)
        {
            Item item = soul.ItemAt(id);
            if (item.IsAir) continue;
            if (!Describe(id, out var role, out int ordinal)) continue;
            Vector2 position = id == moving ? FromNormalized(target) : CanvasPosition(soul, id, role, ordinal);
            result.Add(new(id, item, slots.IsOpen(id), role, ordinal, position));
        }
        var occupied = new List<Vector2>(result.Count);
        foreach (int i in Enumerable.Range(0, result.Count).OrderByDescending(i => result[i].Id == moving || soul.JiansuPositions.ContainsKey(result[i].Id)))
        {
            Vector2 position = SoulJiansuPlacement.Place(result[i].Position, occupied);
            result[i] = result[i] with { Position = position };
            occupied.Add(position);
        }
        return result.ToArray();
    }

    // 空的未解锁位只借用锚点供界面绘制，不能作为已有寄宿参与让位或成轨。
    internal static bool Describe(int id, out JiansuRole role, out int ordinal)
    {
        int support = SoulItem.SupportOrdinal(id);
        role = id < 10 ? JiansuRole.Main : support >= 0 ? JiansuRole.Support
            : id == SoulItem.LegendarySlotId ? JiansuRole.Legendary : JiansuRole.Reward;
        ordinal = role switch
        {
            JiansuRole.Main => id, JiansuRole.Support => support,
            JiansuRole.Reward => SoulItem.IsCrownSlot(id) ? id - SoulItem.CrownSlotBase + 2 : id - 15, _ => 0,
        };
        return role != JiansuRole.Support || ordinal < JSupportAnchors.Length;
    }

    internal static Vector2 CanvasPosition(SoulItem soul, int id, JiansuRole role, int ordinal)
    {
        if (!soul.JiansuPositions.TryGetValue(id, out Vector2 point))
            point = (soul.JiansuPreset, role) switch
            {
                (SoulJiansuPreset.Dipper, JiansuRole.Main) => JDipperMain[ordinal],
                (SoulJiansuPreset.Dipper, JiansuRole.Support) => JDipperSupport[ordinal],
                (SoulJiansuPreset.Dipper, JiansuRole.Reward) => JDipperRewards[ordinal],
                (SoulJiansuPreset.Dipper, _) => new(.90f, .30f),
                (SoulJiansuPreset.Edge, JiansuRole.Main) => JEdgeMain[ordinal],
                (SoulJiansuPreset.Edge, JiansuRole.Support) => JEdgeSupport[ordinal],
                (SoulJiansuPreset.Edge, JiansuRole.Reward) => JEdgeRewards[ordinal],
                (SoulJiansuPreset.Edge, _) => new(.50f, .90f),
                (_, JiansuRole.Main) => JMainAnchors[ordinal], (_, JiansuRole.Support) => JSupportAnchors[ordinal],
                (_, JiansuRole.Reward) => JRewardAnchors[ordinal], _ => new(.92f, .62f),
            };
        return FromNormalized(point);
    }

    private static Vector2 FromNormalized(Vector2 point) =>
        new(SkyLeft + point.X * (SkyRight - SkyLeft), SkyTop + point.Y * (SkyBottom - SkyTop));

}
