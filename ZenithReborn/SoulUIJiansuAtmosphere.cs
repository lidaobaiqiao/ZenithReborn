using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 背景只读当前界面状态。视差、星点和微尘不改剑位，也不动共享透明度。
public partial class SoulUI
{
    private struct JDustGrain
    {
        public Vector2 Home;
        public float Speed, Phase, Size;
        public Vector2 Push;
    }

    private static JDustGrain[] jDust;
    private static Vector2 jSkyAim, jSkySmooth;
    private static bool jSkyReady;
    private static double jSkyStamp = -1;
    private static double jSkyFrozenAt, jSkySlip;
    private static float jSkyMeteorGate = 1;
    private static bool jSkyHoldReady;

    // 暂停只停住已经走过的相位。重新打开后从停住的地方继续，星云不会跳到绝对时钟。
    private static double SkyNow() => (jAnimate ? jClock : jSkyFrozenAt) - jSkySlip;
    private static int jSkyCue = -1;

    private readonly record struct JSkyFrame(float Activity, int Mode, float Density, float Awake, Vector2 Aim, Color Family, float FamilyMix, Color Line, float LineMix);

    private static bool TryDrawDynamicSky(JiansuSlot[] slots)
    {
        if (!SoulJiansuPlacement.WideSky || Main.dedServ) return false;
        var frame = ReadJSkyFrame(slots);
        StepJSky(frame, slots);
        Vector2 size = new(Math.Max(1, JWidth), Math.Max(1, JHeight));
        Vector2 far = new(jSkySmooth.X * Jpx(4) / size.X, jSkySmooth.Y * Jpx(2.5f) / size.Y);
        Vector2 near = new(jSkySmooth.X * Jpx(8) / size.X, jSkySmooth.Y * Jpx(5) / size.Y);
        if (!DrawJiansuNebula(far, near, frame.Activity, frame.Density, frame.Awake, frame.Family, frame.FamilyMix, frame.Line, frame.LineMix))
            return false;
        DrawJSkyStars(frame);
        DrawJSkyDust(frame);
        DrawJSkyMeteors(frame);
        return true;
    }

    private static JSkyFrame ReadJSkyFrame(JiansuSlot[] slots)
    {
        bool drag = jiansuHostDrag != null || jiansuDrag is { Moving: true } || jFlight != null;
        float activity = 1;
        int mode = 0;
        if (!jAnimate) { activity = 0; mode = 4; }
        else if (drag) { activity = .35f; mode = 2; }
        else if (JObserving) { activity = 1.15f; mode = 3; }
        else if (jCodex != null || jBookmarkT > .15f || JTyping) { activity = .68f; mode = 1; }
        float awake = editing is { Awakened: true } ? 1 : 0;
        CountJSkyFamilies(slots, out Color family, out float familyMix, out Color line, out float lineMix);
        if (JObserving) familyMix = 0;
        int shown = 0;
        foreach (var slot in slots)
            if (slot.Unlocked) shown++;
        return new(activity, mode, MathHelper.Clamp(shown / 28f, 0, 1), awake, jSkySmooth, family, familyMix, line, lineMix);
    }

    private static void CountJSkyFamilies(JiansuSlot[] slots, out Color family, out float familyMix, out Color line, out float lineMix)
    {
        family = jCloud;
        familyMix = jCloud.A / 255f * .055f;
        line = Color.Transparent;
        lineMix = 0;
        string first = null, second = null;
        int firstCount = 0, secondCount = 0;
        foreach (var slot in slots)
        {
            if (!slot.Unlocked || slot.Family.Length == 0) continue;
            if (slot.Family == first || first == null) { first = slot.Family; firstCount++; }
            else if (slot.Family == second || second == null) { second = slot.Family; secondCount++; }
        }
        if (firstCount < 2) return;
        line = JFamilyColor(first);
        lineMix = Math.Min(.03f, .01f * firstCount);
        if (secondCount >= 2 && familyMix + lineMix < .08f)
            lineMix = Math.Min(lineMix, .08f - familyMix);
        else if (secondCount < 2) lineMix = 0;
    }

