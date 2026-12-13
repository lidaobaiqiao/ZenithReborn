using System.Collections.Immutable;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;

namespace ZenithReborn;

// 拖动预览只改变这一帧的画面；松手才保存被拖的剑位并同步物品。
public partial class SoulUI
{
    private sealed record JiansuDrag(SoulItem Soul, int Slot, Item Item, Vector2 Start, Vector2 Offset,
        Vector2 Position, bool Moving, bool Inside, int Swap = -1, bool Hidden = false);
    private sealed record JiansuUndo(SoulItem Soul, SoulJiansuPreset Preset, ImmutableSortedDictionary<int, Vector2> Positions,
        SoulJiansuPreset AppliedPreset, ImmutableSortedDictionary<int, Vector2> AppliedPositions);
    private static JiansuUndo jiansuUndo;
    private static Point jPointer = new(-1, -1);
    private static bool JIdle => jiansuDrag == null && jiansuHostDrag == null && jLibraryGrab < 0;
    private static bool JHover(Rectangle bounds) => JIdle && bounds.Contains(jPointer);
    private static bool JPreviewMove => jiansuDrag is { Moving: true, Inside: true };
    private static JiansuDrag jiansuDrag;
    private static readonly Rectangle[] JCompactPresets =
        [new(318,74,117,56), new(436,74,94,56), new(532,74,94,56), new(628,74,94,56)];
    // 宽屏阵型行：三个阵型加一个「归位」动作，整行围绕天幕中心。文字、命中、选中短线和宿名避让都读 JPresetRow 这一份。
    private readonly record struct JPresetOption(string Label, Rectangle Bounds, bool Action);
    private const int JPresetText = 98, JPresetLine = 112;
    private const float JPresetPad = 10;
    // 命中框数组也跟着缓存，读它的地方不用每帧再建一份。
    private static Rectangle[] jPresetRowBounds = [];
    private static Rectangle[] JOpenPresets
    {
        get
        {
            JPresetRow();
            return jPresetRowBounds;
        }
    }
    private static Rectangle JLegendButton
    {
        get
        {
            var row = JPresetRow();
            return new Rectangle(row[^1].Bounds.Right + 18, JPresetText - 22, 64, 44);
        }
    }
    private static Rectangle[] JiansuPresetButtons => JCompact ? JCompactPresets : SoulJiansuPlacement.WideSky ? JOpenPresets : JWidePresets;
    private static readonly Rectangle[] JWidePresets =
    [
        new(369, 84, 60, 31), new(435, 84, 48, 31), new(489, 84, 48, 31), new(543, 84, 48, 31),
    ];
    private static readonly string[] JiansuPresetNames = ["同心环", "北斗", "剑锋", "归位"];

    // 阵型行按布局状态缓存：天幕中心、画布尺寸、显示像素比例变了，或者字体刚加载好，才重新量一次文字；
    // 其余时候直接用上一次的结果。宿名避让每帧要读几十次，不缓存的话每次都要量字、建数组。
    private static JPresetOption[] jPresetRow = [];
    private static float jPresetRowCenter = float.NaN;
    private static int jPresetRowWidth, jPresetRowHeight, jPresetRowPixel;
    private static bool jPresetRowPlain = true;

