using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace ZenithReborn;

// 剑阁的工具行、下拉、空结果、架体、物品图标、悬停与滚动条。
// 布局只输出可点矩形与每格圆心，不直接改页面状态；点击交回意图，由 Catalogue 统一应用。
public partial class SoulUI
{
    // ---------- 布局 ----------

    // 一次架体布局：内容区、工具行、陈列区、每行布局参数与每个 Number 的圆心（架体局部，不含滚动）。
    internal sealed class JCatLayout
    {
        public Rectangle Content, Shelf, Bar, Header, Search;
        public int Columns = 1, RowH, Rows;
        public readonly Dictionary<int, Vector2> Centers = new();
        public IReadOnlyList<WeaponCatalogueEntry> Entries = [];
    }

    // 按内容区与当前过滤行建布局。剑籍展开时左侧架宽减去剑籍宽与 56px 间隙后重算列数。
    internal static JCatLayout JCatBuildLayout(Rectangle content, JCatFrame frame, int scroll)
    {
        var layout = new JCatLayout { Content = content };
        var board = JCatBoard(content);
        int top = board.Y + (int)(content.Height * .225f);
        int band = Math.Max(1, (int)(content.Height * .075f));
        layout.Header = new(board.X, board.Y + (int)(content.Height * .015f), board.Width, band);
        int searchW = Math.Min(board.Width / 3, (int)Jpx(410));
        layout.Search = new(board.Right - searchW, layout.Header.Y, searchW, band);
        layout.Bar = new(board.X, layout.Header.Bottom + (int)(content.Height * .025f), board.Width, band);
        int shelfW = board.Width;
        if (jCatOpen)
            shelfW -= JCatReaderWidth(content) + (int)Jpx(48);
        int shelfH = Math.Max(1, content.Y + (int)(content.Height * .96f) - top);
        layout.Shelf = new(board.X, top, Math.Max(1, shelfW), shelfH);
        int capacity = jCatOpen ? 6 : 10;
        layout.Columns = Math.Clamp((int)MathF.Floor(layout.Shelf.Width / Math.Max(1f, Jpx(150))), 3, capacity);
        float viewportHeight = shelfH / .735f;
        layout.RowH = Math.Max(1, (int)Math.Clamp(viewportHeight * .133f, Jpx(103), Jpx(184)));
        layout.Rows = (frame.Rows.Length + layout.Columns - 1) / Math.Max(1, layout.Columns);
        layout.Entries = frame.Rows;
        for (int i = 0; i < frame.Rows.Length; i++)
        {
            int row = i / layout.Columns, col = i % layout.Columns;
            // 等分实际宽：每格圆心在各自等分槽的中心。
            float cell = layout.Shelf.Width / (float)layout.Columns;
            layout.Centers[frame.Rows[i].Number] = new(col * cell + cell * .5f, row * layout.RowH + layout.RowH * .5f);
        }
        return layout;
    }

    // 展开剑籍后锚定滚动：钳制、锚点与居中请求都在这里落地，供输入与绘制两侧共用同一滚动量。
    private static void JCatSettleScroll(JCatFrame frame, JCatLayout layout)
    {
        JCatApplyAnchor(frame, layout);
        jCatScroll = Math.Clamp(jCatScroll, 0, JCatScrollLimit(frame, layout));
    }

    private static Rectangle JCatBoard(Rectangle content)
    {
        int inset = (int)(content.Width * .05f);
        return new(content.X + inset, content.Y, content.Width - 2 * inset, content.Height);
    }

    private static int JCatFilterCount => catalogueRegion == SwordEnvironment.None ? 4 : 3;

    private static Rectangle JCatFilterBounds(JCatLayout layout, int i)
    {
        var bar = layout.Bar;
        int count = JCatFilterCount;
        int width = Math.Max(1, Math.Min(bar.Width / (count + 1), (int)Jpx(246)));
        int x = i == count ? bar.Right - width : bar.X + width * i;
        return new(x, bar.Y, width - Math.Min(width - 1, (int)Jpx(12)), bar.Height);
    }

