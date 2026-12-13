using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 观境与画景的事件层：领域和常驻只读，From/To 表示画面，绝不回写 environmentFocus。
// G3 功能组实现 JEnvViewTarget()；画景组只读取 JRealmShot。参照 07-观境与画景接口.cs.txt。
public partial class SoulUI
{
    // 一份画景快照：From 为 None 表示没有换景。Phase 由画景组按各层时长自行采样。
    private readonly record struct JRealmShot(
        E From, E To, bool FromOwned, bool Owned, int Direction, float Age,
        float View, float Reveal, bool Domain, bool Resident, float Clock, Vector2 Gaze)
    {
        public float Phase(float span, float delay = 0) =>
            JMove(Math.Clamp((Age - delay) / span, 0f, 1f));
    }

    private static E jRealmWatch, jRealmFrom, jRealmTo;
    private static bool jRealmByButton, jRealmOBlock, jRealmOwned, jRealmFromOwned;
    private static float jRealmMixFrom, jRealmMixAt, jRealmSwitchAt, jRealmRevealAt;
    private static int jRealmDirection = 1;
    private static E jRealmRevealId;
    private static float jRealmTitleReveal = 1f;
    private static float JRealmTitleAlpha(E id) =>
        jRealmTo == id ? JMove((jRealmTitleReveal - .64f) / .235f) : 1f;
    private static float JRealmSummaryAlpha(E id) =>
        jRealmTo == id ? JMove((jRealmTitleReveal - .80f) / .20f) : 1f;
    private sealed class JRealmDiscoveries { public int Pending, Played; }
    private static readonly Dictionary<string, JRealmDiscoveries> jRealmDiscoveries = new();

    // 从真实发现事件记录到本次会话，关闭界面不会丢。界面不写收藏、领域或存档。
    internal static void RecordJRealmDiscovery(SoulItem soul, int bits)
    {
        if (Main.dedServ || soul == null || string.IsNullOrEmpty(soul.SoulId)) return;
        bits &= soul.EnvironmentCollection & EnvironmentRules.All;
        if (bits == 0) return;
        lock (jRealmDiscoveries)
        {
            if (!jRealmDiscoveries.TryGetValue(soul.SoulId, out var state))
                jRealmDiscoveries[soul.SoulId] = state = new();
            state.Pending |= bits & ~state.Played;
        }
    }

    private static bool JRealmDiscoveryFor(SoulItem soul, E target, bool consume)
    {
        int bit = EnvironmentRules.Bit(target);
        if (string.IsNullOrEmpty(soul.SoulId)) return false;
        lock (jRealmDiscoveries)
        {
            if (!jRealmDiscoveries.TryGetValue(soul.SoulId, out var state) ||
                (state.Pending & bit) == 0) return false;
            if (consume)
            {
                state.Pending &= ~bit;
                state.Played |= bit;
            }
            return true;
        }
    }

    private static void ClearJRealmDiscoveries()
    {
        lock (jRealmDiscoveries) jRealmDiscoveries.Clear();
    }
    private static Vector2 jRealmGaze;
    private static float jRealmGazeAt;
    private static bool JRealmViewing => jRealmWatch != E.None;

    // 观境的展开度：按住 O 或锁定按钮时向 1 过渡，退出回到 0。
    private static float JRealmMix
    {
        get
        {
            float goal = JRealmViewing ? 1f : 0f;
            if (!JUiMotion) return goal;
            return MathHelper.Lerp(jRealmMixFrom, goal, JMove(JUiElapsed(jRealmMixAt, JRealmViewing ? .32f : .22f)));
        }
    }

    // 公共顶栏与底栏的可见度：观境展开时退去。
    private static float JRealmChrome => 1f - JMove(Math.Min(1f, JRealmMix * 1.4f));

    // 进入观境。按钮为锁定观境，按住 O 为临时观境。只有已收集的境能进。
    private static bool BeginJRealmView(SoulItem soul, E id, bool button)
    {
        if (soul == null || JRealmViewing || !EnvironmentRules.Has(soul.EnvironmentCollection, id)) return false;
        jRealmMixFrom = JRealmMix;
        jRealmMixAt = JUiNow;
        jRealmWatch = id;
        jRealmByButton = button;
        return true;
    }

    private static bool EndJRealmView()
    {
        if (!JRealmViewing) return false;
        jRealmMixFrom = JRealmMix;
        jRealmMixAt = JUiNow;
        jRealmWatch = E.None;
        jRealmByButton = false;
        jRealmOBlock = Main.keyState.IsKeyDown(Keys.O);
        return true;
    }

    private static void ResetJRealmView()
    {
        jRealmWatch = jRealmFrom = jRealmTo = jRealmRevealId = E.None;
        jRealmByButton = jRealmOBlock = jRealmOwned = jRealmFromOwned = false;
        jRealmMixFrom = 0f;
        jRealmMixAt = jRealmSwitchAt = jRealmRevealAt = jRealmGazeAt = JUiNow;
        jRealmGaze = Vector2.Zero;
        jRealmDirection = 1;
        jRealmTitleReveal = 1f;
    }

    // 观境中左右键沿长卷顺序翻已收集的境。
    private static void StepJRealmView(int direction)
    {
        int pos = (int)jRealmWatch - 1;
        for (int step = 1; step <= 21; step++)
        {
            E next = (E)(1 + (pos + direction * step + 21) % 21);
            if (!EnvironmentRules.Has(editing.EnvironmentCollection, next)) continue;
            jRealmWatch = next;
            jRealmDirection = direction;
            break;
        }
    }

