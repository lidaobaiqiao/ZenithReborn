using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 剑库拖拽只持有背包槽和原物品引用；松手才使用现有的背包交换入口。
public partial class SoulUI
{
    private static Rectangle JArrangeModeButton => JCompact ? new(JWidth - 345,6,90,52) : SoulJiansuPlacement.WideSky ? new(JWidth - 228, 14, 70, 34) : new(JRight + 105, 16, 70, 34);
    private static Rectangle JHostModeButton => JCompact ? new(JWidth - 250,6,90,52) : SoulJiansuPlacement.WideSky ? new(JWidth - 154, 14, 68, 34) : new(JRight + 176, 16, 68, 34);
    private static int JCodexX => SoulJiansuPlacement.WideSky && !JCompact ? JWidth - 368 : JRight + 22;
    private static Rectangle JReturnButton => new(JCodexX, JBottom - 64, 336, 42);
    private static Rectangle JDropSky => SoulJiansuPlacement.WideSky ? jView.SkyBounds : new(JLeft, JTop, JRight - JLeft, JBottom - JTop);
    private sealed record JiansuHostDrag(SoulItem Soul, int InventorySlot, Item Item, int Type, Vector2 Cursor, JiansuDrop Drop, bool WasHosting);
    // 只有允许寄宿的落点保留预览副本，松手仍从真实背包重新校验。
    private sealed record JiansuDrop(int Slot, Vector2 Position, bool Exchange, bool Allowed, string Reason, SoulItem Preview = null);
    private static bool jiansuHosting;
    private static int jTargetSlot = -1;
    private static Rectangle JTargetButton => JCompact ? new(JLeft+16,JTop+10,438,56) : SoulJiansuPlacement.WideSky ? new(JWidth - 470, 16, 132, 30) : new(JLeft + 16, JTop + 14, 228, 38);

    private static bool JEmptySlot(SoulItem soul, int id) => id >= 0 && soul.VisibleSlotIds.Contains(id) &&
        Available(soul, id) && soul.ItemAt(id).IsAir;

    private static bool HandleJiansuTarget(SoulItem soul, bool pressed)
    {
        if (!jiansuHosting || !JHover(JTargetButton)) return false;
        if (Main.mouseRight && Main.mouseRightRelease) jTargetSlot = -1;
        else if (pressed)
        {
            int[] choices = soul.VisibleSlotIds.Where(id => Available(soul, id) && soul.ItemAt(id).IsAir).ToArray();
            int next = Array.IndexOf(choices, jTargetSlot) + 1;
            jTargetSlot = next < choices.Length ? choices[next] : -1;
            feedbackUntil = 0;
        }
        return true;
    }

    private static void DrawJiansuTarget()
    {
        string choice = jTargetSlot < 0 ? "自动" : SlotName(jTargetSlot);
        JText(jBody, (SoulJiansuPlacement.WideSky ? "空位 · " : "寄宿空位 · ") + choice, JTargetButton.X + 8, JTargetButton.Center.Y, JCompact ? JCompactSize : JAux,
            JHover(JTargetButton) || jTargetSlot >= 0 ? JJade : JPaper);
    }
    private static JiansuHostDrag jiansuHostDrag;

    private static void CancelJiansuDrag()
    {
        jDifficultyUntil = 0;
        jLibraryGrab = -1;
        CancelJiansuArrangement();
        if (jiansuHostDrag != null) jiansuHosting = jiansuHostDrag.WasHosting;
        jiansuHostDrag = null;
    }

    private static void ResetJiansuInput()
    {
        ClearJMotion();
        EndJSearch();
        jQueries.Clear();
        CancelJiansuDrag();
        jiansuUndo = null;
        jTargetSlot = -1;
        jHistory.Clear();
        jTrackFocus = -1;
        locatedBackpackSword = null;
        jPointer = new(-1, -1);
        jiansuHosting = false;
        jSortDamage = false;
        jiansuLibraryFilter = jiansuLibraryScroll = 0;
        jCodex = jBeadArm = null;
        jDetail = jOutgoing = null;
        jCodexFresh = false;
        jBookmarkItem = jBookmarkBlock = null;
        jBookmarkT = jMarkFrom = 0;
        jBookmarkRect = default;
        jMarkPhase = jCodexGlow = 0;
        jMoreOpen = jGearOpen = jFilterOpen = false;
    }

