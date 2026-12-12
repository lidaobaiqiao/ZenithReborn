using Microsoft.Xna.Framework;

namespace ZenithReborn;

internal sealed class SoulJiansuTracks
{
    internal const float Radius = 240;
    internal const int PercentPerMain = 4, MaxSpeedPercent = 12;
    private static readonly SoulJiansuTracks Empty = new([], 0);

    internal readonly record struct Link(int A, int B, SwordFamily Family);

    internal Link[] Links { get; }
    internal int SpeedPercent { get; }
    internal float SpeedBonus => SpeedPercent / 100f;

    private SoulJiansuTracks(Link[] links, int linkedMains)
    {
        Links = links;
        SpeedPercent = Math.Min(linkedMains * PercentPerMain, MaxSpeedPercent);
    }

    internal static SoulJiansuTracks Read(SoulItem soul, JiansuSeat[] seats = null)
    {
        if (!soul.Attached) return Empty;
        seats ??= SoulJiansuLayout.Read(soul);
        if (seats.Length < 2) return Empty;

        var families = new SwordFamily[seats.Length];
        for (int i = 0; i < seats.Length; i++)
            if (seats[i].Unlocked) families[i] = WeaponFamilyTags.Membership(seats[i].Item.type);

        var links = new List<Link>();
        var linked = new bool[seats.Length];
        for (int i = 0; i < seats.Length; i++)
        {
            if (families[i] == SwordFamily.None) continue;
            for (int j = i + 1; j < seats.Length; j++)
            {
                SwordFamily shared = families[i] & families[j];
                if (shared == SwordFamily.None || Vector2.DistanceSquared(seats[i].Position, seats[j].Position) > Radius * Radius)
                    continue;

                links.Add(new(seats[i].Id, seats[j].Id, WeaponFamilyTags.FirstFamily(shared)));
                linked[i] = linked[j] = true;
            }
        }
        if (links.Count == 0) return Empty;

        int linkedMains = 0;
        for (int i = 0; i < seats.Length; i++)
            if (linked[i] && seats[i].Role != JiansuRole.Support) linkedMains++;
        return new(links.ToArray(), linkedMains);
    }
}
