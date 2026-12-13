using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;

namespace ZenithReborn;

// 每页保留自己的查询。只有正在输入的页面占用键盘，切页后仍可返回筛选结果。
public partial class SoulUI
{
    private static readonly Dictionary<int, string> jQueries = [];
    private static int jSearchPage = -1;
    private static string jSearchBefore = "";
    private static bool JTyping => jSearchPage >= 0;
    private static bool JCanSearch => JNavigation && page is SoulUIPages.Weapons or SoulUIPages.Catalogue
        or SoulUIPages.Traits or SoulUIPages.Environments;
    // 宽屏放大镜和剑珠同一条中心轴（珠心在距左 64 显示像素处）。
    private static Rectangle JLibraryFind => JCompact ? new(128, 69, 161, 56) : SoulJiansuPlacement.WideSky ? new((int)Jpx(64) - (int)Jpx(20), JTop + 8, (int)Jpx(40), (int)Jpx(40)) : new(128, 76, 161, 28);
    private static string JQuery(int id) => JNavigation ? jQueries.GetValueOrDefault(id, "") : "";
    private static bool HasText(string text, string needle) => text.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private static void StartJSearch()
    {
        if (!JCanSearch || JTyping || !JIdle || Main.blockInput || Main.drawingPlayerChat ||
            Main.editSign || Main.editChest || !Main.mouseItem.IsAir) return;
        jDifficultyUntil = 0;
        jSearchPage = page;
        jSearchBefore = JQuery(page);
        Main.clrInput();
        Main.blockInput = true;
        PlayerInput.WritingText = true;
    }

    private static void ChangeJQuery(int id, string value)
    {
        if (value.Length > 32) value = value[..32];
        if (value.Length > 0 && char.IsHighSurrogate(value[^1])) value = value[..^1];
        if (value == jQueries.GetValueOrDefault(id, "")) return;
        if (value.Length == 0) jQueries.Remove(id);
        else jQueries[id] = value;
        switch (id)
        {
            case SoulUIPages.Weapons: jiansuLibraryScroll = 0; break;
            case SoulUIPages.Catalogue: weaponListScroll = weaponDetailScroll = 0; revealWeapon = true; break;
            case SoulUIPages.Traits:
                // 新版宽屏特性页的阅读位置要等 SyncJTraitSearch 先记住原位才归零，这里只清旧详情的滚动量；
                // 否则存下来的永远是 0，清空查找时回不到原来读到的位置。
                if (JTraitPage) traitDetailScroll = 0;
                else traitListScroll = traitDetailScroll = 0;
                break;
            case SoulUIPages.Environments: environmentGridScroll = environmentDetailScroll = 0; break;
        }
    }

    private static void EndJSearch(bool cancel = false)
    {
        if (!JTyping) return;
        if (cancel) ChangeJQuery(jSearchPage, jSearchBefore);
        jSearchPage = -1;
        jSearchBefore = "";
        Main.blockInput = false;
        PlayerInput.WritingText = false;
    }

    private static void ReadJSearch()
    {
        if (!JTyping) return;
        if (!JCanSearch || page != jSearchPage || Main.drawingPlayerChat || Main.editSign || Main.editChest)
        {
            EndJSearch();
            return;
        }
        PlayerInput.WritingText = true;
        Main.instance.HandleIME();
        string text = Main.GetInputText(JQuery(page));
        ChangeJQuery(page, text.Replace("\r","").Replace("\n",""));
        if (Main.inputTextEscape || Main.inputTextEnter) EndJSearch(Main.inputTextEscape);
    }