    private static int JiansuTargetSlot(SoulItem soul) =>
        jTargetSlot >= 0 ? jTargetSlot : soul.VisibleSlotIds.Where(id => Available(soul, id) && soul.ItemAt(id).IsAir)
            .OrderByDescending(id => SoulItem.SupportOrdinal(id) >= 0).FirstOrDefault(-1);
    private static void ReturnJiansuSword(SoulItem soul, Player player, JiansuSlot focus)
    {
        SelectSlot(focus.Id);
        bool success = ReturnSelected(player, out string error);
        if (success)
        {
            jiansuUndo = null;
            jStarStates.Remove(focus.Item);
            jFlight = null;
            jCompare = null;
            jTrackFocus = -1;
            var next = jiansuLibraryFilter == 3 ? JiansuSlots(soul).FirstOrDefault(s => !s.Unlocked) : null;
            if (next != null) FocusJiansuStar(soul, next.Id);
            else
            {
                int bag = Array.IndexOf(player.inventory, focus.Item, 0, 50);
                if (jiansuLibraryFilter == 3) jiansuLibraryFilter = jiansuLibraryScroll = 0;
                if (bag >= 0 && SoulItem.CanHost(focus.Item) && HighlightReturnedSword(soul, bag) is Vector2 landing)
                    JStartFlight(focus.Item, focus.Id, jView.Project(focus.Position), landing, true);
            }
        }
        DomainNote(success, success ? $"已将{focus.Item.Name}取回背包。" : error);
    }

    // 快捷操作只填空位。已有物品的交换必须拖向明确的目标剑星。
    private static void QuickMoveJiansuSword(SoulItem soul, Player player, JiansuLibraryEntry entry)
    {
        if (entry.Slot != null)
        {
            ReturnJiansuSword(soul, player, entry.Slot);
            return;
        }
        int target = JiansuTargetSlot(soul);
        if (!JEmptySlot(soul, target))
        {
            DomainNote(false, "没有可用空位，拖到剑星上可预览交换。");
            return;
        }
        if (!ReferenceEquals(player.inventory[entry.BackpackSlot], entry.Item)) return;
        Vector2 start = JRowOrigin(soul,entry.Item);
        string family = JiansuFamily(entry.Item.type);
        int tier = JTier(soul,family);
        if (!EquipFromInventory(player, entry.BackpackSlot, target, null, out string reason))
        {
            DomainNote(false, reason);
            return;
        }
        jTargetSlot = -1;
        jiansuUndo = null;
        FocusJiansuStar(soul, target);
        JStartFlight(entry.Item,target,start,jView.Project(JiansuSlots(soul).First(s=>s.Id==target).Position),false,JTier(soul,family)>tier);
        DomainNote(true, $"{entry.Item.Name}已寄宿至{SlotName(target)}。");
    }

    private static bool HandleJiansuHosting(SoulItem soul, Player player, Vector2 mouse, bool held, bool press)
    {
        Point pointer = mouse.ToPoint();
        if (jiansuHostDrag is { } drag)
        {
            if (!ReferenceEquals(drag.Soul, soul) || !ReferenceEquals(player.inventory[drag.InventorySlot], drag.Item) ||
                drag.Item.type != drag.Type || !SoulItem.CanHost(drag.Item))
            {
                CancelJiansuDrag();
                DomainNote(false, "原来的剑已不在背包位置。");
                return true;
            }
            JiansuDrop drop = JDropSky.Contains(pointer) ? ResolveJiansuDrop(soul, drag.Item, jView.Unproject(mouse)) : null;
            if (held)
                jiansuHostDrag = drag with { Cursor = mouse, Drop = drop };
            else
            {
                CancelJiansuDrag();
                if (drop is { Allowed: true })
                {
                    Vector2? placement = drop.Exchange ? null : SoulJiansuPlacement.ToNormalized(drop.Position);
                    Vector2 start = JRowOrigin(soul,drag.Item);
                    string family = JiansuFamily(drag.Item.type);
                    int tier = JTier(soul,family);
                    Item previous = soul.ItemAt(drop.Slot);
                    bool success = EquipFromInventory(player, drag.InventorySlot, drop.Slot, placement, out string error);
                    if (success)
                    {
                        jiansuUndo = null;
                        jiansuHosting = true;
                        if (!drop.Exchange) jTargetSlot = -1;
                        SelectSlot(drop.Slot);
                        JStartFlight(drag.Item,drop.Slot,start,jView.Project(drop.Position),false,JTier(soul,family)>tier);
                        if (drop.Exchange) jCompare = new(previous,drag.Item,JNow+2);
                    }
                    DomainNote(success, success ? drop.Exchange ? "已交换武器，原剑回到这格背包。" : "已寄宿。" : error);
                }
                else if (drop != null) DomainNote(false, drop.Reason);
            }
            return true;
        }

        if (!held || !press) return false;
        var stars = JiansuSlots(soul);
        var target = JPickDisplayed(stars, jView.Unproject(mouse).ToPoint());
        if (target == null)
        {
            if (JDropSky.Contains(pointer))
            {
                jTrackFocus = -1;
                if (SoulJiansuPlacement.WideSky) jCodex = null;
            }
            return false;
        }
        jTrackFocus = target.Id;
        if (!SoulJiansuPlacement.WideSky || jCodex == null) FocusJiansuStar(soul, target.Id);
        return true;
    }

