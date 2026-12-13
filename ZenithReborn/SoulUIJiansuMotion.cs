using Microsoft.Xna.Framework;
using System.Diagnostics;
using System.IO;
using Terraria;

namespace ZenithReborn;

// 剑宿只有一个游戏时钟。输入改目标，画面采样当前值，物品与战斗只读已提交的剑位。
public partial class SoulUI
{
    private static bool jAnimate = true;
    private static double jClock;
    private static float jFrozenRing;
    private static float JNow => (float)jClock;

    // 翻阅控件用现实时间，不靠战斗更新；星空、剑阵仍用原游戏时钟。
    private static readonly Stopwatch jUiClock = Stopwatch.StartNew();
    private static double jUiTimeOffset;
    private static bool jUiSawBlur;
    private static bool JUiMotion
    {
        get
        {
            if (!Main.instance.IsActive) { jUiSawBlur = true; return false; }
            if (jUiSawBlur)
            {
                jUiSawBlur = false;
                // 已经显示过终态，不让聚焦后短暂倒回到半透明。
                jUiTimeOffset += 2;
            }
            return jAnimate;
        }
    }
    private static float JUiNow
    {
        get
        {
            _ = JUiMotion;
            return (float)(jUiClock.Elapsed.TotalSeconds + jUiTimeOffset);
        }
    }
    private static float JUiElapsed(float start, float duration) =>
        JUiMotion ? JUnit((JUiNow - start) / duration) : 1f;
    private static Rectangle JMotionButton => JCompact ? new(JWidth - 441, 6, 90, 52) : new(JRight + 8, 14, 90, 38);
    private static string JMotionPath => Path.Combine(Main.SavePath, "ModConfigs", "ZenithReborn.motion");

    public override void UpdateUI(GameTime gameTime)
    {
        if (Main.dedServ || Main.gameMenu || !JNavigation || Main.gamePaused || !Main.instance.IsActive) return;
        jClock += Math.Min(1d / 30, gameTime.ElapsedGameTime.TotalSeconds);
    }