    // 按实测文字宽度排出整行，命中框盖住文字和选中短线。无界面时字体没有加载，按每字 17 像素估宽，
    // 检查工程直接调输入函数时照样可用。
    private static JPresetOption[] JPresetRow()
    {
        float center = JSkyCenter.X;
        bool plain = jBody == null;
        if (jPresetRow.Length > 0 && jPresetRowCenter == center && jPresetRowPlain == plain &&
            jPresetRowWidth == JWidth && jPresetRowHeight == JHeight && jPresetRowPixel == (int)(JPixelScale * 1000))
            return jPresetRow;
        const float gap = 22, actionGap = 28, height = 44;
        float[] text = JiansuPresetNames.Select(label => plain ? JRead * label.Length : JMeasure(jBody, label, JRead)).ToArray();
        float total = text.Sum() + JPresetPad * 2 * text.Length + gap * 2 + actionGap;
        float x = center - total * .5f;
        var row = new JPresetOption[JiansuPresetNames.Length];
        for (int i = 0; i < row.Length; i++)
        {
            bool action = i == row.Length - 1;
            if (i > 0) x += action ? actionGap : gap;
            int width = (int)MathF.Ceiling(text[i] + JPresetPad * 2);
            row[i] = new(JiansuPresetNames[i], new((int)MathF.Round(x), JPresetText - 22, width, (int)height), action);
            x += width;
        }
        jPresetRow = row;
        jPresetRowBounds = row.Select(option => option.Bounds).ToArray();
        jPresetRowCenter = center;
        jPresetRowPlain = plain;
        jPresetRowWidth = JWidth;
        jPresetRowHeight = JHeight;
        jPresetRowPixel = (int)(JPixelScale * 1000);
        return row;
    }

    private static void CancelJiansuArrangement()
    {
        if (jiansuDrag is { Swap: >= 0 }) jCompare = null;
        jiansuDrag = null;
    }

    private static bool CanUndoJiansu(SoulItem soul) => jiansuUndo is { } step && ReferenceEquals(step.Soul, soul) &&
        step.AppliedPreset == soul.JiansuPreset && ReferenceEquals(step.AppliedPositions, soul.JiansuPositions);

    private static void CommitJiansuLayout(SoulItem soul, SoulJiansuPreset preset, int slot = -1, Vector2 point = default)
    {
        var previous = soul.JiansuPositions;
        var previousPreset = soul.JiansuPreset;
        if (slot < 0) soul.ApplyJiansuPreset(preset);
        else if (!soul.TrySetJiansuPosition(slot, SoulJiansuPlacement.ToNormalized(point))) return;
        if (previousPreset == soul.JiansuPreset && ReferenceEquals(previous, soul.JiansuPositions)) return;
        jiansuUndo = new(soul, previousPreset, previous, soul.JiansuPreset, soul.JiansuPositions);
        feedbackUntil = 0;
        Sync(soul);
    }

    // Shift 明确要求换位，普通拖动仍只让位。两个位置共用一次撤销和同步。
    private static void ExchangeJPositions(SoulItem soul, int first, int second)
    {
        var stars = JiansuSlots(soul);
        var a = stars.FirstOrDefault(s=>s.Id==first);
        var b = stars.FirstOrDefault(s=>s.Id==second);
        if (a == null || b == null || first == second) return;
        var previous = soul.JiansuPositions;
        if (!soul.TrySetJiansuPosition(first,SoulJiansuPlacement.ToNormalized(b.Position)) ||
            !soul.TrySetJiansuPosition(second,SoulJiansuPlacement.ToNormalized(a.Position)))
        {
            soul.JiansuPositions = previous;
            return;
        }
        jiansuUndo = new(soul,soul.JiansuPreset,previous,soul.JiansuPreset,soul.JiansuPositions);
        jCompare = new(b.Item,a.Item,JNow+2);
        Sync(soul);
    }

    private static bool UndoJiansuLayout(SoulItem soul)
    {
        if (!CanUndoJiansu(soul)) return false;
        jCompare = null;
        soul.JiansuPreset = jiansuUndo.Preset;
        soul.JiansuPositions = jiansuUndo.Positions;
        jiansuUndo = null;
        Sync(soul);
        DomainNote(true, "已撤销上一次排布。");
        return true;
    }