    private static void JCatDrawHeader(JCatFrame frame, JCatLayout layout, Point pointer)
    {
        float alpha = JEnterAlpha();
        var title = layout.Header;
        var search = layout.Search;
        float x = title.X, y = title.Center.Y;
        float font = Jpx(30);
        string prefix = "当前持有";
        string amount = $"  {frame.PoolOwned} / {frame.Pool.Length} 项";
        JText(jKai, prefix, x, y, font, JPaper * alpha);
        x += JMeasure(jKai, prefix, font);
        JText(jKai, amount, x, y, font, JGold * alpha);
        x += JMeasure(jKai, amount, font) + Jpx(30);
        string count = $"显示 {frame.Rows.Length} 项";
        if (catalogueRegion != SwordEnvironment.None)
            count = EnvironmentAttributes.Get(catalogueRegion).Name + " · " + count;
        if (search.X - x > Jpx(85))
            JText(jBody, JFit(jBody, count, Jpx(22), (int)(search.X - x - Jpx(12))), x, y, Jpx(22), JMuted * alpha);
        string query = JQuery(SoulUIPages.Catalogue);
        string find = JTyping ? query + "│" : query.Length > 0 ? query : "查找武器 · Ctrl+F";
        Color accent = JTyping || query.Length > 0 || search.Contains(pointer) ? JJade : JMuted;
        JLine(search.Left, search.Bottom, search.Right, search.Bottom, accent * (.55f * alpha), 1f);
        JText(jBody, JFit(jBody, find, Jpx(23), Math.Max(1, search.Width - (int)Jpx(12))),
            search.X + Jpx(5), y, Jpx(23), accent * alpha);
    }

    // ---------- 工具行与下拉 ----------

    // 工具行的四个筛选按钮与重置。labelFunc 返回当前显示文本；返回被点按钮的序号，-1 无点击，-2 重置。
    // 左键开单选下拉，右键在按钮上做逆序切换。
    private static int JCatFilterHit(JCatLayout layout, Point pointer, bool pressed, bool inspect, out bool rightCycle)
    {
        rightCycle = false;
        int count = JCatFilterCount;
        for (int i = 0; i < count; i++)
        {
            var bounds = JCatFilterBounds(layout, i);
            if (!bounds.Contains(pointer)) continue;
            if (pressed) { rightCycle = false; return i; }
            if (inspect) { rightCycle = true; return i; }
            return -1;
        }
        var reset = JCatFilterBounds(layout, count);
        if (pressed && reset.Contains(pointer)) return -2;
        return -1;
    }

    // 下拉菜单当前应显示的选项与选中序号。菜单浮于陈列之前，超高可滚。
    private static (string[] Options, int Selected, Rectangle Bounds) JCatMenuData(JCatFrame frame, JCatLayout layout)
    {
        string[] options;
        int selected;
        switch (jCatMenu)
        {
            case 0:
                options = jCatScopes;
                selected = weaponScope;
                break;
            case 1:
                options = ["阶段：全部", .. Enum.GetValues<WeaponEra>().Select(e => WeaponCatalogue.EraName(e))];
                selected = weaponEra + 1;
                break;
            case 2:
                options = ["全部种族", .. jCatFamilies.Select(WeaponFamilyTags.Name)];
                selected = catalogueFamily == SwordFamily.None ? 0 : Array.IndexOf(jCatFamilies, catalogueFamily) + 1;
                break;
            default:
                options = ["全部环境", .. jCatRegions.Select(id => EnvironmentAttributes.Get(id).Name)];
                selected = catalogueRegion == SwordEnvironment.None ? 0 : Array.IndexOf(jCatRegions, catalogueRegion) + 1;
                break;
        }
        int width = Math.Min(layout.Bar.Width, (int)Jpx(320));
        int itemH = (int)Jpx(40);
        int height = Math.Min(options.Length * itemH + (int)Jpx(16), layout.Shelf.Height - (int)Jpx(12));
        var control = JCatFilterBounds(layout, jCatMenu);
        var bounds = new Rectangle(Math.Clamp(control.X, layout.Bar.X, layout.Bar.Right - width),
            layout.Bar.Bottom + (int)Jpx(4), width, Math.Max(1, height));
        return (options, selected, bounds);
    }

    // 下拉内的一次点击：返回命中的选项序号，-1 未命中菜单。点外部只关菜单（MenuClose）。
    private static int JCatMenuHit(JCatFrame frame, JCatLayout layout, Point pointer, bool pressed)
    {
        if (jCatMenu < 0 || !pressed) return -1;
        var (options, _, bounds) = JCatMenuData(frame, layout);
        if (!bounds.Contains(pointer)) return -1;
        int itemH = (int)Jpx(40);
        int at = pointer.Y - bounds.Y + jCatMenuScroll - (int)Jpx(8);
        int index = at < 0 ? -1 : at / itemH;
        return index >= 0 && index < options.Length ? index : -1;
    }