    private static void StepJSky(JSkyFrame frame, JiansuSlot[] slots)
    {
        double now = jClock;
        float dt = jSkyStamp < 0 ? 0 : (float)Math.Min(.05, Math.Max(0, now - jSkyStamp));
        if (!jAnimate) dt = 0;
        jSkyStamp = now;
        if (!jAnimate && !jSkyHoldReady) { jSkyFrozenAt = now; jSkyHoldReady = true; }
        else if (jAnimate && jSkyHoldReady) { jSkySlip += now - jSkyFrozenAt; jSkyHoldReady = false; }
        bool valid = jPointer.X >= 0 && jPointer.Y >= 0 && jPointer.X <= JWidth && jPointer.Y <= JHeight;
        if (valid && frame.Mode != 2)
            jSkyAim = Vector2.Clamp(jPointer.ToVector2() / new Vector2(JWidth, JHeight) * 2 - Vector2.One, -Vector2.One, Vector2.One);
        if (!jSkyReady) { jSkySmooth = jSkyAim; jSkyReady = true; }
        else if (dt > 0 && frame.Mode != 2 && frame.Mode != 4)
        {
            float tau = frame.Mode == 2 ? .25f : .14f;
            jSkySmooth += (jSkyAim - jSkySmooth) * (1 - MathF.Exp(-dt / tau));
        }
        float gate = frame.Mode == 2 ? 0 : 1;
        if (dt > 0)
            jSkyMeteorGate += (gate - jSkyMeteorGate) * (1 - MathF.Exp(-dt / (gate < jSkyMeteorGate ? .1f : .3f)));
        StepJSkyDust(frame, dt);
        StepJSkyMeteors(frame, slots, SkyNow());
    }

    private static void DrawJSkyStars(JSkyFrame frame)
    {
        int bright = 0;
        float time = (float)SkyNow();
        for (int i = 0; i < JStars.Length; i++)
        {
            int kind = i % 25 == 0 ? 2 : i % 6 == 0 ? 1 : 0;
            if (kind != 2) continue;
            if (JSkyPulse(i, time) > .55f) bright++;
        }
        int shown = 0;
        bool edge = JObserving || SoulJiansuPlacement.WideSky;
        int top = edge ? 0 : JTop, bottom = edge ? JHeight : JBottom;
        for (int i = 0; i < JStars.Length; i++)
        {
            var star = JStars[i];
            int kind = i % 25 == 0 ? 2 : i % 6 == 0 ? 1 : 0;
            Vector2 layer = kind == 0 ? new(Jpx(6), Jpx(3.5f)) : new(Jpx(10), Jpx(6));
            Vector2 p = new(star.Position.X * JWidth / 1920f, top + (star.Position.Y - JTop) * (bottom - top) / 976f);
            p -= jSkySmooth * layer;
            float fade = EdgeFade(p);
            if (fade <= .02f) continue;
            float pulse = kind == 0 ? .5f + .5f * MathF.Sin(time * (.45f + .35f * JNoisePoint(i, 23)) + JNoisePoint(i, 71) * 6) : JSkyPulse(i, time);
            if (kind == 2 && pulse > .55f && shown >= 2) pulse = .2f;
            else if (kind == 2 && pulse > .55f) shown++;
            float breathe = kind == 0 ? (i % 2 == 0 ? 1 : .9f + .1f * pulse) : .82f + (kind == 2 ? .7f : .18f) * pulse;
            float alpha = star.Opacity * breathe * (1 - frame.Density * .23f) * fade;
            if (frame.Mode == 3) alpha *= 1.12f;
            Color tint = (kind == 1 && i % 12 == 0 ? new Color(255, 236, 214) : new Color(186, 214, 242)) * alpha;
            float radius = kind == 0 ? .55f + (i % 3) * .12f : kind == 1 ? 1.15f : 1.35f + pulse * .4f;
            if (kind > 0) JHalo(p, kind == 2 ? 11 : 7, tint * (kind == 2 ? .35f : .16f));
            JSolid(p, radius, tint);
        }
    }