    // UpdateJiansuInput：算完 jPointer 后、JSearchKeys 与 JiansuPageKeys 前调用。Esc 由 ExitJBookLayer 优先关观境。
    private static bool HandleJRealmKeys()
    {
        if (page != SoulUIPages.Environments || !JNavigation || JCompact || editing == null) return false;
        if (!Main.instance.IsActive || JTyping || Main.blockInput || Main.drawingPlayerChat ||
            Main.editSign || Main.editChest || !Main.mouseItem.IsAir)
        { if (JRealmViewing) EndJRealmView(); return false; }
        bool Down(Keys k) => Main.keyState.IsKeyDown(k);
        bool Hit(Keys k) => Down(k) && !Main.oldKeyState.IsKeyDown(k);
        if (!Down(Keys.O)) jRealmOBlock = false;
        if (!JRealmViewing)
        {
            if (jRealmOBlock || !Hit(Keys.O) || Down(Keys.LeftControl) || Down(Keys.RightControl) ||
                Down(Keys.LeftAlt) || Down(Keys.RightAlt) || !LoadJiansuFonts()) return false;
            if (!BeginJRealmView(editing, JEnvViewTarget(JEnvRead(editing)), false)) return false;
        }
        else if (!EnvironmentRules.Has(editing.EnvironmentCollection, jRealmWatch) ||
            (!jRealmByButton && !Down(Keys.O)) ||
            (jRealmByButton && (Hit(Keys.O) || Main.mouseLeft && Main.mouseLeftRelease || Main.mouseRight && Main.mouseRightRelease)))
            EndJRealmView();
        else if (Hit(Keys.Left)) StepJRealmView(-1);
        else if (Hit(Keys.Right)) StepJRealmView(1);
        if (Main.mouseLeft) Main.mouseLeftRelease = false;
        if (Main.mouseRight) Main.mouseRightRelease = false;
        PlayerInput.ScrollWheelDelta = 0;
        return true;
    }

    // 每帧读一份画景快照。切换目标时旧境成为 From，各层按方向错速过渡；0.65 秒后离场层清掉。
    private static JRealmShot ReadJRealmShot(SoulItem soul, E reading, JPageFrame f)
    {
        E target = JRealmViewing ? jRealmWatch : reading;
        if (EnvironmentRules.Bit(target) == 0) target = E.Forest;
        bool owned = EnvironmentRules.Has(soul.EnvironmentCollection, target);
        if (target != jRealmTo)
        {
            bool priorDominates = jRealmFrom != E.None && JUiNow - jRealmSwitchAt < .175f;
            if (!priorDominates) { jRealmFrom = jRealmTo; jRealmFromOwned = jRealmOwned; }
            if (!JRealmViewing) jRealmDirection = (int)target < (int)jRealmTo ? -1 : 1;
            jRealmTo = target;
            jRealmSwitchAt = JUiNow;
            if (target != jRealmRevealId) jRealmRevealId = E.None;
        }
        jRealmOwned = owned;
        // 等普通读面真正看到该境才取走通知；快速换景中不重叠播放。关闭动效也消费，但直接显示终态。
        bool settled = jRealmFrom == E.None || JUiNow - jRealmSwitchAt >= JRealmSceneBlend;
        bool staged = owned && JEnvCanReveal(target) && JRealmDiscoveryFor(soul, target, settled);
        if (settled && staged)
        {
            jRealmRevealId = JUiMotion ? target : E.None;
            jRealmRevealAt = JUiNow;
        }
        if (!JUiMotion)
        {
            // 即使舞台尚在换景，静态终态也算展示过，不在恢复动画时补播。
            if (staged && !settled) JRealmDiscoveryFor(soul, target, true);
            jRealmFrom = jRealmRevealId = E.None;
            jRealmMixFrom = JRealmViewing ? 1f : 0f;
            jRealmGaze = Vector2.Zero;
        }
        float age = jRealmFrom == E.None ? 1f : JUiNow - jRealmSwitchAt;
        if (age >= .65f) jRealmFrom = E.None;
        float reveal = target == jRealmRevealId && owned ? JUiElapsed(jRealmRevealAt, 1.12f) :
            staged && !settled && JUiMotion ? 0f : 1f;
        if (reveal >= 1) jRealmRevealId = E.None;
        jRealmTitleReveal = reveal;
        var v = f.Pointer;
        // 鼠标视差：目标值 −1..1，指数平滑跟随。
        var goal = new Vector2(Math.Clamp(1f - 2f * v.X / JWidth, -1f, 1f), Math.Clamp(1f - 2f * v.Y / JHeight, -1f, 1f));
        float dt = Math.Clamp(JUiNow - jRealmGazeAt, 0f, .05f);
        jRealmGazeAt = JUiNow;
        if (JUiMotion) jRealmGaze = Vector2.Lerp(jRealmGaze, goal, 1f - MathF.Exp(-9f * dt));
        return new(jRealmFrom, target, jRealmFromOwned, owned, jRealmDirection, age, JRealmMix, reveal,
            soul.DomainEnvironment == target, EnvironmentRules.Has(soul.EnvironmentBlessings, target),
            jAnimate ? JNow : 0f, jRealmGaze);
    }
}
