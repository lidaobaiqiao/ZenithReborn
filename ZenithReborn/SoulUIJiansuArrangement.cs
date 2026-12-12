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
        Vector2 Position, bool Moving, bool Inside, int Swap = -1);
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
    private static Rectangle[] JOpenPresets =>
    [
        new(JWidth / 2 - 150, 18, 72, 26), new(JWidth / 2 - 70, 18, 52, 26),
        new(JWidth / 2 - 10, 18, 52, 26), new(JWidth / 2 + 50, 18, 52, 26),
    ];
    private static Rectangle JLegendButton => new(JWidth / 2 + 112, 18, 52, 26);
    private static Rectangle[] JiansuPresetButtons => JCompact ? JCompactPresets : SoulJiansuPlacement.WideSky ? JOpenPresets : JWidePresets;
    private static readonly Rectangle[] JWidePresets =
    [
        new(369, 84, 60, 31), new(435, 84, 48, 31), new(489, 84, 48, 31), new(543, 84, 48, 31),
    ];
    private static readonly string[] JiansuPresetNames = ["同心环", "北斗", "剑锋", "归位"];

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
        if (!visible || !JNavigation || Main.drawingPlayerChat ||
            !Main.mouseItem.IsAir)
        {
            CancelJiansuDrag();
            return false;
        }
        float uiScale = Main.UIScale;
        jView = SoulJiansuPlacement.Fit((int)(Main.screenWidth / uiScale), (int)(Main.screenHeight / uiScale));
        ApplyJSkyFrame();
        var mouse = new Vector2(Main.mouseX, Main.mouseY) / (uiScale * jView.Scale);
        jPointer = mouse.ToPoint();
        if (page == SoulUIPages.Weapons && SoulJiansuPlacement.WideSky && jCodex != null && jiansuHostDrag == null
            && jiansuDrag is not { Moving: true } && JCodexVeil.Contains(jPointer))
            PlayerInput.ScrollWheelDelta = 0;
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
            if (page == SoulUIPages.Weapons && !jiansuHosting && !Main.mouseLeft && (Main.keyState.IsKeyDown(Keys.LeftControl) || Main.keyState.IsKeyDown(Keys.RightControl)) &&
                Main.keyState.IsKeyDown(Keys.Z) && !Main.oldKeyState.IsKeyDown(Keys.Z) && UndoJiansuLayout(editing)) return true;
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
        if (!SoulJiansuPlacement.WideSky || jCodex == null) FocusJiansuStar(soul, hit.Id);
        jiansuDrag = new(soul, hit.Id, hit.Item, mouse, hit.Position - mouse, hit.Position, false, true);
        return true;
    }
}
