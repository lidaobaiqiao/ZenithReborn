using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace ZenithReborn;

// 特性名录的阅读区域：一列可展开的行。行测量、展开正文、滚动锚点都从这里出，绘制和命中共用同一份布局。
public partial class SoulUI
{
    // 展开正文的淡入。再次展开时从当前值续播到 1，约 140 毫秒；关掉动效直接到终态。
    private static float jTraitBodyAlpha, jTraitBodyFrom, jTraitBodyAt;

    // 名录里的一行。Top、HeaderHeight、Height 都是内容坐标（没有减滚动量）：
    // HeaderHeight 是折叠时的标题高，Height 是整行高（展开后含正文、按钮和留白，折叠时与 HeaderHeight 相同）。
    // Actions 是展开正文后面的来源动作及其命中框。
    private sealed class JTraitRow
    {
        public JTraitEntry Entry;
        public float Top, HeaderHeight, Height;
        public List<string> Title = new();
        public bool Open;
        public float BodyTop;
        public Rectangle FullButton;
        public JTraitFullParagraph[] Paragraphs = [];
        public int ExtraHeight;
        public (Rectangle Bounds, JTraitIntentKind Kind, string Label)[] Actions = [];
    }

    // 整列的布局。Height 是内容总高度。
    private sealed class JTraitLayout
    {
        public List<JTraitRow> Rows = new();
        public float Height;
    }

    // 上一份排版的来源：同一帧的输入和绘制各要一次布局，行、宽度、展开条目和完整规则都没变时直接复用，不重排。
    private static JTraitEntry[] jTraitLayoutRows;
    private static int jTraitLayoutWidth;
    private static string jTraitLayoutKey = "";
    private static bool jTraitLayoutFull;
    private static JTraitLayout jTraitLayoutCache;

    // 排出整列。width 是名录视口的宽度，openKey 是展开条目的 Key，full 是它的完整规则有没有打开。
    // 内容坐标：横向以名录列左缘为 0，纵向从 0 往下、不减滚动量。绘制和命中共用这一份。
    private static JTraitLayout BuildJTraitLayout(JTraitEntry[] rows, int width, string openKey, bool full)
    {
        if (jTraitLayoutCache != null && ReferenceEquals(jTraitLayoutRows, rows) && jTraitLayoutWidth == width &&
            jTraitLayoutKey == openKey && jTraitLayoutFull == full)
            return jTraitLayoutCache;
        jTraitLayoutRows = rows;
        jTraitLayoutWidth = width;
        jTraitLayoutKey = openKey;
        jTraitLayoutFull = full;
        var layout = jTraitLayoutCache = new JTraitLayout();
        float titleStep = Jpx(42), bodyLeft = Jpx(77), bodyWidth = width - Jpx(154);
        float y = 0;
        foreach (var entry in rows)
        {
            var row = new JTraitRow { Entry = entry, Top = y };
            // 长标题折行计入标题高，标题块上下至少各留 24 显示像素。
            float titleWidth = Math.Max(Jpx(62), width - Jpx(catalogFilter == 0 ? 262 : 120));
            row.Title = JTWrap(entry.Title, Jpx(32), titleWidth);
            row.HeaderHeight = Math.Max(Jpx(88), Jpx(24) * 2 + row.Title.Count * titleStep);
            row.Height = row.HeaderHeight;
            if (entry.Key == openKey)
            {
                row.Open = true;
                row.BodyTop = y + row.HeaderHeight;
                float body = row.BodyTop;
                int extraWidth = (int)(width - Jpx(48));
                row.ExtraHeight = JTraitExtraHeight(entry, extraWidth);
                row.Paragraphs = JTraitFullParagraphs(entry, row.ExtraHeight).ToArray();
                var paragraphs = row.Paragraphs;
                foreach (var paragraph in paragraphs)
                {
                    if (paragraph.Rule || paragraph.Extra) continue;
                    body += JTraitTextHeight(paragraph.Text, bodyWidth);
                }
                // 完整规则只在有额外内容时出现：段落列表里有与首句不同的规则原文、与条件不同的原条件，或附加面板。
                bool extra = paragraphs.Any(p => p.Rule || p.Extra);
                if (extra)
                {
                    row.FullButton = new Rectangle((int)bodyLeft, (int)body, (int)Jpx(200), (int)Jpx(52));
                    body += Jpx(52);
                }
                if (full)
                {
                    foreach (var paragraph in paragraphs)
                    {
                        if (paragraph.Rule) body += JTraitTextHeight(paragraph.Text, bodyWidth);
                        if (paragraph.Extra) body += Jpx(12) + row.ExtraHeight;
                    }
                }
                row.Actions = JTraitActionBounds(JTraitActions(entry), bodyWidth, body);
                // 动作区上下各留 12 显示像素，正文底部再留 34。
                body += JTraitActionHeight(row.Actions) + Jpx(34);
                row.Height = body - row.Top;
            }
            layout.Rows.Add(row);
            y += row.Height;
        }
        layout.Height = y + Jpx(40);
        return layout;
    }

