using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private sealed record JFlight(Item Item, int Slot, Vector2 Start, Vector2 End, bool Returning, float At, bool Promoted);
    private sealed record JComparison(Item Before, Item After, float Until);
    private static JFlight jFlight;
    private static JComparison jCompare;
    private static float JFlightTime => jFlight?.Returning == true ? .38f : .75f;
    private static float JFlightAge => jFlight == null ? 100 : JNow - jFlight.At;
    private static bool JInFlight(int id) => jAnimate && jFlight is { Returning: false } f && f.Slot == id && JFlightAge < JFlightTime;

    private static Vector2 JRowOrigin(SoulItem soul, Item item)
    {
        var shelf = ReadJiansuLibrary(JiansuSlots(soul), Main.LocalPlayer);
        var row = shelf.Rows.FirstOrDefault(r => ReferenceEquals(r.Entry.Item, item));
        return new(JLibraryIconX, Math.Clamp(row?.Bounds.Center.Y ?? JiansuLibraryList.Center.Y,
            JiansuLibraryList.Top + 20, JiansuLibraryList.Bottom - 20));
    }

    private static void JStartFlight(Item item, int slot, Vector2 from, Vector2 to, bool returning, bool promoted = false)
    {
        jCompare = null;
        if (!jAnimate) return;
        jFlight = new(item, slot, from, to, returning, JNow, promoted);
        JBusy(returning ? .65f : 1.95f);
    }

    private static void DrawJFlight(List<JiansuIcon> icons)
    {
        if (!jAnimate || jFlight is not { } f) return;
        float age = JFlightAge, duration = JFlightTime;
        if (age > duration + .56f) { jFlight = null; return; }
        if (f.Returning) JRipple(f.Start, 24, age, .34f);
        if (age >= duration)
        {
            if (f.Promoted)
            {
                float t = JUnit((age-duration)/.56f);
                for (int i=0;i<12;i++)
                {
                    Vector2 d = JDirection(i*MathHelper.TwoPi/12);
                    JDiamond(f.End+d*(34+44*JOut(t)),4*(1-t),JPale*(1-t));
                }
            }
            return;
        }
        Vector2 Point(float t)
        {
            float u = JOut(t);
            if (f.Returning)
            {
                Vector2 via = new(JLeft, f.End.Y);
                return u < .78f ? Vector2.Lerp(f.Start, via, u/.78f) : Vector2.Lerp(via, f.End, (u-.78f)/.22f);
            }
            return Vector2.Lerp(f.Start, f.End, u) - Vector2.UnitY * (MathF.Sin(MathHelper.Pi*u) * 65);
        }
        Vector2 at = Point(age/duration);
        for (int i=1;i<=12;i++)
        {
            float w = 1 - i/13f;
            JLine(Point((age-i*.011f)/duration), Point((age-(i-1)*.011f)/duration), JInk*(.75f*w), 5*w);
        }
        JHalo(at, 62, JInk*.5f);
        icons.Add(new(f.Item,at,39,Color.White));
    }

    private static void JRipple(Vector2 p, float extent, float age, float duration)
    {
        if (!jAnimate || age < 0 || age >= duration) return;
        float t = age/duration;
        JRing(p, extent * (1+JOut(t)), JJade * (.8f * (1-t)), 48);
    }

    private static void JRays(Vector2 p, float extent, float length, float opacity, float selected)
    {
        if (length <= .01f) return;
        for (int i=0;i<4;i++)
        {
            Vector2 dir = JDirection(i*MathHelper.PiOver2);
            Vector2 root = p + dir*(extent+2);
            float step = length * (i==1 ? .52f : 1) / 9;
            for (int k=0;k<9;k++)
            {
                float w=1-k/9f;
                Vector2 a=root+dir*(k*step), b=a+dir*step;
                if (selected>0) JLine(a,b,JJade*(selected*.30f*w*w),10*w);
                JLine(a,b,Color.Lerp(JJade,Color.White,selected*w)*(opacity*w),
                    Math.Max(.86f/JPixelScale,(1.55f+selected*2.5f)*w));
            }
        }
    }

    private sealed class JSegment
    {
        public readonly JTween Shine = new();
        public float Formed = -100;
        public int Start;
    }
    private static readonly Dictionary<(int,int,bool), JSegment> jSegments = new();
    private static bool jSeenTracks;
    private static readonly HashSet<(int,int,bool)> jCommitted = new();

    private static void DrawJSegments(JiansuLink[] links)
    {
        var seen = new HashSet<(int,int,bool)>();
        int step = 0;
        foreach (var link in links.OrderBy(t => t.A.Id == jLit || t.B.Id == jLit ? 0 : 1))
        {
            if (JInFlight(link.A.Id) || JInFlight(link.B.Id)) continue;
            bool sequence = link.Sequence;
            int aId=link.A.Id, bId=link.B.Id;
            if (sequence && links.Any(t=>!t.Sequence && (t.A.Id==aId && t.B.Id==bId || t.A.Id==bId && t.B.Id==aId))) continue;
            var key = (Math.Min(aId,bId),Math.Max(aId,bId),sequence);
            if (!seen.Add(key)) continue;
            if (!jSegments.TryGetValue(key, out var seg))
            {
                jSegments[key] = seg = new();
            }
            if (jSeenTracks && !sequence && !JPreviewMove && jAnimate && !jCommitted.Contains(key))
            {
                seg.Formed = JNow + Math.Min(6,step++)*.065f;
                seg.Start = bId == jLit ? bId : aId;
                JBusy(.8f);
            }
            bool lit = aId==jLit || bId==jLit;
            seg.Shine.Set(lit ? 1 : 0, lit ? .17f : .09f);
            Vector2 a = jView.Project(link.A.Position), b = jView.Project(link.B.Position);
            if (lit ? bId == jLit : bId == seg.Start) (a,b)=(b,a);
            float formed = JElapsed(seg.Formed,.45f);
            float shine = Math.Max(seg.Shine.Value, MathF.Sin(MathHelper.Pi*formed));
            JLine(a,b,JGold*(jLit >= 0 && !lit ? .086f : .145f),.84f);
            if (shine <= .001f) continue;
            Color ink = (sequence ? JJade : JFamilyColor(WeaponFamilyTags.Name(link.Family))) * shine;
            if (sequence)
            {
                float d = Vector2.Distance(a,b);
                for (float t=0;t<d;t+=6) JDot(Vector2.Lerp(a,b,t/d),.88f,ink);
            }
            else
            {
                JLine(a,b,ink*.82f,1.5f);
                float u = formed < 1 ? formed : JElapsed(jFocusAt,.42f);
                if (u < 1)
                {
                    Vector2 head = Vector2.Lerp(a,b,u);
                    if (formed<1)
                    {
                        JLine(Vector2.Lerp(a,b,Math.Max(0,u-.16f)),head,ink*.47f,3);
                        JHalo(head,18,ink*.72f);
                    }
                    JSolid(head,3,JInk*shine);
                }
            }
        }
        foreach (var key in jSegments.Keys.Where(k=>!seen.Contains(k)).ToArray()) jSegments.Remove(key);
        if (!JPreviewMove)
        {
            jCommitted.Clear();
            jCommitted.UnionWith(seen);
            jSeenTracks = true;
        }
    }
}
