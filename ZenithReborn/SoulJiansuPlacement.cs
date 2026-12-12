using Microsoft.Xna.Framework;

namespace ZenithReborn;

internal enum SoulJiansuPreset : byte { Ring, Dipper, Edge }

// 画布投影、命中框和避让共用同一套排布几何。
internal static class SoulJiansuPlacement
{
    internal const int Width = 1920, Height = 1080, SkyLeft = 300, SkyRight = 1540, SkyTop = 64, SkyBottom = 1040;
    internal const int HitSize = 68;
    private const int Clearance = HitSize + 4;
    private static readonly Vector2 Min = new(SkyLeft + 64, SkyTop + 108), Max = new(SkyRight - 64, SkyBottom - 68);

    // 控件使用游戏 UI 逻辑单位。只有天幕内的点在布局与存档坐标间换算。
    internal readonly record struct View(float Scale, int CanvasWidth, int CanvasHeight)
    {
        internal int Right => CanvasWidth - (Width - SkyRight);
        internal int Bottom => CanvasHeight - (Height - SkyBottom);
        // 竖屏将多余高度留给上下留白。投影与鼠标逆变换共用中心及纵横比。
        private float ScaleX => (Right - SkyLeft) / (float)(SkyRight - SkyLeft);
        private Vector2 Ratio => new(ScaleX, Math.Min(ScaleX*1.40f,(Bottom - SkyTop) / (float)(SkyBottom - SkyTop)));
        private static readonly Vector2 Origin = new((SkyLeft+SkyRight)*.5f,(SkyTop+SkyBottom)*.5f);
        private Vector2 Center => new((SkyLeft+Right)*.5f,(SkyTop+Bottom)*.5f);
        internal Vector2 Project(Vector2 point) => Center + (point - Origin) * Ratio;
        internal Vector2 Unproject(Vector2 point) => Origin + (point - Center) / Ratio;
        internal float IconScale => Math.Min(1, Math.Min(Ratio.X, Ratio.Y));
    }

    internal static View Fit(int width, int height)
    {
        // 保证详情和取回按钮有足够高度；大屏以设计稿为最小字号基准。
        float baseline = Math.Min(width / (float)Width, height / (float)Height);
        float limit = Math.Min(width / 1640f, height / 960f);
        float scale = Math.Clamp(1f, baseline, limit);
        return new(scale, (int)MathF.Round(width / scale), (int)MathF.Round(height / scale));
    }

    internal static Vector2 ToNormalized(Vector2 canvas) =>
        (canvas - new Vector2(SkyLeft, SkyTop)) / new Vector2(SkyRight - SkyLeft, SkyBottom - SkyTop);

    internal static Vector2 Clamp(Vector2 position) => Vector2.Clamp(position, Min, Max);

    internal static Rectangle HitBox(Vector2 position) =>
        new((int)(position.X - HitSize / 2), (int)(position.Y - HitSize / 2), HitSize, HitSize);

    internal static Vector2 Place(Vector2 wanted, IReadOnlyList<Vector2> occupied)
    {
        wanted = Clamp(wanted);
        if (IsFree(wanted, occupied)) return wanted;

        // 先沿近邻边界寻找落点，保留拖动方向；再用全幕格点处理重叠旧档。
        Vector2 closest = wanted;
        float distance = float.PositiveInfinity;
        foreach (Vector2 other in occupied)
        {
            Consider(new(other.X - Clearance, wanted.Y));
            Consider(new(other.X + Clearance, wanted.Y));
            Consider(new(wanted.X, other.Y - Clearance));
            Consider(new(wanted.X, other.Y + Clearance));
        }
        for (float y = Min.Y; y <= Max.Y; y += Clearance)
            for (float x = Min.X; x <= Max.X; x += Clearance)
                Consider(new(x, y));
        return closest;

        void Consider(Vector2 candidate)
        {
            candidate = Clamp(candidate);
            float delta = Vector2.DistanceSquared(candidate, wanted);
            if (delta >= distance || !IsFree(candidate, occupied)) return;
            distance = delta;
            closest = candidate;
        }
    }

    internal static Vector2 YieldFrom(Vector2 anchor, Vector2 dragged, IReadOnlyList<Vector2> occupied)
    {
        Vector2 delta = anchor - dragged;
        const float influence = Clearance + 20;
        if (Math.Abs(delta.X) < influence && Math.Abs(delta.Y) < influence)
        {
            if (Math.Abs(delta.X) >= Math.Abs(delta.Y))
                anchor.X += MathF.CopySign((influence - Math.Abs(delta.X)) * .42f, delta.X);
            else
                anchor.Y += MathF.CopySign((influence - Math.Abs(delta.Y)) * .42f, delta.Y);
        }
        return Place(anchor, occupied);
    }

    private static bool IsFree(Vector2 candidate, IReadOnlyList<Vector2> occupied)
    {
        foreach (Vector2 other in occupied)
            if (Math.Abs(other.X - candidate.X) < Clearance - .001f && Math.Abs(other.Y - candidate.Y) < Clearance - .001f)
                return false;
        return true;
    }
}
