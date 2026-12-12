using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 环境流星只有光核和尾迹，不进入寄宿飞行，也不能被鼠标拖弯。
public partial class SoulUI
{
    private record struct JMeteor
    {
        public bool On;
        public double Start;
        public float Life, Trail, Width;
        public Vector2 From, To;
    }

    private static readonly JMeteor[] jMeteors = new JMeteor[3];
    private static double jSkyQuietUntil = -1, jNextMicro, jNextSilver, jNextShower;
    private static readonly Random jSkyRandom = new(20261212);

    private static void StepJSkyMeteors(JSkyFrame frame, JiansuSlot[] slots, double now)
    {
        if (jSkyQuietUntil < 0) jSkyQuietUntil = now + 6;
        for (int i = 0; i < jMeteors.Length; i++)
            if (jMeteors[i].On && now > jMeteors[i].Start + jMeteors[i].Life + jMeteors[i].Trail)
                jMeteors[i].On = false;
        if (!jAnimate || frame.Mode == 2 || frame.Mode == 4 || jSkyMeteorGate < .8f) return;
        if (jSkyCue >= 0)
        {
            TrySpawnMeteor(slots, now, jSkyCue, true);
            jSkyCue = -1;
        }
        if (now < jSkyQuietUntil || ActiveMeteors() > 0) return;
        if (jNextMicro <= 0) jNextMicro = now + 8 + jSkyRandom.NextDouble() * 10;
        if (jNextSilver <= 0) jNextSilver = now + 30 + jSkyRandom.NextDouble() * 30;
        if (now >= jNextSilver)
        {
            int kind = frame.Mode == 3 && now >= jNextShower && jSkyRandom.NextDouble() < .35 ? 2 : 1;
            if (TrySpawnMeteor(slots, now, kind, false) && kind == 2) jNextShower = now + 90;
            jNextSilver = now + 30 + jSkyRandom.NextDouble() * 30;
        }
        else if (now >= jNextMicro)
        {
            TrySpawnMeteor(slots, now, 0, false);
            jNextMicro = now + 8 + jSkyRandom.NextDouble() * 10;
        }
    }

    private static int ActiveMeteors()
    {
        int count = 0;
        foreach (var meteor in jMeteors)
            if (meteor.On) count++;
        return count;
    }

    private static bool TrySpawnMeteor(JiansuSlot[] slots, double now, int kind, bool forced)
    {
        int slot = -1;
        for (int i = 0; i < jMeteors.Length; i++)
            if (!jMeteors[i].On) { slot = i; break; }
        if (slot < 0) return false;
        int tries = forced ? 48 : 6;
        for (int attempt = 0; attempt < tries; attempt++)
        {
            bool high = forced && attempt >= 24;
            float travel = high ? Jpx(MathHelper.Lerp(160, 260, (float)jSkyRandom.NextDouble()))
                : kind == 0 ? Jpx(MathHelper.Lerp(140, 320, (float)jSkyRandom.NextDouble()))
                : Jpx(MathHelper.Lerp(360, 720, (float)jSkyRandom.NextDouble()));
            // 屏幕 Y 向下，正角度才是斜向下。
            float angle = high ? MathHelper.Lerp(.4f, 2.2f, (float)jSkyRandom.NextDouble())
                : MathHelper.Lerp(.35f, 2.75f, (float)jSkyRandom.NextDouble());
            Vector2 from = high
                ? new(Jpx(180) + jSkyRandom.NextSingle() * Math.Max(1, JWidth - Jpx(360)), JHeight * .22f + jSkyRandom.NextSingle() * JHeight * .1f)
                : new(jSkyRandom.NextSingle() * JWidth, Jpx(70) + jSkyRandom.NextSingle() * JHeight * .38f);
            Vector2 to = from + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * travel;
            if (MeteorBlocked(slots, from, to)) continue;
            float life = kind == 0 ? MathHelper.Lerp(.35f, .65f, (float)jSkyRandom.NextDouble())
                : MathHelper.Lerp(.7f, 1.1f, (float)jSkyRandom.NextDouble());
            jMeteors[slot] = new()
            {
                On = true, Start = now, Life = life,
                Trail = kind == 0 ? .12f : MathHelper.Lerp(.25f, .55f, (float)jSkyRandom.NextDouble()),
                Width = kind == 0 ? 1 : 1.6f,
                From = from, To = to
            };
            if (kind == 2)
                for (int extra = 1; extra <= 2 && slot + extra < jMeteors.Length; extra++)
                    jMeteors[slot + extra] = jMeteors[slot] with
                    {
                        Start = now + extra * .4,
                        To = to + new Vector2(0, Jpx(18 * extra))
                    };
            return true;
        }
        return false;
    }

