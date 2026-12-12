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
        bool valid = preview != null;
        int before = current.SpeedPercent, after = preview?.SpeedPercent ?? 0;
        int size = JCompact ? 25 : 15;
        int w = JCompact ? 452 : 300, h = (valid ? 3 : 2)*size+12;
        int x = Math.Clamp((int)at.X-w/2,JLeft+6,JRight-w-6);
        int y = (int)at.Y+62;
        if (y+h>JBottom-6) y=(int)at.Y-62-h;
        Color color = !valid || after<before ? new Color(242,151,120) : JJade;
        JBox(x,y,w,h,JNight*.95f);
        JBox(x+w/2-18,y,36,2,color);
        JText(jKai,JFit(jKai,action,size,w-18),x+w/2,y+(valid ? size : h/2),size,valid ? JInk : color,.5f);
        if (!valid) return;
        string result = before != after ? $"剑魂攻速 +{before}% → +{after}%" :
            current.Links.Length != preview.Links.Length ? $"星轨 {current.Links.Length} → {preview.Links.Length} · 攻速 +{after}%" :
            $"成轨 {preview.Links.Length} 条 · 攻速 +{after}%";
        JText(jBody,result,x+w/2,y+h-size,size,color,.5f);
    }
}