    private static bool UpdateJiansuInput(bool visible)
    {
        jPointer = new(-1, -1);
        // 这一帧的 Esc 已经被逐层退出用掉（SoulUI.cs 先调 JiansuExitLayer），下面不再派发任何操作。
        bool escUsed = jEscConsumed;
        jEscConsumed = false;
        if (!visible || !JNavigation || Main.drawingPlayerChat ||
            !Main.mouseItem.IsAir)
        {
            CancelJiansuDrag();
            return false;
        }
        if (escUsed) return true;
        if (!JTraitPage && !JBookPage) jSearchDismiss = false;
        float uiScale = Main.UIScale;
        jView = SoulJiansuPlacement.Fit((int)(Main.screenWidth / uiScale), (int)(Main.screenHeight / uiScale));
        ApplyJSkyFrame();
        var mouse = new Vector2(Main.mouseX, Main.mouseY) / (uiScale * jView.Scale);
        jPointer = mouse.ToPoint();
        if (page == SoulUIPages.Weapons && SoulJiansuPlacement.WideSky && jCodex != null && jiansuHostDrag == null
            && jiansuDrag is not { Moving: true } && JCodexVeil.Contains(jPointer))
            PlayerInput.ScrollWheelDelta = 0;
        // 帮助浮层是最高层：先处理问号开关，再拦下滚轮、右键和左右键，观星、查找、切页和底层输入这一帧都不轮到。
        // 关闭命中仍读真实指针；Esc 的消费逻辑在 JiansuExitLayer，保持不变。
        if (JiansuHelpKeys()) return true;
        if (jHelpOpen)
        {
            PlayerInput.ScrollWheelDelta = 0;
            if (Main.mouseRight) Main.mouseRightRelease = false;
            bool outsideClick = Main.mouseLeft && Main.mouseLeftRelease && !JHelpPanel.Contains(jPointer);
            if (Main.mouseLeft) Main.mouseLeftRelease = false;
            if (outsideClick) jHelpOpen = false;
            return true;
        }
        if (JObserving)
        {
            if (Main.mouseLeft) Main.mouseLeftRelease = false;
            if (Main.mouseRight) Main.mouseRightRelease = false;
            return true;
        }
        if (jPointer.X < JLeft && (Main.mouseLeft || PlayerInput.ScrollWheelDelta != 0)) jScrollTarget = -1;
        if (jLibraryGrab >= 0)
        {
            if (!Main.mouseLeft || Main.mouseRight) jLibraryGrab = -1;
            else ScrubLibrary(ReadJiansuLibrary(JiansuSlots(editing), Main.LocalPlayer), jPointer.Y);
            return true;
        }
        if (JConfirmDifficulty && Main.mouseRight && Main.mouseRightRelease)
        {
            jDifficultyUntil = 0;
            Main.mouseRightRelease = false;
            return true;
        }
        // 观境（按住 O 或锁定按钮）在查找与切页之前拿按键。已在编辑文字时优先交给原输入法。
        if (HandleJRealmKeys()) return true;
        if (JSearchKeys() || JiansuPageKeys()) return true;
        bool pressed = Main.mouseLeft && Main.mouseLeftRelease;
        if (jiansuDrag != null || jiansuHostDrag != null)
        {
            if (Main.mouseRight && Main.mouseRightRelease)
            {
                CancelJiansuDrag();
                return true;
            }
        }
        else
        {
            // 帮助浮层开着时不响应撤销（到不了这里，保险再判一次）。
            if (page == SoulUIPages.Weapons && !jiansuHosting && !jHelpOpen && !Main.mouseLeft && (Main.keyState.IsKeyDown(Keys.LeftControl) || Main.keyState.IsKeyDown(Keys.RightControl)) &&
                Main.keyState.IsKeyDown(Keys.Z) && !Main.oldKeyState.IsKeyDown(Keys.Z) && UndoJiansuLayout(editing)) return true;
            // 宽屏新版特性页自己处理内容区的输入，顶栏在它最后再看；页面里的点击一律消费。
            if (page == SoulUIPages.Traits && JTraitPage)
            {
                if (!UpdateJTraitsInput()) return false;
                Main.mouseLeftRelease = false;
                return true;
            }
            // 三页新版宽屏（成长、环境、图鉴）：页内弹层先拿点击，顶栏在 InputJBook 里兜底。
            if (JBookPage && !JCompact && LoadJiansuFonts()) return InputJBook();
            Point pointer = jPointer;
            if (pressed && HandleJiansuHeader(pointer))
            {
                // 切页的同一次按下不能再触发目标页的按钮。
                Main.mouseLeftRelease = false;
                return true;
            }
            if (page != SoulUIPages.Weapons) return false;
            if (jTargetSlot >= 0 && !JEmptySlot(editing, jTargetSlot)) jTargetSlot = -1;
            if (HandleJiansuTarget(editing, pressed)) return true;
            if (HandleJiansuLibrary(editing, Main.LocalPlayer, mouse, pressed) && jiansuHostDrag == null) return true;
            if (pressed && HandleJiansuDetail(editing, Main.LocalPlayer, pointer))
            {
                Main.mouseLeftRelease = false;
                return true;
            }
        }
        if (jiansuHosting)
            return HandleJiansuHosting(editing, Main.LocalPlayer, mouse, Main.mouseLeft, Main.mouseLeftRelease);
        return HandleJiansuArrangement(editing, mouse, Main.mouseLeft, Main.mouseLeftRelease);
    }