    private static float JSkyPulse(int id, float time)
    {
        float period = MathHelper.Lerp(19, 47, JNoisePoint(id, 11));
        float phase = (time / period + JNoisePoint(id, 41)) % 1f;
        float bell = MathF.Exp(-MathF.Pow((phase - .5f) / .04f, 2));
        return MathHelper.Clamp(bell, 0, 1);
    }

    private static float EdgeFade(Vector2 p)
    {
        float m = Jpx(28);
        float x = Math.Min(p.X, JWidth - p.X) / m;
        float y = Math.Min(p.Y, JHeight - p.Y) / m;
        return MathHelper.Clamp(Math.Min(x, y), 0, 1);
    }

    private static void EnsureJSkyDust()
    {
        if (jDust != null) return;
        var random = new Random(29);
        jDust = new JDustGrain[60];
        for (int i = 0; i < jDust.Length; i++)
            jDust[i] = new()
            {
                Home = new(random.NextSingle(), random.NextSingle()),
                Speed = MathHelper.Lerp(2, 6, random.NextSingle()),
                Phase = random.NextSingle() * MathHelper.TwoPi,
                Size = random.NextSingle() > .82f ? 1.6f : .7f + random.NextSingle() * .4f
            };
    }

    private static void StepJSkyDust(JSkyFrame frame, float dt)
    {
        EnsureJSkyDust();
        bool push = frame.Mode == 0 && jPointer.X > Jpx(130) && (jCodex == null || jPointer.X < JCodexX - 36);
        for (int i = 0; i < jDust.Length; i++)
        {
            var grain = jDust[i];
            grain.Push *= dt <= 0 ? 1 : MathF.Exp(-dt / .55f);
            if (push)
            {
                Vector2 at = DustAt(grain, frame);
                Vector2 away = at - jPointer.ToVector2();
                float reach = Jpx(88);
                float dist = away.Length();
                if (dist < reach && dist > .01f)
                    grain.Push += away / dist * Jpx(10) * (1 - dist / reach) * dt * 8;
                if (grain.Push.Length() > Jpx(14)) grain.Push = Vector2.Normalize(grain.Push) * Jpx(14);
            }
            jDust[i] = grain;
        }
    }

    private static Vector2 DustAt(JDustGrain grain, JSkyFrame frame)
    {
        float time = (float)SkyNow();
        Vector2 drift = new(MathF.Sin(time * .15f * grain.Speed + grain.Phase), MathF.Cos(time * .11f * grain.Speed + grain.Phase));
        return new Vector2(grain.Home.X * JWidth, grain.Home.Y * JHeight) + drift * Jpx(16) + grain.Push - jSkySmooth * new Vector2(Jpx(16), Jpx(10));
    }

    private static void DrawJSkyDust(JSkyFrame frame)
    {
        EnsureJSkyDust();
        int count = frame.Mode == 3 ? 56 : 36;
        float gain = frame.Mode == 3 ? 1.15f : frame.Mode == 2 ? .45f : 1;
        for (int i = 0; i < count; i++)
        {
            Vector2 at = DustAt(jDust[i], frame);
            float fade = EdgeFade(at);
            JSolid(at, jDust[i].Size, new Color(145, 172, 205) * (.28f * fade * gain));
        }
    }

    internal static void JSkyCueMeteor(int kind) => jSkyCue = kind;
    internal static Vector2 JSkyParallax() => jSkySmooth;

    // 检查工具读取活着的流星。没有时第一项为 0，第二项是还没消耗的示例编号。
    internal static double[] JSkyMeteorSample()
    {
        foreach (var meteor in jMeteors)
            if (meteor.On) return new double[] { 1, meteor.Start, meteor.Life, meteor.Trail };
        return new double[] { 0, jSkyCue, 0, 0 };
    }
}