    private static bool MeteorBlocked(JiansuSlot[] slots, Vector2 from, Vector2 to)
    {
        if (SegmentHits(from, to, new Rectangle(0, 0, (int)Jpx(150), JHeight))) return true;
        if (SegmentHits(from, to, new Rectangle(0, 0, JWidth, (int)Jpx(52)))) return true;
        if (SegmentHits(from, to, new Rectangle(0, JBottom - (int)Jpx(48), JWidth, (int)Jpx(64)))) return true;
        if (jCodex != null && SegmentHits(from, to, new Rectangle(JCodexX - 24, JTop, JWidth - JCodexX + 24, JBottom - JTop))) return true;
        foreach (var slot in slots)
        {
            float pad = jCodex?.Slot == slot.Id || jTrackFocus == slot.Id ? Jpx(120) : Jpx(56);
            if (DistanceToSegment(jView.Project(slot.Position), from, to) < pad) return true;
        }
        return false;
    }

    private static bool SegmentHits(Vector2 a, Vector2 b, Rectangle rect)
    {
        if (rect.Contains(a.ToPoint()) || rect.Contains(b.ToPoint())) return true;
        Vector2[] corners = [rect.Location.ToVector2(), new(rect.Right, rect.Top), new(rect.Right, rect.Bottom), new(rect.Left, rect.Bottom)];
        for (int i = 0; i < 4; i++)
            if (SegmentsCross(a, b, corners[i], corners[(i + 1) % 4])) return true;
        return false;
    }

    private static bool SegmentsCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        float ab(Vector2 p, Vector2 q, Vector2 r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        return ab(a, b, c) * ab(a, b, d) < 0 && ab(c, d, a) * ab(c, d, b) < 0;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float denom = ab.LengthSquared();
        float t = denom < .01f ? 0 : MathHelper.Clamp(Vector2.Dot(p - a, ab) / denom, 0, 1);
        return Vector2.Distance(p, a + ab * t);
    }

    private static void DrawJSkyMeteors(JSkyFrame frame)
    {
        if (jSkyMeteorGate <= .02f) return;
        double now = SkyNow();
        foreach (var meteor in jMeteors)
        {
            if (!meteor.On) continue;
            float age = (float)(now - meteor.Start);
            if (age < 0) continue;
            float head = MathHelper.Clamp(age / meteor.Life, 0, 1);
            // 尾迹停在已经飞过的那段上慢慢变淡，不整根缩向终点。
            float back = Math.Max(0, (age > meteor.Life ? 1 : head) - .42f);
            float fade = age > meteor.Life ? 1 - (age - meteor.Life) / meteor.Trail : MathHelper.Clamp(age / .08f, 0, 1);
            fade *= jSkyMeteorGate * (frame.Mode == 1 && jCodex != null ? .35f : 1);
            Vector2 a = Vector2.Lerp(meteor.From, meteor.To, back);
            Vector2 b = Vector2.Lerp(meteor.From, meteor.To, head);
            const int parts = 7;
            for (int i = 0; i < parts; i++)
            {
                float near = (i + 1f) / parts;
                JLine(Vector2.Lerp(a, b, i / (float)parts), Vector2.Lerp(a, b, near),
                    new Color(214, 228, 242) * (fade * near * near), meteor.Width * (.28f + .72f * near));
            }
            if (age < meteor.Life) JSolid(b, meteor.Width + .4f, new Color(236, 244, 252) * fade);
        }
    }
}
