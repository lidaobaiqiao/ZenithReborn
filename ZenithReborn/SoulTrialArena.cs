using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

internal static class SoulTrialArena
{
    private static readonly int[] Heights = [-24, -96, -168, 40];
    private static readonly int[] Offsets = [-240, 240, -376, 376, -144, 144];

    // 先找出整波落点，保留安全间隔；整个过程不修改地形或液体。
    public static bool FindGauntletSpawns(Vector2 origin, int count, List<Vector2> points)
    {
        points.Clear();
        int width = SoulGauntletFoe.Width, height = SoulGauntletFoe.Height;
        foreach (int y in Heights)
        foreach (int x in Offsets)
        {
            Vector2 foot = origin + new Vector2(x, y);
            if (!IsOpen(origin, foot, width, height) ||
                points.Any(other => Vector2.DistanceSquared(other, foot) < 72 * 72)) continue;
            points.Add(foot);
            if (points.Count == count) return true;
        }
        return false;
    }

    public static bool IsOpen(Vector2 origin, Vector2 foot, int width, int height)
    {
        Vector2 corner = foot - new Vector2(width / 2, height);
        return WorldGen.InWorld((int)foot.X / 16, (int)foot.Y / 16, 8) &&
            !Collision.SolidCollision(corner, width, height) && !Collision.WetCollision(corner, width, height) &&
            Collision.CanHitLine(origin, 1, 1, corner, width, height);
    }
}