    private static bool HandleJiansuArrangement(SoulItem soul, Vector2 mouse, bool held, bool press)
    {
        if (jiansuDrag is { } drag)
        {
            if (!ReferenceEquals(drag.Soul, soul) || !soul.VisibleSlotIds.Contains(drag.Slot) ||
                !ReferenceEquals(soul.ItemAt(drag.Slot), drag.Item) || drag.Item.IsAir)
            {
                CancelJiansuArrangement();
                return false;
            }
            bool inside = JDropSky.Contains(mouse.ToPoint());
            mouse = jView.Unproject(mouse);
            bool moved = drag.Moving || Vector2.DistanceSquared(mouse, drag.Start) >= 16;
            Vector2 destination = drag.Position;
            int swap = -1;
            if (inside && moved)
            {
                var others = SoulJiansuLayout.Read(soul).Where(seat => seat.Id != drag.Slot).Select(seat => seat.Position).ToArray();
                destination = SoulJiansuPlacement.Place(mouse + drag.Offset, others);
                if (Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift))
                {
                    var peer = PickJiansuStar(JiansuSlots(soul),mouse.ToPoint());
                    if (peer != null && peer.Id != drag.Slot) { swap = peer.Id; destination = peer.Position; }
                }
            }
            if (held)
                jiansuDrag = drag with { Position = destination, Moving = moved, Inside = inside, Swap = swap };
            else
            {
                CancelJiansuArrangement();
                if (swap >= 0) ExchangeJPositions(soul,drag.Slot,swap);
                else if (inside && moved) CommitJiansuLayout(soul, soul.JiansuPreset, drag.Slot, destination);
                // 原地单击一颗剑珠被收起来的星：清掉挡住它的条件并定位，不算排布。
                else if (drag.Hidden) LocateHiddenJiansuStar(soul, drag.Slot);
            }
            return true;
        }
        if (!held || !press) return false;

        for (int i = 0; i < JiansuPresetButtons.Length; i++)
        {
            if (!JiansuPresetButtons[i].Contains(mouse.ToPoint())) continue;
            CommitJiansuLayout(soul, i == 3 ? soul.JiansuPreset : (SoulJiansuPreset)i);
            return true;
        }
        mouse = jView.Unproject(mouse);
        var hit = JPickDisplayed(JiansuSlots(soul), mouse.ToPoint());
        if (hit == null)
        {
            if (JDropSky.Contains(jPointer))
            {
                jTrackFocus = -1;
                if (SoulJiansuPlacement.WideSky) jCodex = null;
            }
            return false;
        }
        jTrackFocus = hit.Id;
        // 宽屏：这颗星的剑珠被查找或筛选收起来时，按下不替玩家改条件，留给原地单击去清。
        bool hidden = SoulJiansuPlacement.WideSky &&
            JHiddenStarHint(ReadJiansuLibrary(JiansuSlots(soul), Main.LocalPlayer), hit).Length > 0;
        if (!SoulJiansuPlacement.WideSky || jCodex == null && !hidden) FocusJiansuStar(soul, hit.Id);
        jiansuDrag = new(soul, hit.Id, hit.Item, mouse, hit.Position - mouse, hit.Position, false, true, Hidden: hidden);
        return true;
    }
}
