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
    private static Rectangle JLibraryFind => JCompact ? new(128, 69, 161, 56) : SoulJiansuPlacement.WideSky ? new((int)Jpx(22), JTop + 8, (int)Jpx(40), (int)Jpx(40)) : new(128, 76, 161, 28);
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
            case SoulUIPages.Traits: traitListScroll = traitDetailScroll = 0; break;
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
            EndJSearch();
            return false;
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

    private static bool JMatchesWeapon(int type, string query) =>
        HasText(Lang.GetItemNameValue(type), query) || HasText(WeaponFamilyTags.Of(type), query);
}
