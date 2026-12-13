using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    // 每个同族连通分量取最短生成树。仅决定常亮的线，不改变真实星轨与收益。
    private static HashSet<(int,int)> JConstellation(JiansuLink[] links)
    {
        var parent = new Dictionary<(SwordFamily,int),int>();
        var edges = new HashSet<(int,int)>();
        int Root(SwordFamily family,int id)
        {
            while (parent.TryGetValue((family,id),out int next)) id=next;
            return id;
        }
        foreach (var link in links.Where(t=>!t.Sequence && !JInFlight(t.A.Id) && !JInFlight(t.B.Id))
                     .OrderBy(t=>Vector2.DistanceSquared(t.A.Position,t.B.Position))
                     .ThenBy(t=>t.A.Id).ThenBy(t=>t.B.Id))
        {
            int a=link.A.Id,b=link.B.Id;
            int x=Root(link.Family,a),y=Root(link.Family,b);
            if (x==y) continue;
            parent[(link.Family,x)]=y;
            edges.Add((Math.Min(a,b),Math.Max(a,b)));
        }
        return edges;
    }

    private static void DrawJDropHint(Vector2 at, string action, SoulJiansuTracks current, SoulJiansuTracks preview)
    {
        string change = "";
        if (preview != null && current.SpeedPercent != preview.SpeedPercent)
            change = $"攻速 +{current.SpeedPercent}% → +{preview.SpeedPercent}%";
        DrawJDropHint(at, action, change);
    }

    // 排布拖动只落在合法剑位上，所以这里永远按合法画。
    private static void DrawJDropHint(Vector2 at, string action, string change)
    {
        bool extra = change.Length > 0;
        DrawJDropCard(at, true, extra ? [action, change] : [action], extra ? [JInk, JJade] : [JInk]);
    }

    // 落点提示卡：按实际文字宽度排，默认放在落点下方；出界、压到指针或压到目标星时换到上方，再不行换到左右。
    // valid 为 false 时只说原因，不画表示成功的青玉条。
    private static void DrawJDropCard(Vector2 at, bool valid, string[] lines, Color[] colors)
    {
        int size = JCompact ? 25 : 16, step = size + 10;
        float widest = 0;
        foreach (string line in lines) widest = Math.Max(widest, JMeasure(jBody, line, size));
        // 宽度跟着实际文字走，最窄 180，最宽不出画布。
        int w = Math.Max(180, Math.Min(JWidth - 24, (int)MathF.Ceiling(widest) + 24));
        int h = 14 + step * lines.Length + 4;
        int cx = (int)at.X, cy = (int)at.Y;
        // 上下两种居中对准落点并留在画布内；左右两种在高度上对准落点。
        int center = Math.Clamp(cx - w / 2, 12, Math.Max(12, JWidth - w - 12));
        (int X, int Y)[] spots =
        [
            (center, cy + 58),
            (center, cy - 58 - h),
            (cx + 64, cy - h / 2),
            (cx - 64 - w, cy - h / 2),
        ];
        // 整块留在天幕内侧，并且不压指针和落点。
        int left = 12, top = JTop, right = JWidth - 12, bottom = JBottom - 8;
        Point pointer = jPointer, target = at.ToPoint();
        bool Fits(int bx, int by) =>
            bx >= left && by >= top && bx + w <= right && by + h <= bottom &&
            !new Rectangle(bx, by, w, h).Contains(pointer) && !new Rectangle(bx, by, w, h).Contains(target);
        (int X, int Y) spot = spots[0];
        foreach (var (tx, ty) in spots)
            if (Fits(tx, ty)) { spot = (tx, ty); break; }
        // 四个都不行就留在第一种，并把整块夹回范围内。
        int x = Math.Clamp(spot.X, left, Math.Max(left, right - w));
        int y = Math.Clamp(spot.Y, top, Math.Max(top, bottom - h));
        JBox(x, y, w, h, JNight * .94f);
        JBox(x + 16, y, w - 32, 2, valid ? JJade : JDim * .6f);
        for (int i = 0; i < lines.Length; i++)
            JText(jBody, JFit(jBody, lines[i], size, w - 24), x + 12, y + 14 + i * step, size, colors[i]);
    }
}
