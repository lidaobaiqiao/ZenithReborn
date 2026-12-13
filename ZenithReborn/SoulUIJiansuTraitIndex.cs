using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 特性名录的索引列、工具行与空结果：只排布局、画出来、把点击翻译成操作意图，不改页面状态。
public partial class SoulUI
{
    // 索引列与工具行的布局（画布单位）。每帧重算，绘制和命中共用这一份。
    private sealed record JTraitIndexLayout(Rectangle Label, Rectangle[] Categories, Rectangle ScopeLive, Rectangle ScopeAll, Rectangle Find);

    // 名录为空时的一块：一句说明，加上此刻可点的「查看全部特性」「清空查找」。没有的按钮是空矩形。
    // TextX、TextY 是说明文字的位置：绘制只拿到这一份布局，两个按钮也都从它往下排。
    private sealed record JTraitEmptyLayout(string Text, Rectangle Expand, Rectangle Clear, float TextX, float TextY);

    // 量宽和绘制共用这几段文字：按钮宽度按它们量，画出来的也得是同一句。
    private const string JTraitLiveText = "当前生效", JTraitAllText = "全部特性",
        JTraitExpandText = "查看全部特性", JTraitClearText = "清空查找";

    // 行内垂直居中时传给 JText 的 y 就是行中心：JText 的 y 约在字面正中（基线在 y 往下 0.36 个字号，字面上下基本对称），
    // 和页签、模式按钮、搜索签的居中口径一致。索引列、工具行和空结果都只从这里取。
    private static float JTraitIndexMiddleY(Rectangle row) => row.Center.Y;

    // 青玉短线，标出此刻所在的项：从文字左缘起，线宽不小于 2。
    private static void JTraitIndexMark(float x, float y, float alpha = 1) => JLine(x, y, x + Jpx(36), y, JJade * alpha, Math.Max(2f, Jpx(2)));

    // 索引列与工具行的布局。输入和绘制每帧各算一次，口径只有这一份。
    private static JTraitIndexLayout BuildJTraitIndex(JTraitAreas areas)
    {
        int labelHeight = areas.Bar.Height, gap = areas.Viewport.Top - areas.Bar.Bottom;
        int rowHeight = Math.Max(1, (areas.Index.Height - labelHeight - gap) / 8);
        float size = Jpx(26);
        // [0] 是全目，[1..7] 是各类。计数为零的也照样排，分类始终可点。
        var categories = new Rectangle[8];
        for (int i = 0; i < categories.Length; i++)
            categories[i] = new Rectangle(areas.Index.X, areas.Index.Y + labelHeight + gap + i * rowHeight, areas.Index.Width, rowHeight);
        // 输入路径也会走到这里，无界面的检查里字体可能还没加载，所以量宽走 JTMeasure（字体已加载时就是 JMeasure）。
        var liveScope = new Rectangle(areas.Bar.X, areas.Bar.Y, (int)(JTMeasure(JTraitLiveText, size) + Jpx(16)), areas.Bar.Height);
        var allScope = new Rectangle(liveScope.Right + (int)Jpx(40), areas.Bar.Y, (int)(JTMeasure(JTraitAllText, size) + Jpx(16)), areas.Bar.Height);
        int findWidth = Math.Min((int)Jpx(250), Math.Max(1, areas.Bar.Right - allScope.Right - (int)Jpx(74)));
        var find = new Rectangle(areas.Bar.Right - findWidth, areas.Bar.Y, findWidth, areas.Bar.Height);
        return new JTraitIndexLayout(new Rectangle(areas.Index.X, areas.Index.Y, areas.Index.Width, labelHeight), categories, liveScope, allScope, find);
    }

    private static void DrawJTraitIndex(JTraitIndexLayout layout, JTraitAreas areas, JTraitFrame frame, string query)
    {
        float size = Jpx(26), countSize = Jpx(21), indent = Jpx(6);
        // 「分类」标签，以及标签行和工具行各自的底边线。
        JText(jBody, "分类", layout.Label.X, JTraitIndexMiddleY(layout.Label), size, JMuted);
        JLine(layout.Label.X, layout.Label.Bottom, layout.Label.Right, layout.Label.Bottom, JPaper * .15f, 1);
        JLine(areas.Bar.X, areas.Bar.Bottom, areas.Bar.Right, areas.Bar.Bottom, JPaper * .15f, 1);
        // 八个分类按钮：名字靠左，计数靠右。当前项带青玉短线；指针停在行上也变青玉。
        for (int i = 0; i < layout.Categories.Length; i++)
        {
            Rectangle row = layout.Categories[i];
            bool current = catalogFilter == i;
            JText(jBody, i == 0 ? "全目" : SoulTraits.CategoryName((TraitCategory)(i - 1)), row.X + indent,
                JTraitIndexMiddleY(row), size, current || JHover(row) ? JJade : JPaper);
            // 入页时八个分类按顺序每行错开 14ms，和名录前六行的玉点同一节奏。
            if (current)
            {
                float enter = JOut(JEnterPhase(.18f, .014f * Math.Min(7, i)));
                JTraitIndexMark(row.X + indent, row.Bottom - JHeight * .006f, enter);
            }
            JText(jBody, frame.Counts[i].ToString(), row.Right - indent, JTraitIndexMiddleY(row), countSize,
                frame.Counts[i] == 0 ? JDim : JMuted, 1);
        }
        // 两个范围按钮在工具行左端，查找框在右端。
        DrawJTraitScope(layout.ScopeLive, JTraitLiveText, activeTraitsOnly);
        DrawJTraitScope(layout.ScopeAll, JTraitAllText, !activeTraitsOnly);
        Rectangle box = layout.Find;
        JLine(box.X, box.Bottom, box.Right, box.Bottom, (JHover(box) || JTyping ? JJade : JDim) * .9f, 1);
        // 输入中在词尾带一根光标；没有词时画占位。放不下就截断加省略号。
        bool hasQuery = query.Length > 0;
        JText(jBody, JFit(jBody, JTyping ? query + "│" : hasQuery ? query : "Ctrl + F", size, (int)(box.Width - Jpx(16))),
            box.X + Jpx(8), JTraitIndexMiddleY(box), size, JTyping || hasQuery ? JJade : JDim);
        JText(jBody, "查找", box.X - Jpx(8), JTraitIndexMiddleY(box), size, JPaper, 1);
    }

