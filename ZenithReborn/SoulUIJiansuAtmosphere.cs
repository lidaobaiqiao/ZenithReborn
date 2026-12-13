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
        public Vector2 Push, Track;
    }

    private static JDustGrain[] jDust;
    private static Vector2 jSkyAim, jSkySmooth;
    private static bool jSkyReady;
    private static double jSkyStamp = -1;
    private static double jSkyFrozenAt, jSkySlip;
    private static float jSkyMeteorGate = 1, jSkyActivity = 1, jSkyAwake, jSkyDustOpen, jSkyRelease;
    private static bool jSkyHoldReady, jSkyFollowPaused, jSkyAwakeReady;
    private static int jSkyHoverId = -1, jSkySelectId = -1;
    private static double jSkyHoverAt, jSkySelectAt;

    // 暂停只停住已经走过的相位。重新打开后从停住的地方继续，星云不会跳到绝对时钟。
    private static double SkyNow() => (jAnimate ? jClock : jSkyFrozenAt) - jSkySlip;
    private static int jSkyCue = -1;
    private static string jSkyRoute = "未绘制"; // 诊断文字不上屏

    private readonly record struct JSkyFrame(float Activity, int Mode, float Density, float Awake, Vector2 Aim, Color Family, float FamilyMix, Color Line, float LineMix);

    private static bool TryDrawDynamicSky(JiansuSlot[] slots, bool wide)
    {
        if (!wide || Main.dedServ) return false;
        var frame = ReadJSkyFrame(slots);
        StepJSky(frame, slots);
        Vector2 size = new(Math.Max(1, JWidth), Math.Max(1, JHeight));
        Vector2 far = new(jSkySmooth.X * Jpx(4) / size.X, jSkySmooth.Y * Jpx(2.5f) / size.Y);
        Vector2 near = new(jSkySmooth.X * Jpx(8) / size.X, jSkySmooth.Y * Jpx(5) / size.Y);
        if (!DrawJiansuNebula(far, near, jSkyActivity, frame.Density, jSkyAwake, frame.Family, frame.FamilyMix, frame.Line, frame.LineMix))
            return false;
        jSkyRoute = "ZRJiansuNebula";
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
        family = line = Color.Transparent;
        familyMix = lineMix = 0;
        Span<int> counts = stackalloc int[JFamilies.Length];
        foreach (var slot in slots)
        {
            if (!slot.Unlocked || slot.Family.Length == 0) continue;
            int rank = Array.IndexOf(JFamilies, slot.Family);
            if (rank >= 0) counts[rank]++;
        }
        int qualified = 0, primary = -1, secondary = -1;
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] < 2) continue;
            qualified++;
            if (primary < 0 || counts[i] > counts[primary]) { secondary = primary; primary = i; }
            else if (secondary < 0 || counts[i] > counts[secondary]) secondary = i;
        }
        string focusName = SkyFocusFamily(slots);
        bool focus = !JObserving && focusName != null && jCloud.A > 8;
        if (focus)
        {
            family = jCloud;
            familyMix = Math.Min(.055f, jCloud.A / 255f * .055f);
        }
        if (qualified > 2)
            return;
        if (!focus && qualified == 1)
        {
            family = JFamilyColor(JFamilies[primary]);
            familyMix = .055f;
            return;
        }
        if (!focus && qualified == 2)
        {
            family = JFamilyColor(JFamilies[primary]);
            familyMix = .04f;
            line = JFamilyColor(JFamilies[secondary]);
            lineMix = .03f;
            return;
        }
        int other = -1;
        if (primary >= 0 && JFamilies[primary] != focusName) other = primary;
        else if (secondary >= 0 && JFamilies[secondary] != focusName) other = secondary;
        if (focus && other >= 0)
        {
            line = JFamilyColor(JFamilies[other]);
            lineMix = Math.Min(.03f, .08f - familyMix);
        }
    }

    private static string SkyFocusFamily(JiansuSlot[] slots)
    {
        // 宽屏剑珠布局统一读本帧的主要焦点（FocusJMotion 算出的 jFocusId），和选中态、星轨是同一个来源。
        if (SoulJiansuPlacement.WideSky)
        {
            foreach (var slot in slots)
                if (slot.Id == jFocusId && slot.Unlocked && slot.Family.Length > 0) return slot.Family;
            return null;
        }
        if (jCodex != null)
        {
            foreach (var slot in slots)
                if (slot.Id == jCodex.Slot && slot.Unlocked && slot.Family.Length > 0 && ReferenceEquals(slot.Item, jCodex.Item))
                    return slot.Family;
            return null;
        }
        if (jTrackFocus < 0) return null;
        foreach (var slot in slots)
            if (slot.Id == jTrackFocus && slot.Unlocked && slot.Family.Length > 0) return slot.Family;
        return null;
    }

    private static void StepJSky(JSkyFrame frame, JiansuSlot[] slots)
    {
        double now = jClock;
        float dt = jSkyStamp < 0 ? 0 : (float)Math.Min(.05, Math.Max(0, now - jSkyStamp));
        if (!jAnimate) dt = 0;
        jSkyStamp = now;
        if (!jAnimate && !jSkyHoldReady)
        {
            jSkyFrozenAt = now;
            jSkyHoldReady = true;
            ClearJSkyTransients(SkyNow());
        }
        else if (jAnimate && jSkyHoldReady) { jSkySlip += now - jSkyFrozenAt; jSkyHoldReady = false; }
        bool follow = frame.Mode is 0 or 3;
        bool valid = jPointer.X >= 0 && jPointer.Y >= 0 && jPointer.X <= JWidth && jPointer.Y <= JHeight;
        if (valid && follow)
            jSkyAim = Vector2.Clamp(jPointer.ToVector2() / new Vector2(JWidth, JHeight) * 2 - Vector2.One, -Vector2.One, Vector2.One);
        bool paused = frame.Mode is 1 or 2;
        if (jSkyFollowPaused && !paused && frame.Mode != 4) jSkyRelease = .25f;
        jSkyFollowPaused = paused;
        if (!jSkyReady) { jSkySmooth = jSkyAim; jSkyReady = true; }
        else if (dt > 0 && frame.Mode != 4 && !paused)
        {
            float tau = jSkyRelease > 0 ? .25f : .14f;
            jSkySmooth += (jSkyAim - jSkySmooth) * (1 - MathF.Exp(-dt / tau));
            if (jSkyRelease > 0) jSkyRelease = Math.Max(0, jSkyRelease - dt);
        }
        if (jAnimate && dt > 0)
        {
            float target = frame.Activity;
            bool entering = target > 1.02f && jSkyActivity <= 1.02f;
            bool leaving = jSkyActivity > 1.02f && target <= 1.02f;
            float tau = entering ? .45f : leaving ? .25f : target < jSkyActivity ? .1f : .3f;
            jSkyActivity += (target - jSkyActivity) * (1 - MathF.Exp(-dt / tau));
            float dustTarget = frame.Mode == 3 ? 1 : 0;
            jSkyDustOpen += (dustTarget - jSkyDustOpen) * (1 - MathF.Exp(-dt / (dustTarget > jSkyDustOpen ? .45f : .25f)));
        }
        // 觉醒进度只在首次绘制时直接取剑魂的真实状态。之后时钟没有前进的帧保持现有进度，
        // 同一时刻重复绘制不会把渐变直接跳到终点；时钟前进时才向真实状态靠近。
        if (!jSkyAwakeReady)
        {
            jSkyAwake = frame.Awake;
            jSkyAwakeReady = true;
        }
        else if (jAnimate && dt > 0)
            jSkyAwake += (frame.Awake - jSkyAwake) * (1 - MathF.Exp(-dt / .4f));
        float gate = frame.Mode == 2 ? 0 : 1;
        if (dt > 0)
            jSkyMeteorGate += (gate - jSkyMeteorGate) * (1 - MathF.Exp(-dt / (gate < jSkyMeteorGate ? .1f : .3f)));
        StepJSkyDust(frame, slots, dt);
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
        int top = 0, bottom = JHeight;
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

    private static void StepJSkyDust(JSkyFrame frame, JiansuSlot[] slots, float dt)
    {
        EnsureJSkyDust();
        bool idle = frame.Mode == 0;
        bool push = idle && jPointer.X > Jpx(130) && (jCodex == null || jPointer.X < JCodexX - 36);
        for (int i = 0; i < jDust.Length; i++)
        {
            var grain = jDust[i];
            grain.Track = Vector2.Zero;
            grain.Push *= dt <= 0 ? 1 : MathF.Exp(-dt / .55f);
            if (push)
            {
                Vector2 at = DustAt(grain, frame);
                Vector2 away = at - jPointer.ToVector2();
                float reach = Jpx(88);
                float dist = away.Length();
                if (dist < reach && dist > .01f)
                    grain.Push += away / dist * Jpx(10) * (1 - dist / reach) * dt * 8;
            }
            jDust[i] = grain;
        }
        // 宽屏的染色目标就是本帧的主要焦点；旧布局沿用「剑籍优先，其次明确点选」。
        int chosen = jFocusId;
        if (!SoulJiansuPlacement.WideSky)
        {
            chosen = -1;
            if (jCodex != null)
            {
                foreach (var slot in slots)
                    if (slot.Id == jCodex.Slot && slot.Unlocked && ReferenceEquals(slot.Item, jCodex.Item)) { chosen = slot.Id; break; }
            }
            else chosen = jTrackFocus;
        }
        if (chosen != jSkySelectId)
        {
            jSkySelectId = chosen;
            if (chosen >= 0) jSkySelectAt = SkyNow();
        }
        bool reading = frame.Mode == 1;
        if (idle)
        {
            var hover = jPointer.X >= 0 ? PickJiansuStar(slots, jView.Unproject(jPointer.ToVector2()).ToPoint()) : null;
            if (hover == null || hover.Id != jSkyHoverId) { jSkyHoverId = hover?.Id ?? -1; jSkyHoverAt = SkyNow(); }
            if (hover is { Unlocked: true } && SkyNow() - jSkyHoverAt >= .12 && dt > 0)
                PullNearestDust(jView.Project(hover.Position), 4, 8, dt);
            DriftDustAlongTracks();
        }
        var selected = chosen >= 0 ? slots.FirstOrDefault(slot => slot.Id == chosen && slot.Unlocked) : null;
        if ((idle || reading) && selected != null && SkyNow() - jSkySelectAt < .22 && dt > 0)
            PullNearestDust(jView.Project(selected.Position), 5, 10, dt);
        for (int i = 0; i < jDust.Length; i++)
        {
            var grain = jDust[i];
            if (grain.Push.Length() > Jpx(14)) grain.Push = Vector2.Normalize(grain.Push) * Jpx(14);
            jDust[i] = grain;
        }
    }

    private static void PullNearestDust(Vector2 target, int take, float reachPx, float dt)
    {
        Span<int> pick = stackalloc int[5];
        Span<float> near = stackalloc float[5];
        for (int n = 0; n < take; n++) { pick[n] = -1; near[n] = float.MaxValue; }
        float reach = Jpx(reachPx + 64);
        for (int i = 0; i < Math.Min(36, jDust.Length); i++)
        {
            float dist = Vector2.Distance(DustAt(jDust[i], default), target);
            if (dist > reach) continue;
            for (int n = 0; n < take; n++)
                if (dist < near[n])
                {
                    for (int s = take - 1; s > n; s--) { near[s] = near[s - 1]; pick[s] = pick[s - 1]; }
                    near[n] = dist;
                    pick[n] = i;
                    break;
                }
        }
        for (int n = 0; n < take; n++)
        {
            if (pick[n] < 0 || near[n] < 1) continue;
            var grain = jDust[pick[n]];
            Vector2 toward = target - DustAt(grain, default);
            float dist = toward.Length();
            if (dt <= 0) continue;
            grain.Push += toward / dist * Jpx(8) * (1 - dist / reach) * dt * 6;
            jDust[pick[n]] = grain;
        }
    }

    private static void DriftDustAlongTracks()
    {
        if (jSkyFrameLinks == null || jSkyFrameLinks.Length == 0) return;
        int used = 0;
        foreach (var link in jSkyFrameLinks)
        {
            if (link.Sequence || !link.A.Unlocked || !link.B.Unlocked || used >= 2) continue;
            Vector2 a = jView.Project(link.A.Position), b = jView.Project(link.B.Position);
            Vector2 ab = b - a;
            float length = ab.Length();
            if (length < 8) continue;
            Vector2 tangent = ab / length;
            int first = -1, second = -1;
            float firstDist = float.MaxValue, secondDist = float.MaxValue;
            for (int i = 0; i < Math.Min(36, jDust.Length); i++)
            {
                float dist = DistanceToSegment(new Vector2(jDust[i].Home.X * JWidth, jDust[i].Home.Y * JHeight), a, b);
                if (dist > Jpx(120) || dist >= secondDist) continue;
                if (dist < firstDist) { second = first; secondDist = firstDist; first = i; firstDist = dist; }
                else { second = i; secondDist = dist; }
            }
            float time = (float)SkyNow();
            void Aim(int index)
            {
                if (index < 0) return;
                var grain = jDust[index];
                grain.Track = tangent * Jpx(7) * MathF.Sin(time * .35f * grain.Speed + grain.Phase);
                jDust[index] = grain;
            }
            Aim(first);
            Aim(second);
            used++;
        }
    }

    private static Vector2 DustAt(JDustGrain grain, JSkyFrame frame)
    {
        float time = (float)SkyNow();
        Vector2 drift = new(MathF.Sin(time * .15f * grain.Speed + grain.Phase), MathF.Cos(time * .11f * grain.Speed + grain.Phase));
        return new Vector2(grain.Home.X * JWidth, grain.Home.Y * JHeight) + drift * Jpx(16) + grain.Track + grain.Push - jSkySmooth * new Vector2(Jpx(16), Jpx(10));
    }

    private static void DrawJSkyDust(JSkyFrame frame)
    {
        EnsureJSkyDust();
        float gain = frame.Mode == 2 ? .45f : MathHelper.Lerp(1, 1.15f, jSkyDustOpen);
        for (int i = 0; i < 56 && i < jDust.Length; i++)
        {
            float open = i < 36 ? 1 : jSkyDustOpen;
            if (open <= .02f) continue;
            Vector2 at = DustAt(jDust[i], frame);
            float fade = EdgeFade(at);
            JSolid(at, jDust[i].Size, new Color(145, 172, 205) * (.28f * fade * gain * open));
        }
    }

    internal static string JSkyRoute() => jSkyRoute;
    internal static float JSkyAwakeProgress() => jSkyAwake;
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
