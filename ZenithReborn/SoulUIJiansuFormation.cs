using Microsoft.Xna.Framework;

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

    private static void DrawJDropHint(Vector2 at, string action, string change)
    {
        bool valid = change.Length > 0;
        int size = JCompact ? 25 : 16;
        int w = JCompact ? 452 : 340, h = (valid ? 3 : 2) * size + 14;
        int x = Math.Clamp((int)at.X - w / 2, 12, Math.Max(12, JWidth - w - 12));
        int y = (int)at.Y + 70;
        if (y + h > JBottom - 8) y = (int)at.Y - 70 - h;
        Color color = change.Contains('→') && change.Contains("伤害") ? JPaper : JJade;
        JBox(x, y, w, h, JNight * .94f);
        JBox(x + 16, y, w - 32, 2, JJade);
        JText(jBody, JFit(jBody, action, size, w - 24), x + w / 2, y + (valid ? size + 2 : h / 2), size, JInk, .5f);
        if (!valid) return;
        JText(jBody, JFit(jBody, change, size - 1, w - 24), x + w / 2, y + h - size, size - 1, color, .5f);
    }
}
