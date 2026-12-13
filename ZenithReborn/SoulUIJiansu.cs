using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System.Text;
using System.IO;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;
using ReLogic.Graphics;

namespace ZenithReborn;

// 剑宿共用魂域入口与输入屏蔽。
public partial class SoulUI
{
    private const int JTop = SoulJiansuPlacement.SkyTop, JLeft = SoulJiansuPlacement.SkyLeft;
    private static SoulJiansuPlacement.View jView = SoulJiansuPlacement.Fit(1920, 1080);
    private static int JWidth => jView.CanvasWidth;
    private static int JHeight => jView.CanvasHeight;
    private static int JRight => jView.Right;
    private static int JBottom => jView.Bottom;
    // 圆心取设计天幕投影后的中点。宽屏左右留白不同，旧三栏的左右中点会偏左，宿环和阵型行都以它为心。
    private static Vector2 JCenter => JSkyCenter;
    private static readonly Color JNight = new(5, 7, 10), JInk = new(236, 229, 211), JMuted = new(170, 164, 148),
        JDim = new(119, 117, 107), JCinnabar = new(193, 67, 44), JGold = new(185, 154, 88),
        JPale = new(201, 171, 104), JJade = new(111, 216, 192),
        JPaper = new(214, 208, 194), JAsh = new(196, 186, 168);
    // 逻辑像素。2560×1600 的画布缩放约 1.33，乘上去后落在艺术标题、核心数字、主文、正文、辅助五档。
    private const float JArt = 32f, JCore = 32f, JMain = 20f, JRead = 17f, JAux = 15f, JChapter = 16.5f;
    private static Rectangle JLegacyButton => JCompact ? new(79, 5, 126, 54) : new(209, 12, 80, 42);
    private static Rectangle JCloseButton => new(JWidth - 59, 13, 40, 40);
    private static readonly string[] JTabNames = ["剑阵", "特性", "成长", "环境", "图鉴"];
    private static Rectangle JTabBounds(int index) => JCompact ? new(210 + 92 * index, 5, 91, 54) : new(JLeft + index * 67, 12, 66, 42);
    private static bool jiansuPreview;
    private static SoulInkFont jTitle, jBody, jKai;
    private static Texture2D jSkyTexture, jGlowTexture;
    // PauseSize 大于 0 表示暂停符要压在图标上、由最后的图标批次画（宽屏的星体和剑珠）；0 沿用紧凑和旧三栏的原尺寸。
    // 末尾的 Star 标出这是剑阵剑珠上的武器图标：只有它参与「从别的主页回到剑阵」时的亮度恢复与落位。
    private readonly record struct JiansuIcon(Item Item, Vector2 At, float Size, Color Tint, bool Paused = false, float PauseSize = 0,
        bool Star = false);

    // 只保存在当前 tML 客户端，不随世界、角色或剑魂同步。
    private static string JPreferencePath => Path.Combine(Main.SavePath, "ModConfigs", "ZenithReborn.interface");

    internal static void RestoreJiansuPreference()
    {
        if (Main.dedServ) return;
        jiansuPreview = true;
        try
        {
            jAnimate = !File.Exists(JMotionPath) || File.ReadAllText(JMotionPath).Trim() != "off";
            if (File.Exists(JPreferencePath))
                jiansuPreview = File.ReadAllText(JPreferencePath).Trim() != "legacy";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Terraria.ModLoader.ModContent.GetInstance<SoulUI>().Mod.Logger.Warn("未能读取剑宿界面偏好", error); // 诊断文字不上屏
        }
    }