    // 一段展开正文占的高度：折成几行，每行 46 显示像素。排布局和绘制都调它，两边算出的高度一致。
    private static float JTraitTextHeight(string text, float width) => JTWrap(text, Jpx(27), width).Count * Jpx(46);

    // 完整规则里的一段。Kind：正文里的常驻段落（首句、当前值、条件）或完整规则新加的段落（规则原文、原条件）；
    // Extra 表示后面挂的是附加面板（封印铭刻、剑灵名册），面板只在存在时预留空间，不重印相同文字。
    private readonly record struct JTraitFullParagraph(string Text, bool Rule, bool Extra);

    // 展开条目的段落列表，测量和绘制都遍历这一份，两边看到的段落数和顺序一致：
    // 首句 → 当前值 → 条件 →（与首句不同才有的）规则原文 →（与条件不同才有的）原条件 →（存在才有的）附加面板。
    private static List<JTraitFullParagraph> JTraitFullParagraphs(JTraitEntry entry, int extraHeight)
    {
        var paragraphs = new List<JTraitFullParagraph>
        {
            new(entry.Brief, false, false),
        };
        if (!string.IsNullOrEmpty(entry.State)) paragraphs.Add(new(entry.State, false, false));
        paragraphs.Add(new("条件　" + entry.Condition, false, false));
        if (entry.Rule != entry.Brief) paragraphs.Add(new(entry.Rule, true, false));
        if (entry.Requirement != entry.Condition && entry.Requirement.Length > 0)
            paragraphs.Add(new("条件　" + entry.Requirement, true, false));
        if (extraHeight > 0) paragraphs.Add(new("", false, true));
        return paragraphs;
    }

    // 来源动作按钮的内容坐标矩形：从正文左缘往右排，排不下就换到下一行。top 是动作区的顶。
    private static (Rectangle Bounds, JTraitIntentKind Kind, string Label)[] JTraitActionBounds((JTraitIntentKind Kind, string Label)[] actions,
        float width, float top)
    {
        float left = Jpx(77), height = Jpx(44), x = left, y = top + Jpx(12), limit = left + width;
        var bounds = new List<(Rectangle Bounds, JTraitIntentKind Kind, string Label)>();
        foreach (var action in actions)
        {
            float w = Math.Min(width, JTMeasure(action.Label, Jpx(26)) + Jpx(28));
            // 这一颗放不下就换行；第一颗再宽也留在本行。
            if (bounds.Count > 0 && x + w > limit) { x = left; y += height; }
            bounds.Add((new Rectangle((int)x, (int)y, (int)w, (int)height), action.Kind, action.Label));
            x += w + Jpx(12);
        }
        return bounds.ToArray();
    }

