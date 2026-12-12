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
    private static Vector2 JCenter => new((JLeft + JRight) * .5f, (JTop + JBottom) * .5f);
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
    private readonly record struct JiansuIcon(Item Item, Vector2 At, float Size, Color Tint, bool Paused = false);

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
            Terraria.ModLoader.ModContent.GetInstance<SoulUI>().Mod.Logger.Warn("未能读取剑宿界面偏好", error);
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
    private static bool JObserving => page == SoulUIPages.Weapons && JIdle && !JTyping &&
        !Main.drawingPlayerChat && !JConfirmDifficulty && Main.keyState.IsKeyDown(Keys.O);

    private static bool DrawJiansuPreview(SoulItem soul, Player player, Rectangle panel)
    {
        if (!LoadJiansuFonts()) return false;

        JiansuSeat[] seats = JiansuDisplaySeats(soul);
        SoulJiansuTracks formation = SoulJiansuTracks.Read(soul, seats);
        JiansuSlot[] stars = ProjectJiansuSlots(soul, seats, showDrag: true);
        UpdateJiansuUnlocks(soul, stars);
        jView = SoulJiansuPlacement.Fit(panel.Width, panel.Height);
        ProjectJMotion(stars, seats);
        var focus = FocusJiansuSlot(stars);
        var pinned = focus?.Id == jTrackFocus ? focus : null;
        JiansuLink[] tracks = JiansuLinks(stars, formation);
        TickJScroll();
        var shelf = ReadJiansuLibrary(stars, player);
        var row = JIdle ? shelf.Rows.FirstOrDefault(r => VisibleJiansuRow(r.Bounds) && r.Bounds.Contains(jPointer)) : null;
        var hovered = JHover(JDropSky) ? PickJiansuStar(stars, jView.Unproject(jPointer.ToVector2()).ToPoint()) : row?.Entry.Slot;
        if (JObserving) { hovered=null; pinned=null; }
        if (JHover(JDropSky) && hovered != null && pinned == null && hovered.Id != jLastHover)
            RevealJRow(shelf, hovered.Id);
        FocusJMotion(stars,pinned,hovered,tracks);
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
            DrawJiansuBackdrop(stars);
            if (JObserving)
            {
                DrawJiansuSky(stars,tracks,null,null,soul.JiansuPreset,icons);
                return true;
            }
            DrawJiansuHeader(soul);
            DrawJiansuLibrary(shelf, pinned, hovered, icons);
            DrawJDetailSequence(soul, player, focus, pinned, tracks, formation.SpeedPercent, icons);
            DrawJiansuSky(stars, tracks, focus, hovered, soul.JiansuPreset, icons);
            DrawJFlight(icons);
            if (jiansuHosting) DrawJiansuHostDrag(soul, icons);
            JLine(0, JBottom, JWidth, JBottom, JGold * .12f);
            string hint = JiansuHint(soul, hovered, row, formation);
            DrawJHint(hint);
            batch.End();
            // 字形保持线性采样，原版物品则保留像素边缘。
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
                DepthStencilState.None, RasterizerState.CullNone, null, fit);
            foreach (var icon in icons)
            {
                ArmoryItem(icon.Item, icon.At, icon.Size, icon.Tint);
                if (icon.Paused)
                    DrawPauseMark(icon.At, JCompact ? Math.Max(11 * jView.IconScale, 4.5f / JPixelScale) : 11 * jView.IconScale);
            }
            // 提示最后画，避免相邻剑星的像素图标盖住收益读数。
            if (JPreviewMove || jiansuHostDrag?.Drop != null)
            {
                batch.End();
                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                    DepthStencilState.None, RasterizerState.CullNone, null, fit);
                if (JPreviewMove)
                    DrawJDropHint(jView.Project(jiansuDrag.Position), jiansuDrag.Swap >= 0 ? "松手交换剑位" : "松手放置",
                        SoulJiansuTracks.Read(soul),formation);
                else DrawJHostHint(soul,jiansuHostDrag);
            }
            if (JTyping) Main.instance.DrawWindowsIMEPanel(new Vector2(JLibraryFind.Left, JLibraryFind.Bottom), .8f);
        }
        finally
        {
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, RasterizerState.CullNone, null, old);
        }
        return true;
    }

    private static string JiansuHint(SoulItem soul, JiansuSlot hovered, JiansuLibraryRow row, SoulJiansuTracks formation)
    {
        if (jiansuDrag is { Moving: true } drag)
        {
            if (!drag.Inside) return "已移出天幕 · 松手取消排布";
            if (drag.Swap >= 0) return $"{drag.Item.Name} · 松手与{soul.ItemAt(drag.Swap).Name}交换位置 · 右键取消";
            int current = SoulJiansuTracks.Read(soul).SpeedPercent;
            return $"{drag.Item.Name} · 剑魂攻速 +{current}% → +{formation.SpeedPercent}% · 松手放置 · 右键取消";
        }
        if (jiansuHostDrag is { } host)
        {
            if (host.Drop is not { } drop) return $"{host.Item.Name} · 拖入天幕寄宿 · 在天幕外松手取消";
            if (!drop.Allowed) return drop.Reason + " · 右键取消";
            return drop.Exchange ? $"{host.Item.Name} · 松手换下{soul.ItemAt(drop.Slot).Name}，原剑回到背包 · 右键取消"
                : $"{host.Item.Name} · {SlotName(drop.Slot)} · 松手寄宿 · 右键取消";
        }
        if (JHover(JMotionButton)) return "剑宿动效 · 关闭后直接显示结果";
        if (JTyping || JHover(JLibraryFind)) return JFindHelp;
        if (JConfirmDifficulty) return JDifficultyHint() + " · 右键取消";
        if (JHover(JDifficultyButton)) return JDifficultyHint();
        if (Main.GameUpdateCount < feedbackUntil && feedback.Length > 0) return feedback;
        if (JHover(JPausedFilter)) return jiansuLibraryFilter == 3 ? "点击显示全部武器" : "只看暂停剑位 · 选中后可将原物取回背包";
        if (JHover(JLibrarySort)) return jSortDamage ? "点击恢复按族分组" : "点击按武器面板伤害从高到低排序";
        if (JHover(JFamilyButton) && FocusJiansuSlot(JiansuSlots(soul)) is { Family.Length: > 0 } star)
            return $"查看{star.Family}图鉴 · 可继续查看特性与激活条件";
        if (JHover(JObjectiveButton)) return "点击查看成长记忆与当前旅程";
        if (JHover(JLegacyButton)) return "切回旧界面 · 可从顶部重新进入剑宿";
        if (jLibraryGrab >= 0) return "拖动滚动条浏览剑库 · 松手停止";
        string undo = !jiansuHosting && CanUndoJiansu(soul) ? " · Ctrl+Z 撤销排布" : "";
        if (jiansuHosting && JHover(JTargetButton)) return "左键切换开放空位 · 右键恢复自动选择 · 拖到已有剑星上仍可交换";
        if (row != null)
        {
            int slot = row.Entry.Slot == null ? JiansuTargetSlot(soul) : -1;
            string action = row.Entry.Slot != null ? " · 点击定位剑星 · Shift+左键取回背包" :
                " · 拖入空处寄宿，拖到剑星上交换" + (slot >= 0 ? $" · Shift+左键寄宿至{SlotName(slot)}" : "");
            return row.Entry.Item.Name + action + (WeaponCatalogue.TryGet(row.Entry.Item.type, out _) ? " · 右键查看图鉴" : "") + undo;
        }
        if (hovered != null) return $"{hovered.Item.Name} · {SlotName(hovered.Id)} · " +
            (jiansuHosting ? "点击查看详情" : "点击查看详情，按住拖动排布") + undo;
        if (!jiansuHosting && JiansuPresetButtons.Any(JHover)) return "套用阵型会重置手动位置 · Ctrl+Z 撤销上一次排布";
        if (JCompact)
            return (jiansuHosting ? "拖入空处寄宿 · 拖到剑星上交换" : "拖动排布 · Shift+拖动换位" + (undo.Length > 0 ? undo : " · 同族相邻成轨")) +
                $" · Ctrl+F 查找 · {JiansuAssignedKey() ?? "F6"} 旧界面 · Esc 关闭";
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
    }

    private static bool HandleJiansuHeader(Point pointer)
    {
        if (page == SoulUIPages.Weapons && JMotionButton.Contains(pointer)) { ToggleJMotion(); return true; }
        if (HandleJiansuDifficulty(pointer)) return true;
        if (page == SoulUIPages.Weapons && JLegacyButton.Contains(pointer)) return ToggleJiansuPreview();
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
        for (int i = 0; i < JToolCount; i++)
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
            if (NavigationPages[i] != page) SelectPage(NavigationPages[i]);
            return true;
        }
        return false;
    }

    private static void JActiveTab(int x, int y = 52) => JLine(x - 13, y, x + 13, y, JJade, 2);
    private static void JActiveTab(Rectangle tab) => JActiveTab(tab.Center.X, tab.Bottom - 1);

    private static void DrawJiansuHeader(SoulItem soul)
    {
        JBox(0, 0, JWidth, JTop, JNight * .4f);
        JLine(0, JTop, JWidth, JTop, JGold * .14f);
        if (JCompact) { DrawJCompactHeader(); return; }
        JSeal(24, 15, "剑宿", 34);
        JText(jTitle, "天顶剑魂", 76, 26, 26, JInk);
        JText(jKai, "列剑为宿 · 聚星成阵", 78, 50, JAux, JPaper);
        if (page == SoulUIPages.Weapons)
            JText(jBody, "旧界面", JLegacyButton.Center.X, 33, JAux, JHover(JLegacyButton) ? JJade : JPaper, .5f);
        for (int i = 0; i < JTabNames.Length; i++)
        {
            int x = JTabBounds(i).Center.X;
            JText(jBody, JTabNames[i], x, 33, JMain, JHover(JTabBounds(i)) ? JJade : NavigationPages[i] == page ? JInk : JPaper, .5f);
            if (NavigationPages[i] == page || NavigationPages[i] == SoulUIPages.Memories && TrialPages.Contains(page))
                JActiveTab(x);
        }
        JLine(656, 23, 656, 43, JGold * .35f);
        for (int i = 0; i < JToolCount; i++)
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
        if (page == SoulUIPages.Weapons)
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
        JBox(r.X,r.Y,r.Width,r.Height,JJade*(active ? .17f : JHover(r) ? .11f : .035f));
        JText(jKai,label,r.Center.X,r.Center.Y,JCompact ? JCompactSize : JMain,
            active || JHover(r) ? JJade : JPaper,.5f);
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
