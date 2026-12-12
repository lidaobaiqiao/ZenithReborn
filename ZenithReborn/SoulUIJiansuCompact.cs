using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 仅调整排版。画布投影、剑位命中框和成轨距离仍由 SoulJiansuPlacement 管理。
public partial class SoulUI
{
    private static float JPixelScale => Math.Max(.1f, jView.Scale * Main.UIScale);
    private static bool JCompact => JPixelScale < .75f;
    private static bool JTallDetail => JCompact && JBottom >= 1410;
    private static float JCompactSize => Math.Min(33, 13 / JPixelScale);
    private static readonly string[] JCompactTools = ["笔记", "推荐", "记录", "旧物"];
    private static readonly string[] JCompactFilterNames = ["全部", "待寄", "在阵"];

    private static void JCompactTab(Rectangle bounds, string label, bool active = false)
    {
        Point c = bounds.Center;
        float size = Math.Min(JCompactSize, (bounds.Width - 14f) / label.Length);
        JText(jBody, label, c.X, c.Y, size, JHover(bounds) ? JJade : active ? JInk : JMuted, .5f);
        if (active) JLine(c.X - 19, bounds.Bottom - 3, c.X + 19, bounds.Bottom - 3, JJade, 3);
    }

    private static void DrawJCompactHeader()
    {
        JSeal(15, 9, "剑宿", 46);
        if (page == SoulUIPages.Weapons) JCompactTab(JLegacyButton, "旧界面");
        for (int i = 0; i < JTabNames.Length; i++)
            JCompactTab(JTabBounds(i), JTabNames[i], NavigationPages[i] == page ||
                NavigationPages[i] == SoulUIPages.Memories && TrialPages.Contains(page));
        for (int i = 0; i < JToolCount; i++)
            JCompactTab(JToolBounds(i), JCompactTools[i], JTools[i] == page);
        if (page == SoulUIPages.Weapons)
        {
            if (JHasSource) JCompactTab(JSourceButton, "返回");
            JCompactTab(JMotionButton, "动效", jAnimate);
            DrawJMode(JArrangeModeButton, JConfirmDifficulty ? "确认" : "排布", !JConfirmDifficulty && !jiansuHosting);
            DrawJMode(JHostModeButton, JConfirmDifficulty ? "取消" : "寄宿", !JConfirmDifficulty && jiansuHosting);
            JCompactTab(JDifficultyButton, SoulDifficulty.Legendary ? "传奇" : "难度");
        }
        else JCompactTab(JBackButton, "返回");
        Vector2 c = JCloseButton.Center.ToVector2();
        Color tint = JHover(JCloseButton) ? JCinnabar : JMuted;
        JLine(c - new Vector2(10,10), c + new Vector2(10,10), tint, 3);
        JLine(c - new Vector2(10,-10), c + new Vector2(10,-10), tint, 3);
    }

    private static void DrawJCompactFilters(JiansuLibrary shelf)
    {
        JCompactTab(JPausedFilter, $"暂停 {shelf.Paused}", jiansuLibraryFilter == 3);
        bool finding = JTyping || JQuery(SoulUIPages.Weapons).Length > 0;
        float size = JCompactSize * .92f;
        JText(jBody, JFit(jBody, JFindLabel("查找"), size, JLibraryFind.Width-8),
            JLibraryFind.Center.X, JLibraryFind.Center.Y, size, finding || JHover(JLibraryFind) ? JJade : JInk, .5f);
        for (int i = 0; i < JiansuLibraryFilters.Length; i++)
            JCompactTab(JiansuLibraryFilters[i], JCompactFilterNames[i], i == jiansuLibraryFilter);
        JLine(JLibrarySort.Left-2,JLibrarySort.Top+10,JLibrarySort.Left-2,JLibrarySort.Bottom-10,JGold*.64f,2);
        JCompactTab(JLibrarySort, jSortDamage ? "伤害" : "按族", jSortDamage);
        if (shelf.Rows.Length == 0)
            JText(jBody, finding ? "没有匹配项" : "暂无可寄宿的剑", 14, 228, size, JMuted);
        foreach (var header in shelf.Headers)
        {
            if (header.Y < JiansuLibraryList.Top + 16 || header.Y > JiansuLibraryList.Bottom - 16) continue;
            string name = header.Family.Length == 0 ? "其他" : header.Family;
            JText(jKai, name, 14, header.Y, size, JPale);
            JLine(26 + JMeasure(jKai,name,size), header.Y, 282, header.Y, JGold*.32f, 2);
        }
    }
}