    // 动作区的高度：按钮行加上下各 12 显示像素的留白。没有动作就是 0。
    private static float JTraitActionHeight((Rectangle Bounds, JTraitIntentKind Kind, string Label)[] actions) =>
        actions.Length == 0 ? 0 : actions[^1].Bounds.Bottom - actions[0].Bounds.Top + Jpx(24);

    // 画整列。调用方已经开好裁剪批次；内容纵坐标减去滚动量、落到视口顶，就是画布纵坐标。
    private static void DrawJTraitReader(JTraitLayout layout, JTraitAreas areas)
    {
        // 正文淡入：没有展开的条目就归零，下次从头淡入；展开着的从记下的透明度续播到 1。
        // 计时用翻阅时钟（现实时间）。游戏时钟在单人自动暂停时不走，按它计时正文会一直停在起始透明度，展开后整片空白。
        if (traitSelection.Length == 0) jTraitBodyAlpha = jTraitBodyFrom = 0;
        else jTraitBodyAlpha = !jAnimate ? 1 : jTraitBodyFrom + (1 - jTraitBodyFrom) * JOut(JUiElapsed(jTraitBodyAt, .14f));
        float alpha = jTraitBodyAlpha;
        int left = areas.Viewport.Left, right = areas.Viewport.Right, width = areas.Viewport.Width;
        float titleStep = Jpx(42), bodyWidth = width - Jpx(154);
        int visibleOrder = 0; // 入页错峰只给此刻可见的行，按可见顺序计
        foreach (var row in layout.Rows)
        {
            var entry = row.Entry;
            float top = row.Top - traitListScroll + areas.Viewport.Top, bottom = top + row.Height;
            // 整行滚出视口就不画，省掉这一行的折行和测量。
            if (bottom <= areas.Viewport.Top || top >= areas.Viewport.Bottom) continue;
            int y0 = (int)MathF.Floor(top), y1 = (int)MathF.Ceiling(bottom);
            // 标题区：折叠时是整行，展开时只到正文顶。玉点、标题、行尾、悬停和点击共用它。
            int headerBottom = (int)MathF.Ceiling(top + row.HeaderHeight);
            if (row.Open)
            {
                // 原稿是贴着文字从左到右淡去的一层青墨，不是矩形卡片。
                var wash = JTraitArtTexture("OpenWash", ref jTraitOpenWash);
                if (wash != null) Main.spriteBatch.Draw(wash, new Rectangle(left, y0, width, y1 - y0), Color.White * alpha);
            }
            JLine(left, bottom, right, bottom, JPaper * .08f, Math.Max(1f, .96f / JPixelScale));
            // JText 的 y 是文字的竖直中心：标题块在标题区里居中后取首行中心，再上移 2 显示像素做视觉校正。
            // 玉点和行尾文字都与首行标题同高。
            float line = top + (row.HeaderHeight - row.Title.Count * titleStep) / 2 + titleStep / 2 - Jpx(2);
            // 入页错峰：索引标记与前六行玉点按可见顺序每行错开 14ms，正文随公共入页透明度。
            float enter = JEnterAlpha() * JOut(JEnterPhase(.18f, .014f * Math.Min(5, visibleOrder)));
            visibleOrder++;
            var dot = new Vector2(left + Jpx(32) + Jpx(6), line);
            // 实心玉点是生效，空心环是未生效。
            if (entry.Active) { JHalo(dot, (int)Jpx(15), JJade * (.28f * enter)); JSolid(dot, Jpx(5), JJade * enter); }
            else JRing(dot, Jpx(5), JMuted * enter, 24);
            // 悬停只提亮，展开着的标题常亮；悬停只算标题区，不算正文。
            Color titleColor = (row.Open || JHover(new Rectangle(left, y0, width, headerBottom - y0)) ? JJade : JInk) * enter;
            for (int i = 0; i < row.Title.Count; i++)
                JText(jBody, row.Title[i], left + Jpx(64), line + i * titleStep, Jpx(32), titleColor);
            // 行尾：全目里写所属类别，进入分类后省去重复信息。封印条目的实际阶段在标题里（规则源的标题带「名 · 阶段」），
            // 行尾和别的条目一样写类别，不再把阶段写第二遍。最右是加减号。
            if (catalogFilter == 0)
                JText(jBody, SoulTraits.CategoryName(entry.Category), right - Jpx(64), line, Jpx(23), JMuted, 1);
            JText(jBody, row.Open ? "-" : "+", right - Jpx(24), line, Jpx(32), JMuted, 1);
            if (!row.Open) continue;
            // 展开正文全部乘淡入透明度；段落列表和排布局用的是同一份，两边段落数一致。
            float x = left + Jpx(77);
            float y = row.BodyTop - traitListScroll + areas.Viewport.Top;
            var paragraphs = row.Paragraphs;
            foreach (var paragraph in paragraphs)
            {
                if (paragraph.Rule || paragraph.Extra) continue;
                // 首行中心在正文起点加半个行距；段落占高仍是行数乘步距，按钮位置不额外累加半行。
                y += JTraitParagraph(paragraph.Text, x, y, bodyWidth, ParagraphColor(paragraph, entry, alpha));
            }
            if (row.FullButton.Height > 0)
            {
                var button = JTraitScreen(row.FullButton, areas);
                JText(jBody, jTraitFull ? "收起规则 -" : "完整规则 +", button.X, button.Center.Y, Jpx(26),
                    (JHover(button) ? JJade : JGold) * alpha);
                y += Jpx(52);
            }
            if (jTraitFull)
            {
                // 完整规则新加的段落和附加面板按排布局时的顺序接着画。
                foreach (var paragraph in paragraphs)
                {
                    if (paragraph.Rule) y += JTraitParagraph(paragraph.Text, x, y, bodyWidth, JPaper * (.85f * alpha));
                    if (paragraph.Extra)
                    {
                        // 附加面板左右只留 24 显示像素，前面留 12。
                        DrawJTraitExtra(entry, left + (int)Jpx(24), (int)(y + Jpx(12)), (int)(width - Jpx(48)));
                        y += Jpx(12) + row.ExtraHeight;
                    }
                }
            }
            foreach (var action in row.Actions)
            {
                var button = JTraitScreen(action.Bounds, areas);
                string label = JFit(jBody, action.Label, Jpx(26), Math.Max(1, button.Width - (int)Jpx(28)));
                JText(jBody, label, button.X + Jpx(14), button.Center.Y, Jpx(26),
                    (JHover(button) ? JJade : JGold) * alpha);
            }
        }
    }