    private static bool JSearchKeys()
    {
        if (JTyping)
        {
            if (!(Main.mouseLeft && Main.mouseLeftRelease || Main.mouseRight && Main.mouseRightRelease)) return true;
            // 点一下结束输入。宽屏的搜索签是最上层：点在签里交给搜索签处理，点在外面只收起输入并消费这次点击。
            bool left = Main.mouseLeft && Main.mouseLeftRelease, right = Main.mouseRight && Main.mouseRightRelease;
            EndJSearch();
            // 记下「这次按下只是结束了输入」。宽屏新版特性页据此把这一下消费掉，不落到刚点的按钮上。
            jSearchDismiss = true;
            if (!SoulJiansuPlacement.WideSky) return false;
            if (JHandleSearchTag(jPointer, left, right)) return true;
            Main.mouseLeftRelease = Main.mouseRightRelease = false;
            return true;
        }
        if (!JCanSearch || !JIdle || Main.mouseLeft || Main.mouseRight || Main.blockInput ||
            !(Main.keyState.IsKeyDown(Keys.LeftControl) || Main.keyState.IsKeyDown(Keys.RightControl)) ||
            !Main.keyState.IsKeyDown(Keys.F) || Main.oldKeyState.IsKeyDown(Keys.F)) return false;
        StartJSearch();
        return JTyping;
    }

    private static string JFindLabel(string placeholder)
    {
        string query = JQuery(page);
        return JTyping ? query + "│" : query.Length == 0 ? placeholder : "查找 · " + query;
    }

    private static string JFindHelp => JTyping ? "输入关键词筛选 · 回车保留 · Esc 取消 · 右键查找框清空"
        : JQuery(page).Length > 0 ? "Ctrl+F 修改查找 · 右键查找框清空" : "Ctrl+F 查找";

    // 宽屏搜索签的展开进度 0～1，随游戏时钟过渡。输入时展开；回车收拢后放大镜带一枚小标，悬停再展开。
    private static float jFindOpen, jFindFrom, jFindAt;
    private static bool jFindShown;
    private const float JSearchTagReach = 250;

    // 展开中的搜索签（放大镜右侧那一块）；收拢时是空矩形。
    private static Rectangle JSearchTagBounds => jFindOpen > .5f
        ? new Rectangle(JLibraryFind.Right - (int)Jpx(4), JLibraryFind.Y, (int)(Jpx(JSearchTagReach) * jFindOpen), JLibraryFind.Height)
        : default;

    // 搜索签右端的清空动作。签没展开时不响应，免得放大镜右侧的按下被它截走。
    private static Rectangle JFindClearBounds
    {
        get
        {
            Rectangle tag = JSearchTagBounds;
            return new(tag.Right - (int)Jpx(32), tag.Y + (int)Jpx(6), (int)Jpx(26), Math.Max(1, tag.Height - (int)Jpx(12)));
        }
    }