    // 工具行的一个范围按钮：文字靠左。当前范围带青玉短线，另一个指针停上去才变青玉。
    private static void DrawJTraitScope(Rectangle bounds, string label, bool current)
    {
        float size = Jpx(26), y = JTraitIndexMiddleY(bounds);
        JText(jBody, label, bounds.X, y, size, current || JHover(bounds) ? JJade : JPaper);
        // 短线在文字下沿再往下约三分之一个字号，和工具行底边线留出距离。
        if (current) JTraitIndexMark(bounds.X, y + size * .83f);
    }

    // 索引列与工具行的点击。查找框在工具行最右、范围按钮在左、分类在最左一列，按这个顺序找第一个命中的。
    private static JTraitIntent JTraitIndexHit(JTraitIndexLayout layout, Point pointer)
    {
        if (layout.Find.Contains(pointer)) return new(JTraitIntentKind.Search);
        if (layout.ScopeLive.Contains(pointer)) return new(JTraitIntentKind.Scope, 0);
        if (layout.ScopeAll.Contains(pointer)) return new(JTraitIntentKind.Scope, 1);
        for (int i = 0; i < layout.Categories.Length; i++)
            if (layout.Categories[i].Contains(pointer)) return new(JTraitIntentKind.Category, i);
        return default;
    }

    // 空结果的布局。说明文字在视口左上往里一点；此刻可点的动作排在它下面一行。
    private static JTraitEmptyLayout BuildJTraitEmpty(Rectangle viewport, JTraitFrame frame)
    {
        // 只有当前范围是「当前生效」、而全部范围里这一类有东西时，「查看全部特性」才有处可去。
        bool expandable = activeTraitsOnly && frame.Hits.Any(entry => catalogFilter == 0 || (int)entry.Category == catalogFilter - 1);
        float textX = viewport.X + Jpx(40), textY = viewport.Top + JHeight * .08f, size = Jpx(26);
        // JText 会把 x 取整，按钮左缘用同一种取整，才和说明文字左缘对齐。
        int left = (int)MathF.Round(textX), top = (int)MathF.Round(textY + Jpx(56)), height = (int)Jpx(44);
        Rectangle expand = default, clear = default;
        if (expandable)
        {
            expand = new Rectangle(left, top, (int)(JTMeasure(JTraitExpandText, size) + Jpx(32)), height);
            left = expand.Right + (int)Jpx(24);
        }
        if (frame.Query.Length > 0) clear = new Rectangle(left, top, (int)(JTMeasure(JTraitClearText, size) + Jpx(32)), height);
        return new(frame.Query.Length > 0 ? "没有匹配的特性" : "本类暂无生效项", expand, clear, textX, textY);
    }

    private static void DrawJTraitEmpty(JTraitEmptyLayout layout)
    {
        JText(jBody, layout.Text, layout.TextX, layout.TextY, Jpx(26), JPaper);
        DrawJTraitEmptyButton(layout.Expand, JTraitExpandText);
        DrawJTraitEmptyButton(layout.Clear, JTraitClearText);
    }

    // 空结果里的一个动作：文字与按钮左缘对齐，指针停上去变青玉。空矩形表示这一刻没有这个动作，不画。
    private static void DrawJTraitEmptyButton(Rectangle bounds, string label)
    {
        if (bounds.Width == 0) return;
        float size = Jpx(26);
        JText(jBody, label, bounds.X, JTraitIndexMiddleY(bounds), size, JHover(bounds) ? JJade : JGold);
    }

    // 空结果的点击：先看「查看全部特性」，再看「清空查找」。布局每帧现算，和画出来的一致。
    private static JTraitIntent JTraitEmptyHit(Rectangle viewport, JTraitFrame frame, Point pointer)
    {
        var layout = BuildJTraitEmpty(viewport, frame);
        if (layout.Expand.Contains(pointer)) return new(JTraitIntentKind.Scope, 1);
        if (layout.Clear.Contains(pointer)) return new(JTraitIntentKind.ClearSearch);
        return default;
    }
}