    // 段落的固定配色：首句墨灰，当前值青玉，条件淡金灰。完整规则段落单独给色。
    private static Color ParagraphColor(JTraitFullParagraph paragraph, JTraitEntry entry, float alpha) =>
        paragraph.Text == entry.State && !string.IsNullOrEmpty(entry.State) ? JJade * alpha
            : paragraph.Text.StartsWith("条件　", StringComparison.Ordinal) ? JMuted * alpha
            : JPale * alpha;

    // 画一段展开正文并返回它占的高度。首行基线按「正文起点加半个行距」的中心坐标画；
    // 占高是行数乘步距，与排布局时的 JTraitTextHeight 一致。
    private static float JTraitParagraph(string text, float x, float y, float width, Color color)
    {
        var lines = JTWrap(text, Jpx(27), width);
        float step = Jpx(46);
        for (int i = 0; i < lines.Count; i++)
            JText(jBody, lines[i], x, y + step * .5f + i * step, Jpx(27), color);
        return lines.Count * step;
    }

    // 内容坐标的矩形换算到画布：横向贴名录列的左缘，纵向减去滚动量、落到视口顶。
    private static Rectangle JTraitScreen(Rectangle bounds, JTraitAreas areas) =>
        new(bounds.X + areas.Viewport.Left, bounds.Y - traitListScroll + areas.Viewport.Top, bounds.Width, bounds.Height);