    private static JiansuSlot PickJiansuStar(IEnumerable<JiansuSlot> stars, Point pointer) =>
        stars.FirstOrDefault(star => SoulJiansuPlacement.HitBox(star.Position).Contains(pointer));

    private static JiansuDrop ResolveJiansuDrop(SoulItem soul, Item item, Vector2 mouse)
    {
        var stars = JiansuSlots(soul);
        var occupied = JPickDisplayed(stars, mouse.ToPoint());
        if (occupied != null)
        {
            bool allowed = SoulArmoryPreview.TrySwapCopy(soul, occupied.Id, item, out var exchanged, out string reason);
            return new(occupied.Id, occupied.Position, true, allowed, reason, allowed ? exchanged : null);
        }

        int slot = JiansuTargetSlot(soul);
        var point = SoulJiansuPlacement.Place(mouse, stars.Select(star => star.Position).ToArray());
        if (slot < 0)
            return new(-1, point, false, false, "暂无空位，可与在阵剑交换。");
        if (!JEmptySlot(soul, slot)) return new(slot, point, false, false, "指定剑位已不可用，请重新选择。");
        bool valid = SoulArmoryPreview.TrySwapCopy(soul, slot, item, out var hosted, out string rejection);
        if (valid) hosted.TrySetJiansuPosition(slot, SoulJiansuPlacement.ToNormalized(point));
        return new(slot, point, false, valid, rejection, valid ? hosted : null);
    }

    private static void DrawJHostHint(SoulItem soul,JiansuHostDrag drag)
    {
        var drop = drag.Drop;
        Item sitting = drop.Slot >= 0 ? soul.ItemAt(drop.Slot) : new Item();
        string label = !drop.Allowed ? drop.Reason : drop.Exchange ? $"{sitting.Name} → {drag.Item.Name}" :
            SoulItem.SupportOrdinal(drop.Slot) >= 0 ? "松手，即寄宿为辅星" :
            drop.Slot < 10 ? "松手，即寄宿为主星" : "松手，即寄宿至特殊剑位";
        string change = "";
        if (drop.Allowed && drop.Exchange && !sitting.IsAir)
        {
            change = $"伤害 {sitting.damage} → {drag.Item.damage}";
            string family = JiansuFamily(drag.Item.type);
            if (family.Length > 0 && drop.Preview != null)
            {
                int before = JTier(soul, family), after = JTier(drop.Preview, family);
                if (before != after) change += $"    {family} {before} → {after} 阶";
            }
            int speedBefore = SoulJiansuTracks.Read(soul).SpeedPercent;
            int speedAfter = drop.Preview == null ? speedBefore : SoulJiansuTracks.Read(drop.Preview).SpeedPercent;
            if (speedBefore != speedAfter) change += $"    攻速 +{speedBefore}% → +{speedAfter}%";
        }
        else if (drop.Allowed && drop.Preview != null)
        {
            int speedBefore = SoulJiansuTracks.Read(soul).SpeedPercent;
            int speedAfter = SoulJiansuTracks.Read(drop.Preview).SpeedPercent;
            if (speedBefore != speedAfter) change = $"攻速 +{speedBefore}% → +{speedAfter}%";
        }
        DrawJDropHint(jView.Project(drop.Position), label, change);
    }

    private static void DrawJiansuHostDrag(SoulItem soul, List<JiansuIcon> icons)
    {
        if (jiansuHostDrag is not { } drag || !ReferenceEquals(drag.Soul, soul)) return;
        if (drag.Drop is { } drop)
        {
            Color tint = drop.Allowed ? JJade : JDim;
            Vector2 at = jView.Project(drop.Position);
            JHalo(at, 72, tint * .48f);
            JRing(at, 46, tint * .70f, 66, true);
            JRing(at, 58, tint * .22f, 64);
        }
        Vector2 icon = Vector2.Clamp(drag.Cursor + new Vector2(28, -36), new Vector2(28), new Vector2(JWidth - 28, JHeight - 28));
        icons.Add(new(drag.Item, icon, 52, Color.White));
    }
}