    // 绘制筛选工具行与打开的下拉。右键逆序切换交回序号；下拉展开 150ms。
    // 返回本帧由工具行产生的意图（None 表示没有）。
    private static void JCatDrawTools(JCatFrame frame, JCatLayout layout, JPageFrame f)
    {
        int count = JCatFilterCount;
        for (int i = 0; i < count; i++)
        {
            var bounds = JCatFilterBounds(layout, i);
            string label = i switch
            {
                0 => jCatScopes[weaponScope],
                1 => weaponEra < 0 ? "阶段：全部" : WeaponCatalogue.EraName((WeaponEra)weaponEra),
                2 => catalogueFamily == SwordFamily.None ? "全部种族" : WeaponFamilyTags.Name(catalogueFamily),
                _ => catalogueRegion == SwordEnvironment.None ? "全部环境" : EnvironmentAttributes.Get(catalogueRegion).Name,
            };
            // 非默认项加一条青玉短线。
            bool active = i switch
            {
                0 => weaponScope != 0,
                1 => weaponEra >= 0,
                2 => catalogueFamily != SwordFamily.None,
                _ => catalogueRegion != SwordEnvironment.None,
            };
            if (active) JLine(bounds.X + (int)Jpx(6), bounds.Bottom - 1, bounds.X + (int)Jpx(24), bounds.Bottom - 1, JJade, 2);
            JText(jBody, JFit(jBody, label, Jpx(25), Math.Max(1, bounds.Width - (int)Jpx(34))),
                bounds.X, bounds.Center.Y, Jpx(25), (JHover(bounds) || active || jCatMenu == i ? JJade : JPaper) * JEnterAlpha());
            // 下拉指示小箭头。
            var tip = new Vector2(bounds.Right - Jpx(12), bounds.Center.Y);
            JLine(tip.X - Jpx(4), tip.Y - Jpx(2), tip.X, tip.Y + Jpx(3), JPale * .8f, 1.4f);
            JLine(tip.X, tip.Y + Jpx(3), tip.X + Jpx(4), tip.Y - Jpx(2), JPale * .8f, 1.4f);
        }
        var reset = JCatFilterBounds(layout, count);
        string resetLabel = catalogueRegion == SwordEnvironment.None ? "重置筛选" : "清除筛选";
        JText(jBody, resetLabel, reset.Right, reset.Center.Y, Jpx(25),
            (JHover(reset) ? JCinnabar : JGold) * JEnterAlpha(), 1f);
    }

    // 下拉在整个页面最上层绘制，滚动与点击使用同一裁剪矩形。
    private static void JCatDrawMenu(JCatFrame frame, JCatLayout layout, JPageFrame f)
    {
        if (jCatMenu < 0) return;
        float open = JOut(JUiElapsed(jCatMenuAt, .15f));
        var (options, selected, bounds) = JCatMenuData(frame, layout);
        int itemH = (int)Jpx(40);
        int fullH = options.Length * itemH + (int)Jpx(16);
        JBox(bounds.X, bounds.Y, bounds.Width, bounds.Height, new Color(11, 27, 44) * (.98f * open));
        JLine(bounds.X, bounds.Y, bounds.Right, bounds.Y, JGold * (.58f * open), 1.2f);
        JTraitClip(bounds, f.Fit, () =>
        {
            int first = Math.Max(0, jCatMenuScroll / itemH - 1);
            for (int i = first; i < options.Length; i++)
            {
                float y = bounds.Y + (int)Jpx(8) + i * itemH - jCatMenuScroll;
                if (y >= bounds.Bottom) break;
                var row = new Rectangle(bounds.X, (int)y, bounds.Width, itemH);
                bool here = row.Contains(f.Pointer);
                if (i == selected || here)
                {
                    JBox(row.Left, row.Top, row.Width, row.Height, JJade * (.085f * open));
                    if (i == selected) JDiamond(new(row.Left + Jpx(12), row.Center.Y), Jpx(3), JJade * open);
                }
                JText(jBody, JFit(jBody, options[i], Jpx(24), Math.Max(1, row.Width - (int)Jpx(44))),
                    row.Left + Jpx(28), row.Center.Y, Jpx(24), (here || i == selected ? JJade : JPaper) * open);
            }
            JCatScrollMark(bounds, jCatMenuScroll, fullH, JGold * .6f);
        });
    }

    // ---------- 滚动条 ----------

