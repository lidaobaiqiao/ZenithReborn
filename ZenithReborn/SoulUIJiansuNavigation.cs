using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;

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
        // 调用来自 UI 绘制层，屏幕尺寸已是 UI 逻辑像素。
        float scale = SoulJiansuPlacement.Fit(Main.screenWidth, Main.screenHeight).Scale;
        return new((int)(bounds.X * scale), (int)(bounds.Y * scale),
            (int)(bounds.Width * scale), (int)(bounds.Height * scale));
    }

    // 问号帮助浮层：只在宽屏剑阵页出现，短列当前模式用得到的动作。聊天、输入文字、拖着东西或难度确认时不开。
    private static bool jHelpOpen;
    private static bool JHelpAllowed => SoulJiansuPlacement.WideSky && page == SoulUIPages.Weapons && JIdle && !JTyping &&
        jBody != null && !Main.drawingPlayerChat && !Main.blockInput && Main.mouseItem.IsAir && !JConfirmDifficulty && !JObserving;

    // 帮助浮层的每一行：操作在前，结果在后。按当前模式取行，用不到的动作不列。
    private static (string Act, string Result)[] JHelpLines()
    {
        var lines = new List<(string, string)>
        {
            ("单击左侧剑珠", "打开或收起剑籍"),
            ("右键剑珠", "看图鉴"),
            ("停在剑星上", "显示剑名"),
            ("按住 Alt", "显示全部剑名"),
            ("按住 O", "观星"),
        };
        if (jiansuHosting)
            lines.AddRange([("从剑珠拖到天幕", "寄宿到空位"), ("拖到剑星上", "交换"), ("Shift+左键点在阵剑珠", "取回背包")]);
        else
            lines.AddRange([("拖动剑星", "排布，同族相邻自动成轨"), ("Shift+拖动", "交换位置"), ("单击剑星", "定位，不开剑籍"), ("Ctrl+Z", "撤销上一次排布")]);
        lines.Add(("Ctrl+F", "查找"));
        lines.Add(("筛选图标", "只看未寄宿、在阵或暂停的剑"));
        lines.Add((JiansuAssignedKey() ?? "F6", "切回旧界面"));
        lines.Add(("Esc", "逐层退回，最后关闭整个界面"));
        return lines.ToArray();
    }

    private const int JHelpAct = 28, JHelpGap = 32, JHelpHead = 54, JHelpStep = 26;

    // 帮助浮层的位置：横向以天幕为心，贴着天幕底边，不压底部提示。绘制、点击和宿名避让都读它。
    // 面板尺寸只随画布、模式和切回旧界面的按键变，变了才重新量一次文字。
    private static Rectangle jHelpPanel;
    private static int jHelpPanelWidth, jHelpPanelHeight, jHelpPanelPixel;
    private static bool jHelpPanelHosting, jHelpPanelReady;
    private static string jHelpPanelKey = "";

    private static Rectangle JHelpPanel
    {
        get
        {
            string key = JiansuAssignedKey() ?? "F6";
            if (!jHelpPanelReady || jHelpPanelWidth != JWidth || jHelpPanelHeight != JHeight || jHelpPanelPixel != (int)(JPixelScale * 1000) ||
                jHelpPanelHosting != jiansuHosting || jHelpPanelKey != key)
            {
                var lines = JHelpLines();
                float act = 0, result = 0;
                foreach (var line in lines)
                {
                    act = MathF.Max(act, jBody == null ? JAux * line.Act.Length : JMeasure(jBody, line.Act, JAux));
                    result = MathF.Max(result, jBody == null ? JAux * line.Result.Length : JMeasure(jBody, line.Result, JAux));
                }
                int width = (int)MathF.Ceiling(JHelpAct * 2 + act + JHelpGap + result);
                int height = JHelpHead + JHelpStep * lines.Length + 12;
                int x = (int)MathF.Round(Math.Clamp(JSkyCenter.X - width * .5f, 12, Math.Max(12, JWidth - width - 12)));
                jHelpPanel = new(x, JBottom - 12 - height, width, height);
                jHelpPanelWidth = JWidth;
                jHelpPanelHeight = JHeight;
                jHelpPanelPixel = (int)(JPixelScale * 1000);
                jHelpPanelHosting = jiansuHosting;
                jHelpPanelKey = key;
                jHelpPanelReady = true;
            }
            return jHelpPanel;
        }
    }

    private static void DrawJHelp()
    {
        if (!jHelpOpen || jBody == null) return;
        Rectangle panel = JHelpPanel;
        var lines = JHelpLines();
        float act = 0;
        foreach (var line in lines) act = MathF.Max(act, JMeasure(jBody, line.Act, JAux));
        JBox(panel.X, panel.Y, panel.Width, panel.Height, JNight * .96f);
        JBox(panel.X + 16, panel.Y, panel.Width - 32, 2, JJade * .8f);
        JText(jBody, "帮助", panel.X + JHelpAct, panel.Y + 28, JMain, JInk);
        JText(jBody, "? 或 Esc 收起", panel.Right - JHelpAct, panel.Y + 28, JAux, JPale, 1);
        JLine(panel.X + JHelpAct, panel.Y + 44, panel.Right - JHelpAct, panel.Y + 44, JGold * .3f);
        for (int i = 0; i < lines.Length; i++)
        {
            float y = panel.Y + JHelpHead + 13 + JHelpStep * i;
            JText(jBody, lines[i].Act, panel.X + JHelpAct, y, JAux, JPale);
            JText(jBody, lines[i].Result, panel.X + JHelpAct + act + JHelpGap, y, JAux, JPaper);
        }
    }

    // 打开帮助浮层。它是剑阵页的最上层：别的浮层收起，剑珠的待点击状态作废，免得关掉帮助后那一抬手变成点选。
    private static void OpenJHelp()
    {
        jHelpOpen = true;
        jFilterOpen = jMoreOpen = jGearOpen = false;
        jBeadArm = null;
        jBeadSlid = false;
    }

    // 问号帮助的按键：问号开关，再按一次收起。Esc 由 JiansuExitLayer 统一管，这里不重复处理。
    private static bool JiansuHelpKeys()
    {
        if (!SoulJiansuPlacement.WideSky || page != SoulUIPages.Weapons) return false;
        // 美式键位上问号是 Shift 加斜杠那颗键；只按斜杠不算。
        bool shift = Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift);
        if (!shift || !Main.keyState.IsKeyDown(Keys.OemQuestion) || Main.oldKeyState.IsKeyDown(Keys.OemQuestion)) return false;
        if (jHelpOpen)
        {
            jHelpOpen = false;
            return true;
        }
        if (!JHelpAllowed) return false;
        OpenJHelp();
        return true;
    }

    // Esc 被剑宿用掉之后仍按着不放时为真。原版靠「上一帧没按」判断按下，只清一帧会被当成第二次按下，
    // 下一帧就把整个界面关掉，所以按住期间每帧都要清掉背包触发键。
    private static bool jEscHeld;
    // 这一帧的 Esc 已经被逐层退出用掉。SoulUI.cs 先调 JiansuExitLayer，UpdateJiansuInput 看到它就不再向下派发操作。
    private static bool jEscConsumed;

    private static void SwallowJEsc()
    {
        PlayerInput.Triggers.Current.Inventory = false;
        if (Main.LocalPlayer != null) Main.LocalPlayer.controlInv = false;
    }

    // 宽屏剑宿逐层退出，按页分流：剑阵页是拖动 → 展开的菜单 → 帮助 → 剑籍 → 难度确认，
    // 特性页见 JTraitExitLayer。退掉一层就拦下这次 Esc，不让原版背包键顺手关掉整个界面；
    // 没有可退的一层时返回 false，仍由原版关闭。聊天、牌匾、箱子和旧布局不经过这里。
    private static bool JiansuExitLayer(bool visible)
    {
        bool down = Main.keyState.IsKeyDown(Keys.Escape);
        if (jEscHeld)
        {
            jEscHeld = down;
            if (down) SwallowJEsc();
        }
        if (!visible || !JNavigation || Main.drawingPlayerChat || Main.editSign || Main.editChest ||
            !down || Main.oldKeyState.IsKeyDown(Keys.Escape)) return false;
        bool used;
        if (JTraitPage) used = JTraitExitLayer();
        else if (JBookPage && !JCompact && LoadJiansuFonts()) used = ExitJBookLayer();
        else if (page != SoulUIPages.Weapons || !SoulJiansuPlacement.WideSky || JTyping || Main.blockInput) return false;
        else used = JWeaponExitLayer();
        if (!used) return false;
        jEscConsumed = true;
        jEscHeld = true;
        SwallowJEsc();
        return true;
    }

    // 剑阵页可退的层，从上到下。
    private static bool JWeaponExitLayer()
    {
        if (jiansuDrag != null || jiansuHostDrag != null || jBeadArm != null || jLibraryGrab >= 0)
        {
            CancelJiansuDrag();
            CancelJiansuArrangement();
            jBeadArm = null;
            jBeadSlid = false;
            jLibraryGrab = -1;
        }
        else if (jFilterOpen || jMoreOpen || jGearOpen) jFilterOpen = jMoreOpen = jGearOpen = false;
        else if (jHelpOpen) jHelpOpen = false;
        else if (jCodex != null) { jCodex = null; jBookmarkBlock = null; }
        else if (JConfirmDifficulty) jDifficultyUntil = 0;
        else return false;
        return true;
    }

    private static bool DrawJiansuPageHeader()
    {
        if (!JNavigation || !LoadJiansuFonts()) return false;
        // UI 绘制层的屏幕尺寸已是 UI 逻辑像素。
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
