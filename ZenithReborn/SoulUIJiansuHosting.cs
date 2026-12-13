using System.Globalization;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 剑库拖拽只持有背包槽和原物品引用；松手才使用现有的背包交换入口。
public partial class SoulUI
{
    private static Rectangle JArrangeModeButton => JCompact ? new(JWidth - 345,6,90,52) : SoulJiansuPlacement.WideSky ? new(JWidth - 228, 14, 70, 34) : new(JRight + 105, 16, 70, 34);
    private static Rectangle JHostModeButton => JCompact ? new(JWidth - 250,6,90,52) : SoulJiansuPlacement.WideSky ? new(JWidth - 154, 14, 68, 34) : new(JRight + 176, 16, 68, 34);
    private static int JCodexX => SoulJiansuPlacement.WideSky && !JCompact ? JWidth - 368 : JRight + 22;
    // 取回与寄宿的动作区。宽屏跟着剑籍内容的排布走（SoulUIJiansuPanels 每帧写入的 jFlow），旧布局固定在右栏底部。
    private static Rectangle JReturnButton => SoulJiansuPlacement.WideSky && jFlow is { } flow
        ? new(JCodexX, flow.Action, 336, 42) : new(JCodexX, JBottom - 64, 336, 42);
    private static Rectangle JDropSky => SoulJiansuPlacement.WideSky ? jView.SkyBounds : new(JLeft, JTop, JRight - JLeft, JBottom - JTop);
    private sealed record JiansuHostDrag(SoulItem Soul, int InventorySlot, Item Item, int Type, Vector2 Cursor, JiansuDrop Drop, bool WasHosting);
    // 只有允许寄宿的落点保留预览副本，松手仍从真实背包重新校验。
    private sealed record JiansuDrop(int Slot, Vector2 Position, bool Exchange, bool Allowed, string Reason, SoulItem Preview = null);
    private static bool jiansuHosting;
    private static int jTargetSlot = -1;
    private static Rectangle JTargetButton => JCompact ? new(JLeft+16,JTop+10,438,56) : SoulJiansuPlacement.WideSky ? new(JRight - 326, 16, 132, 30) : new(JLeft + 16, JTop + 14, 228, 38);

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
        // 拖动结束（松手、右键取消或关界面）后停稳计时作废，下一次拖到同一个剑位要重新计时。
        jDropDwellSlot = int.MinValue;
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
        jHelpOpen = false;
        // 新版特性页的临时状态随界面一起复位：查找前记下的阅读状态、完整规则展开和图鉴带来的定位。
        jTraitSearch = null;
        jTraitFull = false;
        jTraitReveal = "";
        jTraitWord = "";
        jSearchDismiss = false;
        jEscConsumed = jEscHeld = false;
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
            // 拖出天幕就没有落点，停稳计时作废。
            if (drop == null) jDropDwellSlot = int.MinValue;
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
        // 宽屏：这颗星的剑珠被查找或筛选收起来时，按下不替玩家改条件。寄宿模式里按下就是单击，直接清掉条件并定位。
        if (SoulJiansuPlacement.WideSky && LocateHiddenJiansuStar(soul, target.Id)) return true;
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

    // 寄宿落点停稳计时。换了目标、拖出天幕或落点失效就清掉，重新计时。
    private static int jDropDwellSlot = int.MinValue;
    private static float jDropDwellAt;

    private static void DrawJHostHint(SoulItem soul,JiansuHostDrag drag)
    {
        var drop = drag.Drop;
        Vector2 at = jView.Project(drop.Position);
        if (!drop.Allowed)
        {
            jDropDwellSlot = int.MinValue;
            DrawJDropCard(at, false, [drop.Reason], [JDim]);
            return;
        }
        // 同一剑位停稳约四分之一秒才展开属性，换了剑位就重新计时。
        if (jDropDwellSlot != drop.Slot) { jDropDwellSlot = drop.Slot; jDropDwellAt = JNow; }
        bool settled = !jAnimate || JNow - jDropDwellAt >= .25f;

        // 现状取原剑魂，预览取换好后的副本，口径与剑籍一致。
        SoulItem before = drag.Soul, after = drop.Preview ?? drag.Soul;
        Item sitting = drop.Slot >= 0 ? soul.ItemAt(drop.Slot) : new Item();
        bool support = drop.Slot >= 0 && SoulItem.SupportOrdinal(drop.Slot) >= 0;
        int speedBefore = SoulJiansuTracks.Read(before).SpeedPercent, speedAfter = SoulJiansuTracks.Read(after).SpeedPercent;
        Player player = Main.LocalPlayer;
        // 数字格式照剑籍，小数点不随游戏语言变化。
        string Number(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

        // 行和颜色成对加入，保证两者长度一致。
        var lines = new List<string>();
        var colors = new List<Color>();
        void Add(string line, Color color) { lines.Add(line); colors.Add(color); }
        Color worse = new(242, 151, 120);

        Add(drop.Exchange ? $"{sitting.Name} → {drag.Item.Name}" :
            support ? "松手，即寄宿为辅星" : drop.Slot < 10 ? "松手，即寄宿为主星" : "松手，即寄宿至特殊剑位", JInk);
        // 支援位只提供武器特性，不列伤害、族阶和攻速，免得暗示主攻收益。
        if (support) Add("支援位 · 提供武器特性", JPaper);
        else
        {
            // 换出的剑和换入的剑各看一次族阶；同族时结论相同，只出一行。
            void Tier(Item sword)
            {
                string family = JiansuFamily(sword.type);
                if (family.Length == 0) return;
                int from = JTier(before, family), to = JTier(after, family);
                if (from == to) return;
                Add($"{family} {from} → {to} 阶", to > from ? JJade : worse);
            }
            if (drop.Exchange) Tier(sitting);
            if (!drop.Exchange || JiansuFamily(sitting.type) != JiansuFamily(drag.Item.type)) Tier(drag.Item);

            if (speedBefore != speedAfter)
                Add($"全阵攻速 +{speedBefore}% → +{speedAfter}%", speedAfter > speedBefore ? JJade : worse);

            if (settled)
            {
                int damage = after.BladeDamage(player, drag.Item);
                float crit = player.GetWeaponCrit(drag.Item), knockback = player.GetWeaponKnockback(drag.Item);
                if (drop.Exchange && !sitting.IsAir)
                {
                    // 一行「旧 → 新」。显示相同算没变化用墨色，变好青玉、变差橘红。
                    void Row(string label, float from, float to, string format, string unit = "")
                    {
                        string a = Number(from, format), b = Number(to, format);
                        Add($"{label} {a}{unit} → {b}{unit}", a == b ? JInk : to > from ? JJade : worse);
                    }
                    Row("伤害", before.BladeDamage(player, sitting), damage, "0");
                    Row("暴击", player.GetWeaponCrit(sitting), crit, "0.#", "%");
                    Row("击退", player.GetWeaponKnockback(sitting), knockback, "0.##");
                }
                else if (!drop.Exchange)
                    Add($"伤害 {Number(damage, "0")} · 暴击 {Number(crit, "0.#")}% · 击退 {Number(knockback, "0.##")}", JPaper);
            }
        }
        DrawJDropCard(at, true, lines.ToArray(), colors.ToArray());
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