    // 细滚动标记：右侧一条短划，随比例移动。纯绘制，不参与命中。
    private static void JCatScrollMark(Rectangle area, int scroll, int total, Color color)
    {
        if (total <= area.Height) return;
        float track = area.Height - Jpx(40);
        float bar = Math.Max(Jpx(24), track * area.Height / (float)total);
        float at = track <= 0 ? 0 : (track - bar) * scroll / (total - area.Height);
        float x = area.Right - Jpx(4);
        JLine(x, area.Y + Jpx(20) + at, x, area.Y + Jpx(20) + at + bar, color * .5f, 2);
    }

    // ---------- 物品图标 ----------

    // 按 type 取现成 Item 实例，不每帧 new。ContentSamples 没有的类型给空。
    private static Item JCatItem(int type) =>
        type > 0 && Terraria.ID.ContentSamples.ItemsByType.TryGetValue(type, out var item) ? item : null;

    // 图标本体：真实贴图与动画帧，最长边缩到目标尺寸，中心对齐。未持有降饱和降亮度。
    private static void JCatIcon(int type, Vector2 center, float size, bool owned, float alpha)
    {
        var item = JCatItem(type);
        if (item == null || item.IsAir) return;
        Main.instance.LoadItem(type);
        var texture = TextureAssets.Item[type].Value;
        var frameData = Main.itemAnimations[type]?.GetFrame(texture) ?? texture.Frame();
        float scale = size / Math.Max(frameData.Width, frameData.Height);
        Color tint;
        if (owned) tint = Color.White * alpha;
        else
        {
            // 降饱和降亮度：向灰墨靠拢并压暗，轮廓仍可辨认。
            tint = new Color(150, 169, 191) * (alpha * .69f);
        }
        Main.spriteBatch.Draw(texture, center, frameData, tint, 0f, frameData.Size() * .5f, scale, SpriteEffects.None, 0);
    }

    // ---------- 状态点 ----------

    // 状态点：有效寄宿青玉实菱加短横、持有旧金圆点、尚未持有空心圆、暂停两竖。合组的 ×7 由格子层画。
    private static void JCatStatusMark(Vector2 center, bool effective, bool owned, bool paused, float alpha)
    {
        if (effective)
        {
            JDiamond(center, Jpx(5), JJade * alpha);
            JLine(center.X + Jpx(9), center.Y, center.X + Jpx(16), center.Y, JJade * alpha, 1.6f);
        }
        else if (paused)
        {
            JLine(center.X - Jpx(3), center.Y - Jpx(5), center.X - Jpx(3), center.Y + Jpx(5), JGold * alpha, 2);
            JLine(center.X + Jpx(3), center.Y - Jpx(5), center.X + Jpx(3), center.Y + Jpx(5), JGold * alpha, 2);
        }
        else if (owned) JSolid(center, Jpx(4), JGold * alpha);
        else JRing(center, Jpx(4), JMuted * alpha, 12);
    }

    // ---------- 空结果 ----------

    // 无结果时的提示与两个动作。返回被点的动作：0 无、1 清空查找、2 重置筛选。
    // 与 JCatDrawEmpty 的可见性保持一致：只显示有效的动作。
    private static int JCatEmptyHit(Rectangle shelf, JCatFrame frame, Point pointer)
    {
        int width = Math.Min((int)Jpx(220), shelf.Width / 2 - (int)Jpx(12));
        int height = (int)Jpx(44);
        int x = shelf.X + (shelf.Width - (width * 2 + (int)Jpx(16))) / 2;
        int y = shelf.Y + shelf.Height / 2 + (int)Jpx(28);
        bool showClear = frame.Query.Length > 0;
        bool showReset = weaponScope != 0 || weaponEra >= 0 ||
            catalogueFamily != SwordFamily.None || catalogueRegion != SwordEnvironment.None || showClear;
        if (showClear)
        {
            var clear = new Rectangle(x, y, width, height);
            if (clear.Contains(pointer)) return 1;
        }
        if (showReset)
        {
            int rx = showClear ? x + width + (int)Jpx(16) : x;
            var reset = new Rectangle(rx, y, width, height);
            if (reset.Contains(pointer)) return 2;
        }
        return 0;
    }

