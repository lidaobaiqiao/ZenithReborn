using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;

namespace ZenithReborn;

// 信息页继续使用各自的数据、操作和阅读位置，共用剑宿顶栏和返回路径。
public partial class SoulUI
{
    private static readonly int[] JTools =
        [SoulUIPages.BuildNotes, SoulUIPages.BuildGuide, SoulUIPages.CombatReview, SoulUIPages.Recovery];
    private static readonly List<int> jHistory = [];
    private static bool JNavigation => DomainMode && jiansuPreview && editing != null;
    private static Rectangle JToolBounds(int index) => new(678 + 98 * index, 12, 94, 42);
    private static Rectangle JBackButton => new(JRight + 65, 12, 176, 42);
    private static Rectangle JDifficultyButton => JCompact ? new(JWidth - 154, 6, 90, 52) : new(JWidth - 134, 12, 72, 42);
    private static double jDifficultyUntil;
    private static bool jRestoreDifficulty;
    private static bool JConfirmDifficulty => page == SoulUIPages.Weapons && UiTime < jDifficultyUntil;

    private static bool HandleJiansuDifficulty(Point pointer)
    {
        if (page != SoulUIPages.Weapons) return false;
        // 开启和恢复都会改整个世界。确认键与入口分开，双击入口不会直接切换。
        if (JConfirmDifficulty)
        {
            jDifficultyUntil = 0;
            if (JArrangeModeButton.Contains(pointer))
            {
                if (jRestoreDifficulty != SoulDifficulty.Instance.Applied)
                    DomainNote(false, "世界难度已变化，请重新选择。");
                else
                {
                    bool applied = SoulDifficulty.Toggle(out string note);
                    if (applied)
                    {
                        editing.RefreshStats();
                        if (!JEmptySlot(editing, jTargetSlot)) jTargetSlot = -1;
                    }
                    DomainNote(applied, note);
                }
                return true;
            }
            if (JHostModeButton.Contains(pointer) || JDifficultyButton.Contains(pointer)) return true;
        }
        if (!JDifficultyButton.Contains(pointer)) return false;
        string blocked = SoulDifficulty.BlockReason();
        if (blocked.Length > 0) DomainNote(false, blocked);
        else
        {
            jRestoreDifficulty = SoulDifficulty.Instance.Applied;
            jDifficultyUntil = UiTime + 8;
            feedbackUntil = 0;
        }
        return true;
    }

    private static string JDifficultyHint()
    {
        string blocked = SoulDifficulty.BlockReason();
        if (blocked.Length != 0) return blocked;
        return SoulDifficulty.Instance.Applied
            ? "恢复开启前的世界难度 · 传奇剑位暂停，物品保留"
            : "开启传奇将改变整个世界的难度和种子规则（大师＋For the worthy） · 不会重新生成地图";
    }

    private static Rectangle JSourceButton => JCompact ? new(JWidth - 552, 6, 106, 52) : new(JRight - 178, 12, 172, 42);
    private static bool JHasSource => page == SoulUIPages.Weapons && jHistory.Count > 0 && JParent != SoulUIPages.Weapons;
    private static int JParent => jHistory.Count == 0 ? SoulUIPages.Weapons : jHistory[^1];
    private static int JToolCount => editing?.HasLegacyExpansion == true ? JTools.Length : JTools.Length - 1;
    private static string JPageName(int id) => id == SoulUIPages.Weapons ? "剑阵" : SoulUIPages.Name(id);

    // 从资料页定位时保留来路。主动点“剑阵”仍然回到首页并清空返回历史。
    private static void LocateInJiansu()
    {
        int source = page;
        int[] path = jHistory.ToArray();
        SelectPage(SoulUIPages.Weapons);
        if (!JNavigation || source == SoulUIPages.Weapons) return;
        ChangeJQuery(SoulUIPages.Weapons, "");
        jHistory.AddRange(path);
        jHistory.Add(source);
    }

    private static void RememberJiansuPage(int destination)
    {
        if (destination == page) return;
        feedbackUntil = 0;
        // 三个试炼共用上一级，切换类型不向返回栈重复压入试炼页。
        if (TrialPages.Contains(page) && TrialPages.Contains(destination)) return;
        if (destination == SoulUIPages.Weapons) jHistory.Clear();
        else if (jHistory.Count > 0 && destination == JParent) jHistory.RemoveAt(jHistory.Count - 1);
        else
        {
            if (page == SoulUIPages.Weapons) jHistory.Clear();
            jHistory.Remove(page);
            jHistory.Add(page);
        }
    }

    private static readonly int[] TrialPages =
        [SoulUIPages.SurvivalTrial, SoulUIPages.GauntletTrial, SoulUIPages.PrecisionTrial];
    private static readonly string[] TrialNames = ["生存", "连战", "精确御剑"];

    private static bool DrawTrialNavigation(int x, int y, int width)
    {
        int step = JNavigation ? (width + 8) / 4 : width + 8;
        if (InfoAction(new(x, y + 2, step - 8, 32), "返回成长记忆", Accent, glyph: SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.Memories);
            return true;
        }
        if (!JNavigation) return false;
        for (int i = 0; i < TrialPages.Length; i++)
        {
            bool current = page == TrialPages[i];
            var tab = new Rectangle(x + (i + 1) * step, y + 2, step - 8, 32);
            bool pressed = InfoAction(tab, TrialNames[i], current ? JJade : InfoQuiet, glyph: SoulGlyph.Blade);
            if (current) JActiveTab(tab);
            if (!pressed || current) continue;
            SelectPage(TrialPages[i]);
            return true;
        }
        return false;
    }

    private static bool JiansuPageKeys()
    {
        if (!JIdle || Main.mouseLeft || Main.mouseRight || Main.blockInput || Main.drawingPlayerChat) return false;
        if ((page != SoulUIPages.Weapons || JHasSource) && Main.keyState.IsKeyDown(Keys.Back) && !Main.oldKeyState.IsKeyDown(Keys.Back))
        {
            SelectPage(JParent);
            return true;
        }
        if (!(Main.keyState.IsKeyDown(Keys.LeftControl) || Main.keyState.IsKeyDown(Keys.RightControl)) ||
            !Main.keyState.IsKeyDown(Keys.Tab) || Main.oldKeyState.IsKeyDown(Keys.Tab)) return false;
        int index = Math.Max(0, SoulUIPages.Index(page));
        int step = Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift) ? -1 : 1;
        SelectPage(NavigationPages[(index + step + TabCount) % TabCount]);
        return true;
    }

    private static Rectangle JLogicalBounds(Rectangle bounds)
    {
        float scale = SoulJiansuPlacement.Fit(Main.screenWidth, Main.screenHeight).Scale;
        return new((int)(bounds.X * scale), (int)(bounds.Y * scale),
            (int)(bounds.Width * scale), (int)(bounds.Height * scale));
    }

    private static bool DrawJiansuPageHeader()
    {
        if (!JNavigation || !LoadJiansuFonts()) return false;
        jView = SoulJiansuPlacement.Fit(Main.screenWidth, Main.screenHeight);
        var batch = Main.spriteBatch;
        batch.End();
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, Matrix.CreateScale(jView.Scale) * Main.UIScaleMatrix);
        try { DrawJiansuHeader(editing); }
        finally
        {
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, RasterizerState.CullNone, null, Main.UIScaleMatrix);
        }
        return true;
    }
}
