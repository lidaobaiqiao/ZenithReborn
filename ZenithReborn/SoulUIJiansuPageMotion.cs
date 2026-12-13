using System;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 五页共用的切页动效：页签线滑行与回弹、页面入场相位、按下反馈。
// 由 03 的 SelectPage / 顶栏 / 点击入口驱动。JNow、Jpx、JElapsed、JOut、JMove 均来自既有 SoulUI。
public partial class SoulUI
{
    private static int jTurnIndex = -1, jPressIndex = -1;
    private static float jTurnAt, jTurnSourceX, jTurnSourceY, jTurnSourceWidth, jPressAt;
    private static int jTurnDirection = 1;
    private static bool jTurnFresh;
    // 剑阵返回动效：只在从其他主页回到剑阵时启动一次，给可见剑珠图标一次亮度恢复和 12px 落位。
    private static float jReturnAt = -10f;

    // 剑阵图标返回系数：动效关闭、非返回、已拖动时为 1。亮度从 32% 恢复，位置从下方 12 显示像素落稳。
    private static float JReturnAlpha() => jReturnAt < 0 || !JTurnEnabled || !JIdle ? 1f
        : .32f + .68f * JOut(JTurnPhase(jReturnAt, .2f));
    private static float JReturnY() => jReturnAt < 0 || !JTurnEnabled || !JIdle ? 0f
        : JLandY(JTurnPhase(jReturnAt, .31f), 12f);

    // 五页的视觉序号：试炼页归成长。找不到返回 -1（新页第一次出现时没有来源线）。
    private static int JTurnIndex(int id)
    {
        if (TrialPages.Contains(id)) id = SoulUIPages.Memories;
        for (int i = 0; i < JTabNames.Length; i++)
            if (NavigationPages[i] == id) return i;
        return -1;
    }

    // 暂停时仍可操作。若时钟此刻冻结，直接落定并清除活动状态，不在恢复时补播。
    private static bool JTurnEnabled => jAnimate && !Main.gamePaused && Main.instance.IsActive;

    private static void ResetJTurn()
    {
        jTurnIndex = jPressIndex = -1;
        jTurnFresh = false;
        jReturnAt = -10f;
    }

    private static float JTurnPhase(float at, float seconds, float delay = 0) =>
        JTurnEnabled ? JElapsed(at + delay, seconds) : 1f;

    private static Vector2 JTurnAnchor(int i) =>
        new(JTabBounds(i).Center.X, i == 0 && !JCompact ? 42 : 52);

    // 页签青玉线的当前状态：滑行中从旧位置向目标走，越过目标最多 4 显示像素再收回。
    private static (Vector2 Center, float Half) JTurnLine(int i)
    {
        var end = JTurnAnchor(i);
        if (i != jTurnIndex || !JTurnEnabled) return (end, 13f);
        float t = JTurnPhase(jTurnAt, .27f);
        if (t >= 1) return (end, 13f);
        var from = new Vector2(jTurnSourceX, jTurnSourceY);
        var peak = end + new Vector2(jTurnDirection * Math.Min(Jpx(4), Math.Abs(end.X - from.X) * .06f), 0);
        Vector2 center = t < .77f ? Vector2.Lerp(from, peak, JOut(t / .77f))
            : Vector2.Lerp(peak, end, JMove((t - .77f) / .23f));
        float half = t < .38f ? MathHelper.Lerp(jTurnSourceWidth, 21.45f, JMove(t / .38f))
            : t < .77f ? MathHelper.Lerp(21.45f, 11.96f, JMove((t - .38f) / .39f))
            : MathHelper.Lerp(11.96f, 13f, JMove((t - .77f) / .23f));
        return (center, half);
    }

    // 页签被点下：文字下压与回弹的起点。动效关掉时不记录。
    private static void JPressTab(int i)
    {
        jPressIndex = JTurnEnabled ? i : -1;
        jPressAt = JNow;
    }