    private static void JCatDrawEmpty(Rectangle shelf, JCatFrame frame)
    {
        JText(jKai, "这面剑架暂时是空的", shelf.X + shelf.Width * .5f, shelf.Y + shelf.Height * .4f, Jpx(32),
            JMuted * JEnterAlpha(), .5f);
        if (frame.Query.Length == 0 && weaponScope == 0 && weaponEra < 0 &&
            catalogueFamily == SwordFamily.None && catalogueRegion == SwordEnvironment.None) return;
        int width = Math.Min((int)Jpx(220), shelf.Width / 2 - (int)Jpx(12));
        int height = (int)Jpx(44);
        int x = (int)(shelf.X + (shelf.Width - (width * 2 + (int)Jpx(16))) * .5f);
        int y = shelf.Y + shelf.Height / 2 + (int)Jpx(28);
        // 只显示当前有效的动作：有查找词给「清空查找」，任何筛选生效给「重置筛选」，并列时各占一半。
        bool showClear = frame.Query.Length > 0;
        bool showReset = weaponScope != 0 || weaponEra >= 0 ||
            catalogueFamily != SwordFamily.None || catalogueRegion != SwordEnvironment.None || showClear;
        if (showClear)
            JText(jBody, "清空查找", x + width * .5f, y + height * .5f, Jpx(26),
                JHover(new(x, y, width, height)) ? JJade : JPaper * JEnterAlpha(), .5f);
        if (showReset)
        {
            int rx = showClear ? x + width + (int)Jpx(16) : x;
            JText(jBody, "重置筛选", rx + width * .5f, y + height * .5f, Jpx(26),
                JHover(new(rx, y, width, height)) ? JCinnabar : JPaper * JEnterAlpha(), .5f);
        }
    }

    // ---------- 架体绘制 ----------

    // 架体：架线与持有数字先现，武器逐行落架；悬停升起 6px；按压回弹；合组右上 ×7。
    private static void JCatDrawShelf(JCatFrame frame, JCatLayout layout, JPageFrame f, Matrix fit)
    {
        var shelf = layout.Shelf;
        float chrome = JOut(JEnterPhase(.22f));
        JLine(shelf.X, shelf.Y, shelf.Right, shelf.Y, JGold * (.24f * chrome), 1f);

        // 裁剪到架体后画格子。
        JTraitClip(shelf, fit, () =>
        {
            // 悬停判定：指针必须落在架内。
            int hoverIndex = -1;
            if (shelf.Contains(f.Pointer))
                for (int i = 0; i < frame.Rows.Length; i++)
                {
                    var cell = JCatCellRect(layout, i, jCatScroll);
                    if (cell.Contains(f.Pointer)) { hoverIndex = i; break; }
                }
            int hoverNumber = hoverIndex >= 0 ? frame.Rows[hoverIndex].Number : -1;
            if (hoverNumber != jCatHoverNumber)
            {
                jCatPrevHover = jCatHoverNumber;
                jCatPrevHoverAt = jCatHoverAt;
                jCatHoverNumber = hoverNumber;
                jCatHoverAt = JUiNow;
            }
            jCatHint = "";
            float cellW = shelf.Width / (float)layout.Columns;
            float iconSize = Math.Min(cellW * .63f, layout.RowH * .60f);
            for (int row = 0; row < layout.Rows; row++)
            {
                float y = shelf.Y + (row + 1) * layout.RowH - jCatScroll - 1;
                if (y < shelf.Top || y > shelf.Bottom) continue;
                JLine(shelf.Left, y, shelf.Right, y, JGold * (.23f * chrome), 1f);
                for (int col = 0; col < layout.Columns && row * layout.Columns + col < frame.Rows.Length; col++)
                {
                    float x = shelf.X + (col + .5f) * cellW;
                    JLine(x - cellW * .075f, y, x + cellW * .075f, y, JGold * (.38f * chrome), 2f);
                }
            }
            for (int i = 0; i < frame.Rows.Length; i++)
            {
                var entry = frame.Rows[i];
                int row = i / layout.Columns;
                float rowTop = row * layout.RowH - jCatScroll;
                if (rowTop + layout.RowH < 0 || rowTop > shelf.Height) continue;
                var center = JCatSample(entry.Number, layout.Centers[entry.Number]);
                var at = new Vector2(shelf.X + center.X, shelf.Y + center.Y - jCatScroll);

                // 入页逐行落架：第一可见行延迟 30ms、每行 +31ms、上限 154ms；下方 25px 上移 310ms。
                float delay = Math.Min(.03f + .031f * row, .154f);
                float land = JLandY(JEnterPhase(.31f, delay), 25f);
                float alpha = JEnterAlpha() * JCatBornAlpha(entry.Number);
                if (alpha <= .01f) continue;
                // 落架位移叠加到绘制圆心（命中仍留在最终格子，见 JCatCellRect）。
                at.Y += land;

                bool owned = entry.Types.Any(frame.Possessed.Contains);
                bool effective = entry.Types.Any(frame.Effective.Contains);
                bool paused = !effective && entry.Types.Any(frame.Paused.Contains);
                int displayed = JCatDisplayed(frame, entry);
                bool selected = jCatOpen && weaponFocus == entry.Number;
                bool hover = entry.Number == hoverNumber;

                // 悬停 6px 升起；按压压至 92% 回弹；选中标记 140ms 画出。
                float lift = hover ? Jpx(6) * JOut(JUiElapsed(jCatHoverAt, .09f)) : 0;
                if (entry.Number == jCatPrevHover)
                    lift = Math.Max(lift, Jpx(6) * (1f - JOut(JUiElapsed(jCatPrevHoverAt, .11f))));
                float scale = entry.Number == jCatPressedNumber ? JPressScale(jCatPressedAt) : 1f;
                at.Y -= lift;

                float lineY = shelf.Y + (row + 1) * layout.RowH - jCatScroll - 1;
                var glow = selected || hover ? JJade : new Color(101, 164, 201);
                if (owned || selected || hover)
                    JHalo(at, (int)(iconSize * .82f), glow * ((selected || hover ? .17f : .075f) * alpha));
                if (selected)
                    JLine(at.X - cellW * .17f, lineY, at.X + cellW * .17f, lineY, JJade * alpha, 2f);
                JCatIcon(displayed, at, iconSize * scale, owned || hover || selected, alpha);

                var mark = new Vector2(at.X, at.Y + Math.Min(Jpx(58), layout.RowH * .34f));
                JCatStatusMark(mark, effective, owned && !effective, paused, alpha);

                // 合组右上 ×7。
                if (entry.Types.Count > 1)
                {
                    string tag = "×" + entry.Types.Count;
                    var tagPos = at + new Vector2(iconSize * .40f, -iconSize * .40f);
                    JText(jBody, tag, tagPos.X, tagPos.Y, Jpx(22), JPale * (.85f * alpha), .5f);
                }

                if (hover)
                {
                    // 悬停脚注：全名与阶段、准确持有状态。
                    string state = effective ? "有效寄宿" : paused ? "暂停" :
                        owned ? "已持有" : "尚未持有";
                    jCatHint = $"{CatalogueName(displayed)} · {state} · {WeaponCatalogue.EraName(entry.Era)} · 编号 {entry.Number}";
                }
            }

            // 离场项：短淡出，不可点。
            foreach (var (number, gone) in jCatGone)
            {
                float fade = 1f - JOut(JUiElapsed(gone.Time, .095f));
                if (fade <= .01f) continue;
                bool wasOwned = frame.Possessed.Contains(WeaponCatalogue.All.FirstOrDefault(e => e.Number == number)?.Type ?? 0);
                JCatIcon(WeaponCatalogue.All.FirstOrDefault(e => e.Number == number)?.Type ?? 0,
                    gone.At, Jpx(88), wasOwned, JEnterAlpha() * fade);
            }
        });
        if (layout.Rows * layout.RowH > shelf.Height) JCatScrollMark(shelf, jCatScroll, layout.Rows * layout.RowH, JGold * .6f);
    }

