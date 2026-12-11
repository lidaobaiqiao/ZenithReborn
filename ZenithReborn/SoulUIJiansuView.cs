using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 剑位的界面视图、拖动预览和绘制用连线。
public partial class SoulUI
{
    private sealed record JiansuSlot(int Id, Item Item, bool Unlocked, JiansuRole Role, int Ordinal, Vector2 Position, string Family)
    {
        public string Number => Role switch
        {
            JiansuRole.Main => $"{Ordinal + 1:00}",
            JiansuRole.Support => $"S{Ordinal + 1}",
            JiansuRole.Reward => $"P{Ordinal + 1}",
            _ => "L",
        };
        public string RoleName => Role switch
        {
            JiansuRole.Main => "主攻", JiansuRole.Support => "支援", JiansuRole.Reward => "奖励", _ => "传奇",
        };
        public Color Tone => !Unlocked ? JDim : Role == JiansuRole.Main ? JJade : Role == JiansuRole.Support ? JMuted : JPale;
    }
    private sealed record JiansuLink(JiansuSlot A, JiansuSlot B, bool Sequence, SwordFamily Family = SwordFamily.None);
    private static JiansuSlot FocusJiansuSlot(JiansuSlot[] stars) =>
        stars.FirstOrDefault(star => star.Id == selected) ?? stars.FirstOrDefault(star => star.Unlocked) ?? stars.FirstOrDefault();

    private static readonly SwordFamily[] JFamilyOrder =
        [SwordFamily.Ore, SwordFamily.Wood, SwordFamily.Holy, SwordFamily.Living, SwordFamily.Flying];
    private static readonly string[] JFamilies = JFamilyOrder.Select(WeaponFamilyTags.Name).ToArray();

    private static SwordFamily JPrimaryFamily(int type)
    {
        SwordFamily tags = WeaponFamilyTags.Membership(type);
        return JFamilyOrder.FirstOrDefault(family => (tags & family) != 0);
    }

    private static string JiansuFamily(int type) => WeaponFamilyTags.Name(JPrimaryFamily(type));

    private static Color JFamilyColor(string family) => family switch
    {
        "矿石族" => BondColors.Base(BondKind.Ore),
        "木质族" => BondColors.Base(BondKind.Wood),
        "神圣天堂族" => new(240, 220, 154),
        "剑灵" => new(199, 166, 232),
        "飞刃族" => new(232, 160, 106),
        _ => JMuted,
    };

    private static JiansuSeat[] JiansuDisplaySeats(SoulItem soul)
    {
        if (!JPreviewMove || !ReferenceEquals(soul,jiansuDrag.Soul)) return SoulJiansuLayout.Read(soul);
        if (jiansuDrag.Swap < 0) return SoulJiansuLayout.PreviewMove(soul,jiansuDrag.Slot,jiansuDrag.Position);
        var seats = SoulJiansuLayout.Read(soul);
        int a = Array.FindIndex(seats,s=>s.Id==jiansuDrag.Slot), b = Array.FindIndex(seats,s=>s.Id==jiansuDrag.Swap);
        if (a < 0 || b < 0) return seats;
        (seats[a],seats[b]) = (seats[a] with {Position=seats[b].Position},seats[b] with {Position=seats[a].Position});
        return seats;
    }

    private static JiansuSlot[] JiansuSlots(SoulItem soul, bool showDrag = false) =>
        ProjectJiansuSlots(soul, showDrag ? JiansuDisplaySeats(soul) : SoulJiansuLayout.Read(soul), showDrag);

    private static JiansuSlot[] ProjectJiansuSlots(SoulItem soul, JiansuSeat[] seats, bool showDrag)
    {
        var result = seats.Select(seat => new JiansuSlot(seat.Id, seat.Item, seat.Unlocked,
            seat.Role, seat.Ordinal, seat.Position, JiansuFamily(seat.Item.type))).ToArray();
        if (showDrag && jiansuDrag is { Moving: true, Inside: true, Swap: < 0 } drag && ReferenceEquals(drag.Soul, soul))
        {
            int moving = Array.FindIndex(result, star => star.Id == drag.Slot);
            if (moving >= 0)
            {
                Vector2 landing = result[moving].Position;
                var occupied = new List<Vector2>(result.Length) { landing };
                for (int i = 0; i < result.Length; i++)
                {
                    if (i == moving) continue;
                    Vector2 displaced = SoulJiansuPlacement.YieldFrom(result[i].Position, landing, occupied);
                    result[i] = result[i] with { Position = displaced };
                    occupied.Add(displaced);
                }
            }
        }
        return result;
    }

    private static JiansuLink[] JiansuLinks(JiansuSlot[] slots, SoulJiansuTracks tracks)
    {
        var mains = slots.Where(slot => slot.Unlocked && slot.Role == JiansuRole.Main).ToArray();
        var byId = slots.ToDictionary(slot => slot.Id);
        var result = new List<JiansuLink>();
        // 先画原有的出战次序，再叠上可影响攻速的同族星轨。
        for (int i = 1; i < mains.Length; i++)
            result.Add(new(mains[i - 1], mains[i], true));
        foreach (var link in tracks.Links)
            result.Add(new(byId[link.A], byId[link.B], false, link.Family));
        return result.ToArray();
    }
}