    private static void ToggleJMotion()
    {
        jAnimate = !jAnimate;
        jUiTimeOffset += 2;
        jFrozenRing = JNow;
        ClearJMotion();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(JMotionPath));
            File.WriteAllText(JMotionPath, jAnimate ? "on" : "off");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { DomainNote(false, "动效已切换，本次选择未能保存。"); }
    }

    private static float JUnit(float x) => Math.Clamp(x, 0, 1);
    private static float JOut(float x) => 1 - MathF.Pow(1 - JUnit(x), 3);
    private static float JMove(float x)
    {
        x = JUnit(x);
        return x * x * (3 - 2 * x);
    }
    private static float JElapsed(float start, float duration) => jAnimate ? JUnit((JNow - start) / duration) : 1;

    // 中断时从当前样本重新起步，退出比进入短。
    private sealed class JTween
    {
        private float from, target, at, span;
        public float Value => !jAnimate || span <= 0 ? target :
            MathHelper.Lerp(from, target, target > from ? JOut((JNow-at)/span) : MathF.Pow(JUnit((JNow-at)/span), 2));
        public void Set(float next, float seconds, float delay = 0)
        {
            if (next == target) return;
            from = Value;
            target = next;
            at = JNow + delay;
            span = jAnimate ? seconds : 0;
        }
        public void Snap(float value) { from = target = value; span = 0; }
    }

    private sealed class JMotionNode
    {
        public Item Item;
        public Vector2 Origin, Target, At;
        public float Started, Duration, Ripple = -100, Land = -100;
        public bool Returning, Yielding, Dragged;
        public readonly JTween Selected = new(), Contrast = new(), Rays = new(), Hover = new(), Lift = new(), Active = new(), Label = new();
        public readonly Queue<(Vector2 Point, float Time)> Trail = new();
    }

    private static readonly Dictionary<int, JMotionNode> jNodes = new();
    private static readonly JTween jQuiet = new();
    private static int jLastFixed = -1, jLastHover = -1, jLit = -1, jScrollTarget = -1;
    // 本帧主要焦点剑星的槽号，-1 表示没有。宽屏剑珠布局下，选中态、射线、星轨高亮和星云染色都从它来，
    // 别的绘制模块也读它，不再各算各的。
    private static int jFocusId = -1;
    private static float jBusyUntil, jSwitchAt, jScrollAt, jScrollStart, jFocusAt;
    private static Color jCloud, jCloudFrom, jCloudTo;
    private static float jCloudAt;
    private static float JAmbient => jAnimate ? 1 - .5f * jQuiet.Value : 0;
    private static void JBusy(float seconds) => jBusyUntil = Math.Max(jBusyUntil, JNow + seconds);

    private static void ClearJMotion()
    {
        jNodes.Clear();
        jLastFixed = jLastHover = jLit = jScrollTarget = -1;
        jBusyUntil = jSwitchAt = -100;
        jQuiet.Snap(0);
        jCloud = jCloudFrom = jCloudTo = Color.Transparent;
        jOldHint = jHint = null;
        jFlight = null;
        jCompare = null;
        jDetail = jOutgoing = null;
        jStarStates.Clear();
        jSegments.Clear();
        jCommitted.Clear();
        jSeenTracks = false;
    }

    private static void ProjectJMotion(JiansuSlot[] stars, JiansuSeat[] seats)
    {
        int moving = JPreviewMove ? jiansuDrag.Slot : -1;
        for (int i = 0; i < stars.Length; i++)
        {
            var star = stars[i];
            if (!jNodes.TryGetValue(star.Id, out var n) || !ReferenceEquals(n.Item, star.Item))
            {
                jNodes[star.Id] = n = new() { Item = star.Item, At = star.Position, Target = star.Position };
                n.Active.Snap(star.Unlocked ? 1 : 0);
                n.Label.Snap(0);
            }
            bool drag = moving == star.Id;
            bool yield = moving >= 0 && !drag && star.Position != seats[i].Position;
            if (n.Dragged && !drag) { n.Land = JNow; JBusy(.35f); }
            if (!jAnimate || drag || yield)
            {
                n.Duration = 0;
                n.At = n.Target = star.Position;
            }
            else if (n.Target != star.Position)
            {
                float distance = Vector2.Distance(star.Position, n.At);
                n.Origin = n.At;
                n.Target = star.Position;
                n.Returning = n.Yielding || n.Dragged;
                n.Started = JNow + (n.Returning ? 0 : .038f * JUnit(distance / 900));
                n.Duration = n.Returning ? .28f : .36f;
                JBusy(n.Duration + .04f);
            }
            if (n.Duration > 0)
            {
                float p = JElapsed(n.Started, n.Duration);
                float f = n.Returning ? 1 + (p - 1) * (p - 1) * (2 * p - 1) : JMove(p);
                n.At = Vector2.Lerp(n.Origin, n.Target, f);
                if (p >= 1) n.Duration = 0;
            }
            n.Dragged = drag;
            n.Yielding = yield;
            n.Active.Set(star.Unlocked ? 1 : 0, star.Unlocked ? .2f : .15f);
            n.Lift.Set(drag ? 1 : 0, drag ? .08f : .27f);
            while (n.Trail.TryPeek(out var old) && JNow-old.Time >= .19f) n.Trail.Dequeue();
            if (jAnimate && star.Unlocked && (drag || n.Duration > 0 && !n.Returning) &&
                (n.Trail.Count == 0 || n.Trail.Last().Time != JNow)) n.Trail.Enqueue((n.At, JNow));
            stars[i] = star with { Position = n.At };
        }
    }

    private static JiansuSlot JPickDisplayed(JiansuSlot[] stars, Point pointer)
    {
        foreach (var star in stars)
        {
            Vector2 at = jNodes.TryGetValue(star.Id, out var n) && ReferenceEquals(n.Item, star.Item) &&
                n.Target == star.Position && n.Duration > 0 ? n.At : star.Position;
            if (SoulJiansuPlacement.HitBox(at).Contains(pointer)) return star with { Position = at };
        }
        return null;
    }

    private static void FocusJMotion(JiansuSlot[] stars, JiansuSlot fixedStar, JiansuSlot hover, JiansuLink[] tracks)
    {
        int pinned = fixedStar?.Id ?? -1, temp = hover?.Id ?? -1;
        if (pinned != jLastFixed)
        {
            jSwitchAt = JNow + (jLastFixed >= 0 ? .075f : 0);
            jLastFixed = pinned;
            JBusy(.85f);
        }
        if (temp != jLastHover)
        {
            jLastHover = temp;
            if (temp >= 0 && temp != pinned) jNodes[temp].Ripple = JNow;
            JBusy(.34f);
        }
        int lit = temp >= 0 ? temp : pinned;
        bool draggingNow = jiansuHostDrag != null || jiansuDrag is { Moving: true };
        if (draggingNow)
        {
            int dropId = jiansuHostDrag?.Drop is { Allowed: true, Slot: >= 0 } drop ? drop.Slot : -1;
            if (jiansuDrag is { Moving: true, Swap: >= 0 }) dropId = jiansuDrag.Swap;
            lit = dropId;
        }
        // 宽屏剑珠布局：剑籍打开时固定到它所属的在阵剑，悬停别的星不夺走；背包剑的剑籍没有星，旧高亮一并清掉。
        // 观星时不强调任何人。没有剑籍时沿用上面的「先悬停、再明确点选」。紧凑和旧三栏不变。
        if (SoulJiansuPlacement.WideSky)
        {
            if (JObserving) lit = -1;
            else if (!draggingNow && jCodex != null)
            {
                lit = -1;
                foreach (var star in stars)
                    if (star.Id == jCodex.Slot && star.Unlocked && ReferenceEquals(star.Item, jCodex.Item)) lit = star.Id;
            }
        }
        jFocusId = lit;
        if (lit != jLit) { jFocusAt = JNow; jLit = lit; }
        if (!JIdle || Main.mouseLeft || Main.keyState != Main.oldKeyState) JBusy(.16f);
        jQuiet.Set(JNow < jBusyUntil ? 1 : 0, JNow < jBusyUntil ? .06f : .18f);
        // 星云染色和选中态用同一个目标。
        // 宽屏的染色目标就是本帧的主要焦点，和选中态、星轨用同一个来源；旧布局沿用「剑籍优先，其次固定选中」。
        JiansuSlot tintStar = SoulJiansuPlacement.WideSky
            ? stars.FirstOrDefault(star => star.Id == jFocusId && star.Unlocked && star.Family.Length > 0)
            : jCodex != null
                ? stars.FirstOrDefault(star => star.Id == jCodex.Slot && star.Unlocked && star.Family.Length > 0 && ReferenceEquals(star.Item, jCodex.Item))
                : fixedStar is { Unlocked: true, Family.Length: > 0 } ? fixedStar : null;
        Color tint = tintStar == null ? Color.Transparent : JFamilyColor(tintStar.Family);
        if (tint != jCloudTo) { jCloudFrom = jCloud; jCloudTo = tint; jCloudAt = JNow; }
        jCloud = Color.Lerp(jCloudFrom, jCloudTo, JMove(JElapsed(jCloudAt,.85f)));
        string query = JQuery(SoulUIPages.Weapons).Trim();
        string glowFamily = null;
        if (jCodexGlow == 2 && jCodex?.Item is { IsAir: false } codexItem)
            glowFamily = jCodex.Slot >= 0
                ? stars.FirstOrDefault(s => s.Id == jCodex.Slot && ReferenceEquals(s.Item, codexItem))?.Family
                : JiansuFamily(codexItem.type);
        foreach (var star in stars)
        {
            var n = jNodes[star.Id];
            bool chosen = star.Id == (SoulJiansuPlacement.WideSky ? jFocusId : pinned);
            bool over = star.Id == temp;
            bool found = query.Length > 0 && (HasText(star.Item.Name,query) || JMatchesWeapon(star.Item.type,query)
                || HasText(star.RoleName+star.Number,query));
            bool target = jiansuDrag?.Swap == star.Id || jiansuHostDrag?.Drop?.Slot == star.Id;
            bool answer = (glowFamily is { Length: > 0 } && star.Family == glowFamily)
                || (jCodexGlow == 1 && jCodex is { Slot: >= 0 } && tracks.Any(t => !t.Sequence &&
                    (t.A.Id == jCodex.Slot && t.B.Id == star.Id || t.B.Id == jCodex.Slot && t.A.Id == star.Id)));
            bool dragging = jiansuHostDrag != null || jiansuDrag is { Moving: true };
            bool dropOk = jiansuHostDrag?.Drop is { Allowed: true, Slot: >= 0 } placed && placed.Slot == star.Id
                || jiansuDrag is { Moving: true, Swap: >= 0 } moving && moving.Swap == star.Id;
            bool codexPick = !dragging && jCodex?.Slot == star.Id && ReferenceEquals(jCodex.Item, star.Item);
            bool identify = chosen || over || found || target || answer || codexPick || JShowNames || n.Dragged;
            bool connected = lit>=0 && tracks.Any(t => !t.Sequence &&
                (t.A.Id == lit && t.B.Id == star.Id || t.B.Id == lit && t.A.Id == star.Id));
            if (dragging)
            {
                n.Selected.Snap(0);
                n.Label.Snap(dropOk || n.Dragged ? 1 : 0);
                n.Hover.Snap(dropOk ? 1 : 0);
                n.Contrast.Set(dropOk ? 0 : .42f, .12f);
                n.Rays.Set(dropOk ? 1 : 0, .12f);
                continue;
            }
            n.Selected.Set(chosen && star.Unlocked ? 1 : 0, chosen ? .17f : .075f,
                chosen ? Math.Max(0,jSwitchAt-JNow) : 0);
            float dim = jCodexGlow != 0 && !identify ? .36f : lit >= 0 && !identify ? (connected ? .12f : .36f) : 0;
            n.Contrast.Set(dim, .16f);
            n.Label.Set(identify ? 1 : 0, identify ? .12f : .16f);
            n.Hover.Set(over || answer ? 1 : 0, over || answer ? .15f : .1f);
            n.Rays.Set(chosen || over || codexPick ? 1 : 0, chosen || over || codexPick ? .17f : .075f,
                chosen ? Math.Max(0, jSwitchAt-JNow) : 0);
        }
    }

    private static void RevealJRow(JiansuLibrary shelf, int id)
    {
        var row = shelf.Rows.FirstOrDefault(r => r.Entry.Slot?.Id == id);
        if (row == null || VisibleJiansuRow(row.Bounds)) { jScrollTarget = -1; return; }
        int delta = row.Bounds.Top < JiansuLibraryList.Top ? row.Bounds.Top - JiansuLibraryList.Top - 12 :
            row.Bounds.Bottom - JiansuLibraryList.Bottom + 10;
        int target = Math.Clamp(shelf.Scroll + delta, 0, shelf.Limit);
        if (target == jScrollTarget) return;
        jScrollTarget = target;
        jScrollAt = JNow;
        jScrollStart = shelf.Scroll;
    }

    private static void TickJScroll()
    {
        if (jScrollTarget < 0) return;
        float t = JElapsed(jScrollAt,.25f);
        jiansuLibraryScroll = (int)MathF.Round(MathHelper.Lerp(jScrollStart,jScrollTarget,JOut(t)));
        if (t >= 1) jScrollTarget = -1;
    }

    private static string jHint, jOldHint;
    private static float jHintAt;
    // 底部闲置提示里「? 帮助」这一帧所在的矩形，供顶栏那组判断点击；没画出来的帧是空矩形。
    private static Rectangle jHelpBounds;
    private static void DrawJHint(string hint)
    {
        jHelpBounds = default;
        if (jHint != hint)
        {
            bool dragLine(string line) => line != null && (line.Contains("松手") || line.Contains("拖入天幕") || line.Contains("右键取消"));
            bool snap = dragLine(jHint) || dragLine(hint);
            jOldHint = snap ? null : jHint;
            jHint = hint;
            jHintAt = snap ? JUiNow - 1 : JUiNow;
        }
        float p = jOldHint == null ? 1 : JUiElapsed(jHintAt,.1f);
        bool acting = jiansuDrag is { Moving: true } || jiansuHostDrag != null;
        float size = JCompact ? JCompactSize : acting ? JMain : JRead;
        float fade = p < .45f ? 1 - p / .45f : (p - .45f) / .55f;
        string shown = p < .45f ? jOldHint : hint;
        if (string.IsNullOrEmpty(shown)) return;
        float x = 28, gap = JCompact ? 18 : 28, limit = JWidth - 36, y = JBottom + (JCompact ? 28 : 20);
        foreach (string part in shown.Split(" · "))
        {
            if (part.Length == 0 || x >= limit) continue;
            string line = JFit(jBody, part, size, Math.Max(48, (int)(limit - x)));
            int key = JHintKeyWidth(part);
            if (key > 0 && line.Length > key)
            {
                // 快捷键统一淡金，动作文字再用这一段本来的颜色。按键后面有空格就跳过那个空格。
                float width = JMeasure(jBody, line[..key], size);
                int rest = key < line.Length && line[key] == ' ' ? key + 1 : key;
                JText(jBody, line[..key], x, y, size, JPale * fade);
                JText(jBody, line[rest..], x + width + size * .3f, y, size, JHintColor(part) * fade);
                // 闲置提示里的「? 帮助」可以点，记下它这一帧的位置。
                if (part == "? 帮助") jHelpBounds = new((int)x, (int)(y - size), (int)JMeasure(jBody, line, size), (int)(size * 1.5f));
            }
            else JText(jBody, line, x, y, size, JHintColor(part) * fade);
            x += JMeasure(jBody, line, size) + gap;
        }
    }

    // 段首如果是快捷键，返回它的长度；否则为 0。写法不同但属于同一类，配色要一致。
    private static int JHintKeyWidth(string part)
    {
        // 长的写法排在前面，免得被短的前缀截断（「Shift+左键取回」不能只认「Shift+」后面到空格为止）。
        foreach (string key in new[] { "Shift+左键", "Shift+拖动", "按住 Alt", "按住 O", "P / Esc", "Alt", "O", "?", "Esc", "P", "F6", "右键", "左键" })
            if (part == key || part.StartsWith(key + " ", StringComparison.Ordinal)) return key.Length;
        if (part.StartsWith("Ctrl+", StringComparison.Ordinal) || part.StartsWith("Shift+", StringComparison.Ordinal))
        {
            int space = part.IndexOf(' ');
            return space < 0 ? part.Length : space;
        }
        return 0;
    }

    private static Color JHintColor(string part)
    {
        if (part.Contains("攻速") || part.Contains('%')) return JJade;
        if (part.Contains("取消") || part.Contains("不能") || part.Contains("失败") || part.Contains("移出"))
            return new Color(242, 151, 120);
        return JPaper;
    }
}