    // 名录的命中：展开正文里先找完整规则和来源动作，其余位置都算点了这一行的标题；什么都不命中返回 default。
    private static JTraitHit JTraitReaderHit(JTraitLayout layout, JTraitAreas areas, Point pointer)
    {
        if (!areas.Viewport.Contains(pointer)) return default;
        float cy = pointer.Y - areas.Viewport.Top + traitListScroll;
        var row = layout.Rows.FirstOrDefault(item => item.Top <= cy && cy < item.Top + item.Height);
        if (row == null) return default;
        if (row.Open && cy >= row.BodyTop)
        {
            if (row.FullButton.Height > 0 && JTraitScreen(row.FullButton, areas).Contains(pointer))
                return new JTraitHit(new JTraitIntent(JTraitIntentKind.Full), 0);
            foreach (var action in row.Actions)
                if (JTraitScreen(action.Bounds, areas).Contains(pointer))
                    return new JTraitHit(new JTraitIntent(action.Kind), 0);
            return default;
        }
        // HeldTop 是这一行标题顶边相对视口顶的距离，换行后用它把标题留在原处。
        return new JTraitHit(new JTraitIntent(JTraitIntentKind.Toggle, 0, row.Entry.Key), row.Top - traitListScroll);
    }
    // 换行后的滚动量：先让被点那一行的标题留在屏幕原处；展开的正文超出视口底部时再往下让，最多让到行顶贴住视口顶。
    // 最后夹进有效范围。key 为空表示这一下是收起。
    private static int JTraitAnchoredScroll(JTraitLayout layout, JTraitAreas areas, float heldTop, string key)
    {
        int scroll = traitListScroll;
        var row = layout.Rows.FirstOrDefault(item => item.Entry.Key == key);
        if (row != null) scroll = (int)(row.Top - heldTop);
        if (row != null && row.Open)
        {
            int over = (int)(row.Top + row.Height - scroll - areas.Viewport.Height);   // 超出视口底的部分
            int room = (int)(row.Top - scroll);                                          // 行顶到视口顶的距离
            if (over > 0) scroll += Math.Min(over, Math.Max(0, room));
        }
        int limit = Math.Max(0, (int)MathF.Ceiling(layout.Height) - areas.Viewport.Height);
        return Math.Clamp(scroll, 0, limit);
    }

    // 开启完整规则后让新增段首进入视口，同时保留同一行的规则开关。
    private static int JTraitRevealRule(JTraitLayout layout, JTraitAreas areas)
    {
        var row = layout.Rows.FirstOrDefault(candidate => candidate.Open);
        if (row == null || row.FullButton.IsEmpty) return traitListScroll;
        int firstLine = row.FullButton.Bottom + (int)Jpx(56);
        int desired = Math.Max(traitListScroll, firstLine - areas.Viewport.Height);
        desired = Math.Min(desired, Math.Max(traitListScroll, row.FullButton.Top));
        return Math.Clamp(desired, 0, Math.Max(0, (int)MathF.Ceiling(layout.Height) - areas.Viewport.Height));
    }

    // 刚展开了一条：从当前透明度接着淡入。上一条已经完全显示时（直接从 A 切到 B）从 25% 起步，
    // 否则 1 到 1 看不出换过内容。判定按 Key，不由同一次绘制里的透明度推断。起点记在翻阅时钟上。
    private static void NotifyJTraitOpened() { jTraitBodyFrom = Math.Min(jTraitBodyAlpha, .25f); jTraitBodyAt = JUiNow; }

    // 离开页面时把淡入直接置为终态，回来时不重播。
    private static void ResetJTraitReader() { jTraitBodyAlpha = jTraitBodyFrom = 1; }
}