    private static void SaveJiansuPreference()
    {
        if (Main.dedServ || Main.gameMenu) return;
        try
        {
            string path = JPreferencePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, jiansuPreview ? "jiansu" : "legacy");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            DomainNote(false, "界面已切换，本次选择未能保存。");
        }
    }

    internal static bool ToggleJiansuPreview()
    {
        if (!DomainMode || editing == null || page != SoulUIPages.Weapons)
            return false;
        jiansuPreview = !jiansuPreview;
        ResetJiansuInput();
        // 进入剑宿后页签线回到当前位置；离开时清掉动效状态。
        if (jiansuPreview) { ResetJTurn(); BeginJTurn(-1, page); }
        else ResetJTurn();
        SaveJiansuPreference();
        return true;
    }

    private static string JiansuAssignedKey() =>
        JiansuAssignedKey(InputMode.Keyboard) ?? JiansuAssignedKey(InputMode.KeyboardUI);

    private static string JiansuAssignedKey(InputMode mode)
    {
        // 模组热载入或客户端还在初始化时，某个输入模式的键表可能尚无这项绑定。
        return ZenithReborn.ToggleJiansu != null && PlayerInput.CurrentProfile is { } profile &&
            profile.InputModes.TryGetValue(mode, out var bindings) &&
            bindings.KeyStatus.TryGetValue("ZenithReborn/ToggleJiansu", out var keys)
            ? keys.FirstOrDefault() : null;
    }

    private static bool JiansuShortcutPressed()
    {
        if (ZenithReborn.ToggleJiansu != null &&
            PlayerInput.Triggers.JustPressed.KeyStatus.TryGetValue("ZenithReborn/ToggleJiansu", out bool pressed) && pressed)
            return true;
        return JiansuAssignedKey() == null && Main.keyState.IsKeyDown(Keys.F6) && !Main.oldKeyState.IsKeyDown(Keys.F6);
    }

    private static bool LoadJiansuFonts()
    {
        jTitle ??= SoulInkFont.Load("InkTitle");
        jBody ??= SoulInkFont.Load("InkBody");
        jKai ??= SoulInkFont.Load("InkKai");
        return jTitle.Valid && jBody.Valid && jKai.Valid;
    }

    private static bool JShowNames => !JTyping && !Main.drawingPlayerChat &&
        (Main.keyState.IsKeyDown(Keys.LeftAlt) || Main.keyState.IsKeyDown(Keys.RightAlt));
    // 帮助浮层开着时不进观星：O 键在帮助处理之后才轮到观星判断，这里再把状态条件补上，
    // 保证「帮助开着」本身就算观星不成立，不能只靠调用顺序。
    private static bool JObserving => page == SoulUIPages.Weapons && JIdle && !JTyping &&
        !jHelpOpen && !Main.drawingPlayerChat && !JConfirmDifficulty && Main.keyState.IsKeyDown(Keys.O);

    // 剑珠列占最终显示约 112 像素，其余宽度还给天幕。投影和命中共用这一帧的边距。
    private static void ApplyJSkyFrame()
    {
        bool wide = !JCompact && page == SoulUIPages.Weapons;
        SoulJiansuPlacement.WideSky = wide;
        if (!wide) return;
        float unit = Math.Max(.1f, jView.Scale * Main.UIScale);
        SoulJiansuPlacement.SkyPadLeft = 112f / unit;
        SoulJiansuPlacement.SkyPadRight = 18f / unit;
    }

    private static float Jpx(float display) => display / Math.Max(.1f, JPixelScale);

    private static bool DrawJiansuPreview(SoulItem soul, Player player, Rectangle panel)
    {
        if (!LoadJiansuFonts()) return false;

        JiansuSeat[] seats = JiansuDisplaySeats(soul);
        SoulJiansuTracks formation = SoulJiansuTracks.Read(soul, seats);
        JiansuSlot[] stars = ProjectJiansuSlots(soul, seats, showDrag: true);
        UpdateJiansuUnlocks(soul, stars);
        // Terraria 的 UI 绘制层已把屏幕与鼠标换算为 UI 逻辑像素；不能在这里再除缩放。
        jView = SoulJiansuPlacement.Fit(panel.Width, panel.Height);
        ApplyJSkyFrame();
        ProjectJMotion(stars, seats);
        var focus = FocusJiansuSlot(stars);
        var pinned = focus?.Id == jTrackFocus ? focus : null;
        JiansuLink[] tracks = JiansuLinks(stars, formation);
        TickJScroll();
        var shelf = ReadJiansuLibrary(stars, player);
        UpdateJBookmarkRect(shelf);
        var row = JIdle ? shelf.Rows.FirstOrDefault(r => SoulJiansuPlacement.WideSky ? JBeadHit(r, jPointer) : VisibleJiansuRow(r.Bounds) && r.Bounds.Contains(jPointer)) : null;
        bool reading = SoulJiansuPlacement.WideSky && jCodex != null && jiansuHostDrag == null && jiansuDrag is not { Moving: true }
            && JCodexVeil.Contains(jPointer);
        // 帮助浮层盖住的地方不强调底下的剑星：指针停在面板里就按「没有悬停」算，面板外的剑星也不响应。
        var hovered = !reading && !jHelpOpen && JHover(JDropSky) ? PickJiansuStar(stars, jView.Unproject(jPointer.ToVector2()).ToPoint()) : row?.Entry.Slot;
        if (JObserving) { hovered=null; pinned=null; }
        // 没有剑籍挡着、或者正在拖动（旧剑籍这时不参与强调）时，悬停到新的剑星就把它的剑珠滚进视口。
        if ((jCodex == null || !JIdle) && JHover(JDropSky) && hovered != null && pinned == null && hovered.Id != jLastHover)
            RevealJRow(shelf, hovered.Id);
        if (SoulJiansuPlacement.WideSky && jCodex != null && JCodexStar(soul, player) == null)
            jCodex = null;
        TickJCodexGlow(soul, player, tracks);
        FocusJMotion(stars,pinned,hovered,tracks);
        jOpacity = 1f;
        Matrix old = Main.UIScaleMatrix;
        Matrix fit = Matrix.CreateScale(jView.Scale) * old;
        var icons = new List<JiansuIcon>();
        SpriteBatch batch = Main.spriteBatch;
        // 游戏按整数截断逻辑宽高，覆盖缩放后屏幕末端的不足一个逻辑像素。
        batch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 0, panel.Width + 1, panel.Height + 1),
            new Rectangle(0, 0, 1, 1), JNight);
        batch.End();
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, fit);
        try
        {
            DrawJiansuBackdrop(stars, tracks);
            if (JObserving)
            {
                DrawJiansuSky(stars,tracks,null,null,soul.JiansuPreset,icons);
                return true;
            }
            DrawJiansuHeader(soul);
            if (JCompact) DrawJiansuLibrary(shelf, pinned, hovered, icons);
            if (JCompact) DrawJDetailSequence(soul, player, focus, pinned, tracks, formation.SpeedPercent, icons);
            DrawJiansuSky(stars, tracks, focus, hovered, soul.JiansuPreset, icons);
            if (!JCompact)
            {
                DrawJiansuLibrary(shelf, pinned, hovered, icons);
                DrawJDetailSequence(soul, player, focus, pinned, tracks, formation.SpeedPercent, icons);
                DrawJMenus();
            }
            DrawJFlight(icons);
            if (jiansuHosting) DrawJiansuHostDrag(soul, icons);
            if (!SoulJiansuPlacement.WideSky) JLine(0, JBottom, JWidth, JBottom, JGold * .12f);
            string hint = JiansuHint(soul, hovered, row, formation, shelf);
            DrawJHint(hint);
            batch.End();
            // 字形保持线性采样，原版物品则保留像素边缘。
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
                DepthStencilState.None, RasterizerState.CullNone, null, fit);
            // 回到剑阵时的剑珠返回动效：图标从下方 12 显示像素落稳、亮度从 32% 恢复；一开始拖动就停在当下状态。
            float returnY = JReturnY(), returnAlpha = JReturnAlpha();
            foreach (var icon in icons)
            {
                // 只有剑珠图标参与返回动效，飞行、拖动和书架的图标保持原样。
                bool star = icon.Star && !JCompact;
                ArmoryItem(icon.Item, star ? icon.At + new Vector2(0, returnY) : icon.At, icon.Size, icon.Tint * (star ? returnAlpha : 1f));
                // 暂停符最后画，压在图标上。给了尺寸的垫一层墨底，双竖才看得清。
                if (!icon.Paused) continue;
                var pauseAt = star ? icon.At + new Vector2(0, returnY) : icon.At;
                if (icon.PauseSize > 0) DrawPauseMark(pauseAt, icon.PauseSize, true);
                else DrawPauseMark(pauseAt, JCompact ? Math.Max(11 * jView.IconScale, 4.5f / JPixelScale) : 11 * jView.IconScale);
            }
            // 提示最后画，避免相邻剑星的像素图标盖住收益读数。帮助浮层同理，压在图标上面。
            if (JPreviewMove || jiansuHostDrag?.Drop != null || jHelpOpen)
            {
                batch.End();
                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                    DepthStencilState.None, RasterizerState.CullNone, null, fit);
                if (JPreviewMove)
                    DrawJDropHint(jView.Project(jiansuDrag.Position), jiansuDrag.Swap >= 0 ? "松手交换剑位" : "松手放置",
                        SoulJiansuTracks.Read(soul),formation);
                else if (jiansuHostDrag?.Drop != null) DrawJHostHint(soul,jiansuHostDrag);
                DrawJHelp();
            }
            // 输入法候选框跟着搜索签的文字起点，而不是放大镜左缘。
            if (JTyping) Main.instance.DrawWindowsIMEPanel(new Vector2(JLibraryFind.Right, JLibraryFind.Bottom), .8f);
        }
        finally
        {
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, RasterizerState.CullNone, null, old);
        }
        return true;
    }

    private static string JiansuHint(SoulItem soul, JiansuSlot hovered, JiansuLibraryRow row, SoulJiansuTracks formation,
        JiansuLibrary shelf = null)
    {
        bool wide = SoulJiansuPlacement.WideSky;
        if (jHelpOpen) return "帮助 · ? 或 Esc 收起 · 点外面收起";
        if (jiansuDrag is { Moving: true } drag)
        {
            if (!drag.Inside) return "已移出天幕 · 松手取消排布";
            if (drag.Swap >= 0) return $"{drag.Item.Name} · 松手与{soul.ItemAt(drag.Swap).Name}交换位置 · 右键取消";
            int current = SoulJiansuTracks.Read(soul).SpeedPercent;
            return $"{drag.Item.Name} · 剑魂攻速 +{current}% → +{formation.SpeedPercent}% · 松手放置 · 右键取消";
        }
        if (jiansuHostDrag is { } host)
        {
            if (SoulJiansuPlacement.WideSky)
            {
                if (host.Drop is not { } wideDrop) return "拖入天幕 · 右键取消";
                if (!wideDrop.Allowed) return "右键取消";
                return wideDrop.Exchange ? "松手交换 · 右键取消" : "松手寄宿 · 右键取消";
            }
            if (host.Drop is not { } drop) return $"{host.Item.Name} · 拖入天幕寄宿 · 在天幕外松手取消";
            if (!drop.Allowed) return $"{host.Item.Name} · {drop.Reason} · 右键取消";
            return drop.Exchange ? $"{host.Item.Name} · 松手换下{soul.ItemAt(drop.Slot).Name}，原剑回到背包 · 右键取消"
                : $"{host.Item.Name} · {SlotName(drop.Slot)} · 松手寄宿 · 右键取消";
        }
        // 宽屏把动效、难度、暂停筛选、排序和旧界面入口都收进了菜单，没画出来的控件不参与悬停提示。
        if (!wide && JHover(JMotionButton)) return "剑宿动效 · 关闭后直接显示结果";
        if (JTyping || JHover(JLibraryFind)) return JFindHelp;
        if (JConfirmDifficulty) return JDifficultyHint() + " · 右键取消";
        if (!wide && JHover(JDifficultyButton)) return JDifficultyHint();
        if (Main.GameUpdateCount < feedbackUntil && feedback.Length > 0) return feedback;
        if (!wide && JHover(JPausedFilter)) return jiansuLibraryFilter == 3 ? "点击显示全部武器" : "只看暂停剑位 · 选中后可将原物取回背包";
        if (!wide && JHover(JLibrarySort)) return jSortDamage ? "点击恢复按族分组" : "点击按武器面板伤害从高到低排序";
        if (wide && jFilterOpen && JHover(JFilterRow(4))) return jSortDamage ? "点击恢复按族分组" : "按寄宿后的真实伤害从高到低排序";
        if (wide && JHover(JLegendButton)) return "星象 · 剑星外形一览";
        if (wide && jCodex != null && JHover(JCodexClose)) return "收起剑籍";
        JiansuSlot codexStar = SoulJiansuPlacement.WideSky ? JCodexStar(soul, Main.LocalPlayer) : FocusJiansuSlot(JiansuSlots(soul));
        if (SoulJiansuPlacement.WideSky && jCodex != null && JCodexActionsLive &&
            Vector2.DistanceSquared(jPointer.ToVector2(), new Vector2(JCodexX + 44, JTop + 70)) <= 54f * 54f &&
            WeaponCatalogue.TryGet(jCodex.Item.type, out _))
            return "查看图鉴";
        if (JHover(JFamilyButton) && JCodexActionsLive && JFamilyListed(soul, codexStar))
            return $"查看{codexStar.Family}图鉴 · 可继续查看特性与激活条件";
        if (JHover(JObjectiveButton) && JCodexShowsGoal(soul)) return "点击查看成长记忆与当前旅程";
        if (!wide && JHover(JLegacyButton)) return "切回旧界面 · 可从顶部重新进入剑宿";
        if (jLibraryGrab >= 0) return "拖动滚动条浏览剑库 · 松手停止";
        string undo = !jiansuHosting && CanUndoJiansu(soul) ? " · Ctrl+Z 撤销排布" : "";
        if (jiansuHosting && JHover(JTargetButton)) return "左键切换开放空位 · 右键恢复自动选择 · 拖到已有剑星上仍可交换";
        if (row != null)
        {
            if (SoulJiansuPlacement.WideSky)
            {
                if (jCodex != null && ReferenceEquals(jCodex.Item, row.Entry.Item)) return "再次单击收起";
                return row.Entry.Slot != null ? "单击查看 · Shift+左键取回" : "单击查看 · 拖动寄宿 · 右键图鉴";
            }
            int slot = row.Entry.Slot == null ? JiansuTargetSlot(soul) : -1;
            string action = row.Entry.Slot != null ? " · 点击定位剑星 · Shift+左键取回背包" :
                " · 拖入空处寄宿，拖到剑星上交换" + (slot >= 0 ? $" · Shift+左键寄宿至{SlotName(slot)}" : "");
            return row.Entry.Item.Name + action + (WeaponCatalogue.TryGet(row.Entry.Item.type, out _) ? " · 右键查看图鉴" : "") + undo;
        }
        if (hovered != null)
        {
            if (wide)
            {
                // 这颗星的剑珠被查找或筛选收起来时，先说清单击会发生什么。
                string hidden = JHiddenStarHint(shelf, hovered);
                return $"{hovered.Item.Name} · {SlotName(hovered.Id)} · " + (hidden.Length > 0 ? hidden : "单击左侧剑珠打开剑籍");
            }
            return $"{hovered.Item.Name} · {SlotName(hovered.Id)} · " +
                (jiansuHosting ? "点击查看详情" : "点击查看详情，按住拖动排布") + undo;
        }
        if (!jiansuHosting)
        {
            if (wide)
            {
                // 阵型行里「归位」是动作，和套用阵型分开说。
                var choice = JPresetRow().FirstOrDefault(option => JHover(option.Bounds));
                if (choice.Bounds.Width > 0)
                    return choice.Action
                        ? "归位 · 全部剑星回到当前阵型本来的位置，手动排的剑位会重排 · Ctrl+Z 撤销"
                        : "套用阵型会重置手动位置 · Ctrl+Z 撤销上一次排布";
            }
            else if (JiansuPresetButtons.Any(JHover)) return "套用阵型会重置手动位置 · Ctrl+Z 撤销上一次排布";
        }
        if (JCompact)
            return (jiansuHosting ? "拖入空处寄宿 · 拖到剑星上交换" : "拖动排布 · Shift+拖动换位" + (undo.Length > 0 ? undo : " · 同族相邻成轨")) +
                $" · Ctrl+F 查找 · {JiansuAssignedKey() ?? "F6"} 旧界面 · Esc 关闭";
        if (SoulJiansuPlacement.WideSky && jiansuDrag == null && jiansuHostDrag == null && row == null && hovered == null)
            return "Alt 显名 · O 观星 · ? 帮助" + undo;
        return (jiansuHosting ? "拖入空处寄宿 · 拖到剑星上交换" : "拖动剑星排布 · Shift+拖动交换位置 · 同族相邻自动成轨") + undo + " · 按住 Alt 显示剑名 · 按住 O 观星 · " + JFindHelp +
            $" · {JiansuAssignedKey() ?? "F6"} 切回旧界面 · P / Esc 关闭";
    }

    private static void UnloadJiansuPreview()
    {
        jiansuPreview = false;
        ResetJiansuInput();
        jStarStates.Clear();
        jTitle = jBody = jKai = null;
        // 只有自行创建的程序纹理由这里释放，字体图集由加载器托管。
        jSkyTexture?.Dispose();
        jGlowTexture?.Dispose();
        jDisk?.Dispose();
        jSpike?.Dispose();
        jSkyTexture = jGlowTexture = jDisk = jSpike = null;
        DisposeJiansuNebula();
    }

    private static Rectangle JMoreButton => new(JWidth - 360, 12, 64, 42);
    private static Rectangle JGearButton => new(JWidth - 292, 12, 42, 42);
    private static Rectangle JMenuRow(int index) => new(jGearOpen ? JGearButton.X - 96 : JMoreButton.X, JMoreButton.Bottom + 4 + index * 32, 148, 30);

    private static void DrawJMenus()
    {
        if (!jMoreOpen && !jGearOpen) return;
        int count = jMoreOpen ? JToolCount : 3;
        for (int i = 0; i < count; i++)
        {
            var row = JMenuRow(i);
            JBox(row.X, row.Y, row.Width, row.Height, JNight * .94f);
            string label = jMoreOpen ? JPageName(JTools[i]) : i switch
            {
                0 => jAnimate ? "动效 · 开" : "动效 · 关",
                1 => SoulDifficulty.Legendary ? "传奇已开" : "世界难度",
                _ => "旧界面"
            };
            JText(jBody, label, row.X + 8, row.Center.Y, JAux, JHover(row) ? JJade : JPaper);
        }
    }

    private static bool HandleJiansuMenus(Point pointer)
    {
        if (!SoulJiansuPlacement.WideSky || page != SoulUIPages.Weapons) return false;
        // 难度确认期间这两个入口没有画出，不响应点击，免得抢走确认和取消。
        if (JConfirmDifficulty) return false;
        bool open = jMoreOpen || jGearOpen;
        if (JMoreButton.Contains(pointer))
        {
            jMoreOpen = !jMoreOpen;
            jGearOpen = jFilterOpen = false;
            return true;
        }
        if (JGearButton.Contains(pointer))
        {
            jGearOpen = !jGearOpen;
            jMoreOpen = jFilterOpen = false;
            return true;
        }
        if (jMoreOpen)
        {
            for (int i = 0; i < JToolCount; i++)
            {
                if (!JMenuRow(i).Contains(pointer)) continue;
                jMoreOpen = false;
                if (page != JTools[i]) SelectPage(JTools[i]);
                return true;
            }
            jMoreOpen = false;
        }
        if (jGearOpen)
        {
            if (JMenuRow(0).Contains(pointer)) { jGearOpen = false; ToggleJMotion(); return true; }
            if (JMenuRow(1).Contains(pointer)) { jGearOpen = false; return HandleJiansuDifficulty(JDifficultyButton.Center); }
            if (JMenuRow(2).Contains(pointer)) { jGearOpen = false; return ToggleJiansuPreview(); }
            jGearOpen = false;
        }
        // 进来时菜单是开着的，这次按下又没点在菜单行和两个入口上：只收起菜单，并消费这次按下。
        return open;
    }

    private static bool HandleJiansuHeader(Point pointer)
    {
        // 帮助浮层开着时它是最上层：点在面板里保留，点在外面收起，两种按下都不落到排布、寄宿或别的按钮上。
        if (jHelpOpen)
        {
            if (!JHelpPanel.Contains(pointer)) jHelpOpen = false;
            return true;
        }
        // 底部闲置提示里的「? 帮助」可以点，按问号键同一个开关（顺带收起剑珠待点击状态和三个菜单）。
        if (jHelpBounds.Width > 0 && jHelpBounds.Contains(pointer) && JHelpAllowed)
        {
            OpenJHelp();
            return true;
        }
        // 筛选菜单开着时同理：点在菜单外只关它，这次按下不落到顶栏或天幕上。
        if (SoulJiansuPlacement.WideSky && jFilterOpen && !JFilterMenuBounds.Contains(pointer))
        {
            jFilterOpen = false;
            return true;
        }
        if (HandleJiansuMenus(pointer)) return true;
        if (!SoulJiansuPlacement.WideSky && page == SoulUIPages.Weapons && JMotionButton.Contains(pointer)) { ToggleJMotion(); return true; }
        // 宽屏的难度入口收在设置菜单里，确认和取消仍落在排布、寄宿两个按钮上，提示期间先按它们处理。
        if (SoulJiansuPlacement.WideSky && JConfirmDifficulty && HandleJiansuDifficulty(pointer)) return true;
        if (!SoulJiansuPlacement.WideSky && HandleJiansuDifficulty(pointer)) return true;
        if (!SoulJiansuPlacement.WideSky && page == SoulUIPages.Weapons && JLegacyButton.Contains(pointer)) return ToggleJiansuPreview();
        if (JCloseButton.Contains(pointer))
        {
            Toggle(editing);
            return true;
        }
        if ((JHasSource && JSourceButton.Contains(pointer)) || (page != SoulUIPages.Weapons && JBackButton.Contains(pointer)))
        {
            SelectPage(JParent);
            return true;
        }
        for (int i = 0; i < JToolCount && !SoulJiansuPlacement.WideSky; i++)
        {
            if (!JToolBounds(i).Contains(pointer)) continue;
            if (page != JTools[i]) SelectPage(JTools[i]);
            return true;
        }
        if (page == SoulUIPages.Weapons && (JArrangeModeButton.Contains(pointer) || JHostModeButton.Contains(pointer)))
        {
            jiansuHosting = JHostModeButton.Contains(pointer);
            return true;
        }
        for (int i = 0; i < JTabNames.Length; i++)
        {
            if (!JTabBounds(i).Contains(pointer)) continue;
            // 点当前页只播按下回弹，不触发切页；切其余页由 SelectPage 里的 BeginJTurn 统一启动动效。
            if (NavigationPages[i] != page) SelectPage(NavigationPages[i]);
            else JPressTab(i);
            return true;
        }
        return false;
    }

    private static void JActiveTab(int x, int y = 52) => JLine(x - 13, y, x + 13, y, JJade, 2);
    private static void JActiveTab(Rectangle tab) => JActiveTab(tab.Center.X, tab.Bottom - 1);

    private static void DrawJiansuHeader(SoulItem soul)
    {
        if (!SoulJiansuPlacement.WideSky)
        {
            JBox(0, 0, JWidth, JTop, JNight * .4f);
            JLine(0, JTop, JWidth, JTop, JGold * .14f);
        }
        if (JCompact) { DrawJCompactHeader(); return; }
        JSeal(24, 15, "剑宿", 34);
        JText(jTitle, "天顶剑魂", 76, 26, 26, JInk);
        if (!SoulJiansuPlacement.WideSky)
            JText(jKai, "列剑为宿 · 聚星成阵", 78, 50, JAux, JPaper);
        if (!SoulJiansuPlacement.WideSky && page == SoulUIPages.Weapons)
            JText(jBody, "旧界面", JLegacyButton.Center.X, 33, JAux, JHover(JLegacyButton) ? JJade : JPaper, .5f);
        for (int i = 0; i < JTabNames.Length; i++)
        {
            int x = JTabBounds(i).Center.X;
            bool here = NavigationPages[i] == page || NavigationPages[i] == SoulUIPages.Memories && TrialPages.Contains(page);
            bool wide = SoulJiansuPlacement.WideSky;
            // 页签文字随按下压下再回弹；剑阵 y=42 和信息页 y=52 同时插值，避免切页竖跳。
            int pressY = (int)MathF.Round(JPressY(i));
            int y = (wide ? 28 : 33) + pressY;
            JText(jBody, JTabNames[i], x, y, JMain,
                JHover(JTabBounds(i)) || (wide && here) ? JJade : here ? JInk : wide ? JAsh : JPaper, .5f);
            // 只有主页循环把固定标记换成滑行线；小屏原分支继续画固定标记。
            if (here && wide && !JCompact) DrawJTurnMark(i);
            else if (here) JActiveTab(x, wide ? 42 : 52);
        }
        if (!SoulJiansuPlacement.WideSky) JLine(656, 23, 656, 43, JGold * .35f);
        for (int i = 0; i < JToolCount && !SoulJiansuPlacement.WideSky; i++)
        {
            Rectangle bounds = JToolBounds(i);
            bool active = JTools[i] == page;
            JText(jBody, JPageName(JTools[i]), bounds.Center.X, 33, JRead,
                JHover(bounds) ? JJade : active ? JInk : JAsh, .5f);
            if (active) JActiveTab(bounds.Center.X);
        }
        if (page != SoulUIPages.Weapons)
            JText(jBody, "返回 · " + JPageName(JParent), JBackButton.Center.X, 33, JRead, JHover(JBackButton) ? JJade : JInk, .5f);
        else
        {
            if (!SoulJiansuPlacement.WideSky)
                JText(jKai, jAnimate ? "动效 · 开" : "动效 · 关", JMotionButton.Center.X, 33, JAux,
                    JHover(JMotionButton) ? JJade : JPaper, .5f);
            if (JConfirmDifficulty)
            {
                JText(jBody, jRestoreDifficulty ? "确认恢复" : "确认开启", JArrangeModeButton.Center.X, 33, JAux, JHover(JArrangeModeButton) ? JJade : JPale, .5f);
                JText(jBody, "取消", JHostModeButton.Center.X, 33, JAux, JHover(JHostModeButton) ? JJade : JInk, .5f);
            }
            else DrawJiansuModes();
            if (JHasSource)
                JText(jBody, "返回 · " + JPageName(JParent), JSourceButton.Center.X, 33, JRead,
                    JHover(JSourceButton) ? JJade : JInk, .5f);
        }
        if (SoulJiansuPlacement.WideSky && page == SoulUIPages.Weapons && !JConfirmDifficulty)
        {
            JText(jBody, "更多", JMoreButton.Center.X, JMoreButton.Center.Y, JRead, jMoreOpen || JHover(JMoreButton) ? JJade : JPaper, .5f);
            JText(jBody, "设置", JGearButton.Center.X, JGearButton.Center.Y, JRead, jGearOpen || JHover(JGearButton) ? JJade : JPaper, .5f);
        }
        else if (page == SoulUIPages.Weapons)
            JText(jKai, SoulDifficulty.Legendary ? "传奇已开" : "世界难度", JDifficultyButton.Center.X, 33, JAux,
                JHover(JDifficultyButton) ? JJade : SoulDifficulty.Legendary ? JPale : JPaper, .5f);
        else if (soul.LegendaryOn) JText(jKai, "传奇 · 已开启", JWidth - 62, 32, JAux, JPale, 1);
        Vector2 close = JCloseButton.Center.ToVector2();
        Color closeTint = JHover(JCloseButton) ? JCinnabar : JMuted * .8f;
        JLine(close - new Vector2(6, 6), close + new Vector2(6, 6), closeTint);
        JLine(close - new Vector2(6, -6), close + new Vector2(6, -6), closeTint);
    }

    private static void DrawJiansuModes()
    {
        DrawJMode(JArrangeModeButton,"排布",!jiansuHosting);
        DrawJMode(JHostModeButton,"寄宿",jiansuHosting);
    }

    private static void DrawJMode(Rectangle r,string label,bool active)
    {
        if (!SoulJiansuPlacement.WideSky)
            JBox(r.X,r.Y,r.Width,r.Height,JJade*(active ? .17f : JHover(r) ? .11f : .035f));
        JText(jKai,label,r.Center.X,r.Center.Y,JCompact ? JCompactSize : JMain,
            active || JHover(r) ? JJade : SoulJiansuPlacement.WideSky ? JAsh : JPaper,.5f);
        if (active) JActiveTab(r);
    }

    private static float JMeasure(SoulInkFont font, string text, float size)
    {
        if (font.Covers(text)) return font.Measure(text, size);
        float width = 0f, vanilla = size / 22f;
        var mouse = FontAssets.MouseText.Value;
        foreach (var rune in text.EnumerateRunes())
        {
            string glyph = rune.ToString();
            width += font.Covers(glyph) ? font.Measure(glyph, size) : mouse.MeasureString(glyph).X * vanilla;
        }
        return width;
    }

    // 缺字记录：哪些字因为图集里没有而退回了游戏字体，每项是「图集名、那个字」。
    // 只写不读，不参与绘制；检查工具走完页面后读它，字集漏字会直接报出来，不必靠肉眼从截图里找。
    internal static readonly HashSet<(string Font, string Glyph)> jMissingGlyphs = [];

    private static void JText(SoulInkFont font, string text, float x, float y, float size, Color color, float anchor = 0)
    {
        color *= jOpacity;
        x -= JMeasure(font, text, size) * anchor;
        var origin = new Vector2(MathF.Round(x), MathF.Round(y + size * .36f));
        if (font.Covers(text))
        {
            DrawInk(font, text, origin, size, color);
            return;
        }
        // 缺字只替换那一个字。整段退回游戏字体会让同一句说明出现两种字体。
        float pen = origin.X;
        var run = new StringBuilder();
        bool? ink = null;
        foreach (var rune in text.EnumerateRunes())
        {
            bool covered = font.Covers(rune.ToString());
            if (!covered) jMissingGlyphs.Add((font.Name, rune.ToString()));
            if (ink != null && ink.Value != covered) pen = FlushRun(font, run, pen, origin.Y, y, size, color, ink.Value);
            ink = covered;
            run.Append(rune);
        }
        if (ink != null) FlushRun(font, run, pen, origin.Y, y, size, color, ink.Value);
    }

    private static void DrawInk(SoulInkFont font, string text, Vector2 origin, float size, Color color)
    {
        float fade = color.A / 255f;
        font.Draw(Main.spriteBatch, text, origin + new Vector2(Math.Max(1f, size * .04f), Math.Max(1f, size * .05f)),
            new Color(5, 6, 10) * (fade * .5f), size);
        font.Draw(Main.spriteBatch, text, origin, color, size);
    }

    private static float FlushRun(SoulInkFont font, StringBuilder run, float pen, float baseline, float y, float size, Color color, bool ink)
    {
        if (run.Length == 0) return pen;
        string chunk = run.ToString();
        run.Clear();
        if (ink)
        {
            DrawInk(font, chunk, new(pen, baseline), size, color);
            return pen + font.Measure(chunk, size);
        }
        float vanilla = size / 22f;
        Main.spriteBatch.DrawString(FontAssets.MouseText.Value, chunk, new(pen, y - size * .6f),
            color, 0f, Vector2.Zero, vanilla, SpriteEffects.None, 0f);
        return pen + FontAssets.MouseText.Value.MeasureString(chunk).X * vanilla;
    }

    private static void JVertical(SoulInkFont font, string text, float x, float y, float size, float step, Color color)
    {
        if (font.Covers(text))
        {
            Color ink = color * jOpacity;
            float fade = ink.A / 255f;
            font.DrawVertical(Main.spriteBatch, text, new(x + 1.1f, y), y + 1.2f, new Color(5, 6, 10) * (fade * .5f), size, step / size);
            font.DrawVertical(Main.spriteBatch, text, new(x, y), y, ink, size, step / size);
            return;
        }
        foreach (var rune in text.EnumerateRunes())
        {
            JText(font, rune.ToString(), x, y + size * .5f, size, color, .5f);
            y += step;
        }
    }

    private static void JSeal(int x, int y, string text, int size)
    {
        JBox(x, y, size, size, JCinnabar);
        float em = size / (text.Length + .8f);
        JVertical(jTitle, text, x + size * .5f, y + em * .35f, em, em, JInk);
    }

    private static void JBox(int x, int y, int w, int h, Color color) =>
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(x, y, w, h), new Rectangle(0, 0, 1, 1), color*jOpacity);

    private static void JLine(float x1, float y1, float x2, float y2, Color color, float width = 1) =>
        JLine(new(x1, y1), new(x2, y2), color, width);

    private static void JLine(Vector2 a, Vector2 b, Color color, float width = 1)
    {
        Vector2 delta = b - a;
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, a, new Rectangle(0, 0, 1, 1), color*jOpacity,
            MathF.Atan2(delta.Y, delta.X), new Vector2(0, .5f), new Vector2(delta.Length(), width), SpriteEffects.None, 0);
    }

    private static void JDot(Vector2 at, float radius, Color color) =>
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, at, new Rectangle(0, 0, 1, 1), color*jOpacity,
            0, new Vector2(.5f), radius * 2, SpriteEffects.None, 0);

    private static void JDiamond(Vector2 at, float radius, Color color) =>
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, at, new Rectangle(0, 0, 1, 1), color*jOpacity,
            MathHelper.PiOver4, new Vector2(.5f), radius * 1.414f, SpriteEffects.None, 0);
}