    // 放大镜、搜索签和生效小标。搜索签沿用书签的形制，从放大镜右缘向右展开；拖动或开着筛选菜单时收起。
    private static void DrawJSearchTag(bool dragging)
    {
        string query = JQuery(SoulUIPages.Weapons);
        bool finding = JTyping || query.Length > 0;
        bool over = JIdle && (JLibraryFind.Contains(jPointer) || JSearchTagBounds.Contains(jPointer));
        bool show = (JTyping || query.Length > 0 && over) && !dragging && !jFilterOpen;
        if (show != jFindShown)
        {
            jFindShown = show;
            jFindFrom = jFindOpen;
            jFindAt = JNow;
        }
        jFindOpen = jFindFrom + ((show ? 1 : 0) - jFindFrom) * (jAnimate ? JOut(JElapsed(jFindAt, .16f)) : 1);
        Color accent = finding || over ? JJade : JGold * .8f;
        Vector2 lens = JLibraryFind.Center.ToVector2();
        JRing(lens, Jpx(11), accent, 24);
        JLine(lens.X + Jpx(6), lens.Y + Jpx(6), JLibraryFind.Right - Jpx(4), JLibraryFind.Bottom - Jpx(4), accent, 1.5f);
        // 查找生效中：放大镜右上角一枚小菱标，收拢后也看得出列表被筛过。
        if (query.Length > 0) JDiamond(new Vector2(JLibraryFind.Right - Jpx(5), JLibraryFind.Top + Jpx(5)), Jpx(3), JJade);
        Rectangle tag = JSearchTagBounds;
        if (tag.Width < 8) return;
        float open = jFindOpen;
        JBox(tag.X, tag.Y, tag.Width, tag.Height, JNight * (.92f * open));
        Color edge = accent * (.7f * open);
        JLine(tag.X, tag.Y, tag.Right, tag.Y, edge, 1.15f);
        JLine(tag.X, tag.Bottom, tag.Right, tag.Bottom, edge, 1.15f);
        JLine(tag.Right, tag.Y, tag.Right, tag.Bottom, edge, 1.15f);
        Rectangle clear = JFindClearBounds;
        int room = Math.Max(8, clear.X - tag.X - (int)Jpx(20) - (JTyping ? (int)Jpx(10) : 0));
        string text = query.Length > 0 ? JFit(jBody, query, JAux, room) : "输入关键词";
        JText(jBody, JTyping && query.Length > 0 ? text + "│" : text, tag.X + Jpx(12), tag.Center.Y, JAux,
            query.Length > 0 ? JInk * open : JPale * (.7f * open));
        Vector2 cross = clear.Center.ToVector2();
        Color ink = (JHover(clear) ? JJade : JPaper) * open;
        JLine(cross.X - Jpx(5), cross.Y - Jpx(5), cross.X + Jpx(5), cross.Y + Jpx(5), ink, 1.4f);
        JLine(cross.X - Jpx(5), cross.Y + Jpx(5), cross.X + Jpx(5), cross.Y - Jpx(5), ink, 1.4f);
    }

    // 宽屏搜索签的点击：清空动作、签内按下、右键清空。都没命中返回 false，交给后面的控件。
    private static bool JHandleSearchTag(Point pointer, bool pressed, bool inspect)
    {
        if (!SoulJiansuPlacement.WideSky) return false;
        bool onTag = jFindOpen > .5f && JSearchTagBounds.Contains(pointer);
        if (inspect && (onTag || JLibraryFind.Contains(pointer)))
        {
            ChangeJQuery(SoulUIPages.Weapons, "");
            return true;
        }
        if (!pressed) return false;
        if (onTag && JFindClearBounds.Contains(pointer))
        {
            ChangeJQuery(SoulUIPages.Weapons, "");
            return true;
        }
        // 点在签的文字上等于回到输入框；签内按下不落到别处。
        if (onTag && !JTyping) StartJSearch();
        return onTag;
    }

    private static void DrawInfoFind(Rectangle b, Color accent)
    {
        if (!JCanSearch || page == SoulUIPages.Weapons) return;
        int right = b.Right - 14 - (page == SoulUIPages.Traits && b.Width >= 850 ? 328 : 0);
        int width = Math.Min(310, right - b.X - 190);
        if (width < 100) return;
        var bounds = new Rectangle(right - width, b.Y + 8, width, 34);
        string label = page switch
        {
            SoulUIPages.Traits => "查找特性 · Ctrl+F",
            SoulUIPages.Environments => "查找环境 · Ctrl+F",
            _ => "查找武器 · Ctrl+F"
        };
        if (InfoAction(bounds, Fit(JFindLabel(label), width - 48, .66f), JTyping ? accent : InfoQuiet, glyph:SoulGlyph.Book))
            StartJSearch();
        if (InfoHovered(bounds) && Main.mouseRight && Main.mouseRightRelease)
        {
            Main.mouseRightRelease = false;
            EndJSearch();
            ChangeJQuery(page, "");
        }
    }

    // 查找匹配：当前语言的真实物品名、所属族名，以及图鉴登记时的历史名称。历史名称只作搜索别名，界面上不显示它。
    private static bool JMatchesWeapon(int type, string query) =>
        HasText(Lang.GetItemNameValue(type), query) || HasText(WeaponFamilyTags.Of(type), query) ||
        WeaponCatalogue.TryGet(type, out var listed) && HasText(listed.Name, query);
}