    // 第 i 行的命中矩形（屏幕画布坐标，含滚动）。命中使用本帧真正可见的矩形。
    private static Rectangle JCatCellRect(JCatLayout layout, int index, int scroll)
    {
        int row = index / layout.Columns, col = index % layout.Columns;
        float cell = layout.Shelf.Width / (float)layout.Columns;
        int x = (int)(layout.Shelf.X + col * cell);
        int y = (int)(layout.Shelf.Y + row * layout.RowH - scroll);
        return new(x, y, Math.Max(1, (int)(layout.Shelf.X + (col + 1) * cell) - x), layout.RowH);
    }

    // 架体一次点击的意图：点在格上给 Open（带行顶相对距离供锚点），否则 None。
    private static JCatIntent JCatShelfHit(JCatFrame frame, JCatLayout layout, Point pointer)
    {
        if (!layout.Shelf.Contains(pointer)) return default;
        for (int i = 0; i < frame.Rows.Length; i++)
        {
            var cell = JCatCellRect(layout, i, jCatScroll);
            if (!cell.Contains(pointer)) continue;
            int row = i / layout.Columns;
            float held = layout.Shelf.Y + row * layout.RowH - jCatScroll - layout.Shelf.Y;
            return new(JCatIntentKind.Open, Number: frame.Rows[i].Number, Held: Math.Max(0, held));
        }
        return default;
    }
}