    // 一次切页的开始：从来源线的当前位置接着走，方向按五页序号判定。打开剑宿、关闭、换魂等要调用 ResetJTurn。
    private static void BeginJTurn(int fromId, int toId)
    {
        int a = JTurnIndex(fromId), b = JTurnIndex(toId);
        if (!JNavigation || !JTurnEnabled || JCompact || b < 0) { ResetJTurn(); return; }
        if (a == b) return;
        var from = JTurnLine(a < 0 ? b : a);
        jTurnSourceX = from.Center.X;
        jTurnSourceY = from.Center.Y;
        jTurnSourceWidth = from.Half;
        jTurnDirection = a < 0 ? 1 : Math.Sign(b - a);
        jTurnIndex = b;
        jTurnAt = JNow;
        jTurnFresh = true;
        JPressTab(b);
        // 回到剑阵：来源是别的主页（或打开时直接落在剑阵不算）才启动剑珠返回动效。
        jReturnAt = toId == SoulUIPages.Weapons && a >= 0 && a != b ? JNow : -10f;
    }

    // 只在 DrawJiansuHeader 主页循环内调用一次，不要替换其他区域复用的 JActiveTab。
    private static void DrawJTurnMark(int i)
    {
        if (!JTurnEnabled) ResetJTurn();
        var mark = JTurnLine(i);
        float x = mark.Center.X, y = mark.Center.Y;
        JLine(x - mark.Half, y, x + mark.Half, y, JJade, 2);
    }

    // 按下归一化缩放：0.92 压下、1.055 回弹、归位。文字只用 0.25 倍幅度或改用 JPressY。
    private static float JPressScale(float at)
    {
        float t = JTurnPhase(at, .285f);
        return t < .21f ? MathHelper.Lerp(1, .92f, JMove(t / .21f))
             : t < .62f ? MathHelper.Lerp(.92f, 1.055f, JMove((t - .21f) / .41f))
             : MathHelper.Lerp(1.055f, 1, JMove((t - .62f) / .38f));
    }

    // 页签文字的纵向位移（画布单位）：压下 2 显示像素、上跳 3、归位。
    private static float JPressY(int i)
    {
        if (i != jPressIndex) return 0;
        float t = JTurnPhase(jPressAt, .285f);
        return Jpx(t < .21f ? 2 * JMove(t / .21f)
             : t < .62f ? MathHelper.Lerp(2, -3, JMove((t - .21f) / .41f))
             : -3 * (1 - JMove((t - .62f) / .38f)));
    }

    // 页面入场相位 0–1：本页是这次切换的目标才开始播，其他情况直接 1。seconds 是时长，delay 是错峰延迟。
    private static float JEnterPhase(float seconds, float delay = 0)
    {
        if (!JTurnEnabled) { ResetJTurn(); return 1; }
        if (!jTurnFresh || jTurnIndex < 0 || JTurnIndex(page) != jTurnIndex) return 1;
        return JTurnPhase(jTurnAt, seconds, delay);
    }

    // 入场横移（画布增量）：从切换方向 22 显示像素之外接近。用于图形层，正文与命中留在最终位置。
    private static float JEnterX() => jTurnDirection * Jpx(22) * (1 - JOut(JEnterPhase(.23f)));

    // 入场透明度：从 32% 提到 100%。
    private static float JEnterAlpha() => .32f + .68f * JOut(JEnterPhase(.18f));

    // 内容落位的纵向增量：从下方 distance 显示像素上移，越过 3 像素再落稳，约 310 ms。
    private static float JLandY(float t, float distance)
    {
        float peak = Math.Min(3f, distance * .15f);
        return Jpx(t < .72f ? MathHelper.Lerp(distance, -peak, JOut(t / .72f))
                    : MathHelper.Lerp(-peak, 0, JMove((t - .72f) / .28f)));
    }
}
