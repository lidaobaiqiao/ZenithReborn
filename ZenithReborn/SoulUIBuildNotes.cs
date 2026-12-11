using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static int buildNoteIndex, buildNoteScroll;
    private static bool confirmBuildNoteOverwrite, noteChangesOnly;

    private static void ResetBuildNotes()
    {
        buildNoteIndex = buildNoteScroll = 0;
        noteChangesOnly = false;
        confirmBuildNoteOverwrite = false;
    }

    private static int DrawBuildNotes(SoulItem soul, Rectangle body)
    {
        int x = body.X + 14, width = Math.Max(1, body.Width - 28);
        int y = InfoTitle(body, "配阵笔记", "记录当前生效的剑位和武器种类", SoulGlyph.Book, Champagne);
        int buttonWidth = Math.Max(1, (width - 16) / 3);
        if (InfoAction(new(x, y, buttonWidth, 32), "返回武器寄宿", Accent, glyph: SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.Weapons);
            return body.Bottom;
        }
        if (InfoAction(new(x + buttonWidth + 8, y, buttonWidth, 32), "构筑推荐", Accent, glyph: SoulGlyph.Book))
        {
            SelectPage(SoulUIPages.BuildGuide);
            return body.Bottom;
        }
        if (InfoAction(new(x + (buttonWidth + 8) * 2, y, buttonWidth, 32), "实战记录", Accent, glyph: SoulGlyph.Blade))
        {
            SelectPage(SoulUIPages.CombatReview);
            return body.Bottom;
        }
        y += 42;

        var notebook = Main.LocalPlayer.GetModPlayer<SoulBuildNotes>();
        for (int index = 0; index < SoulBuildNotes.PlansPerSoul; index++)
        {
            var button = new Rectangle(x + index * (buttonWidth + 8), y, buttonWidth, 34);
            bool current = index == buildNoteIndex;
            string label = $"方案 {index + 1}" + (current && !JNavigation ? " · 当前" : "");
            if (InfoAction(button, label, current ? Champagne : InfoQuiet, glyph: SoulGlyph.Book))
            {
                buildNoteIndex = index;
                buildNoteScroll = 0;
                confirmBuildNoteOverwrite = false;
            }
            if (current && JNavigation) JActiveTab(button);
        }
        y += 42;

        var slots = notebook.Read(soul, buildNoteIndex);
        string action = slots.Count == 0 ? "记录当前配阵" : confirmBuildNoteOverwrite ? "确认覆盖此方案" : "用当前配阵更新方案";
        int filterWidth = JNavigation && slots.Count > 0 ? Math.Min(width / 3, 218) : 0;
        if (filterWidth > 0 && InfoAction(new(x + width - filterWidth, y, filterWidth, 32),
            noteChangesOnly ? "显示全部剑位" : "只看未就位", noteChangesOnly ? Champagne : InfoQuiet, glyph: SoulGlyph.Book))
        {
            noteChangesOnly = !noteChangesOnly;
            buildNoteScroll = 0;
            confirmBuildNoteOverwrite = false;
        }
        if (InfoAction(new(x, y, filterWidth == 0 ? width : width - filterWidth - 8, 32), action, Accent, soul.Attached && soul.Active.Concat(soul.Supports).Any(SoulItem.CanHost), SoulGlyph.Check))
        {
            if (slots.Count == 0 || confirmBuildNoteOverwrite)
            {
                if (notebook.Record(soul, buildNoteIndex))
                {
                    slots = notebook.Read(soul, buildNoteIndex);
                    noteChangesOnly = false;
                    buildNoteScroll = 0;
                    feedback = "已记录当前配阵";
                    feedbackUntil = Main.GameUpdateCount + 180;
                }
                confirmBuildNoteOverwrite = false;
            }
            else confirmBuildNoteOverwrite = true;
        }
        y += 42;
        var viewport = new Rectangle(x, y, width, Math.Max(0, body.Bottom - y - 10));
        DrawBuildNoteList(soul, viewport, slots);
        return body.Bottom;
    }

    private static void DrawBuildNoteList(SoulItem soul, Rectangle panel, IReadOnlyList<SoulBuildSlot> slots)
    {
        if (panel.Height == 0) return;
        if (slots.Count == 0)
        {
            InfoLines("这套方案还没有记录。", panel.X + 6, panel.Y + 6, panel.Width - 12, InfoQuiet, .7f);
            return;
        }

        const int rowHeight = 60;
        InfoSurface(panel, Accent);
        var viewport = new Rectangle(panel.X + 9, panel.Y + 14, Math.Max(1, panel.Width - 18), Math.Max(0, panel.Height - 28));
        if (viewport.Height == 0) return;
        var statuses = SoulBuildNotes.Compare(soul, Main.LocalPlayer, slots);
        var indices = Enumerable.Range(0, slots.Count)
            .Where(i => !JNavigation || !noteChangesOnly || statuses[i] != SoulBuildAvailability.InPlace).ToArray();
        buildNoteScroll = InfoScroll(viewport, buildNoteScroll, rowHeight * indices.Length);
        if (indices.Length == 0)
        {
            InfoLines("方案中的剑都已就位。", viewport.X + 8, viewport.Y + 6, viewport.Width - 16, Accent, .7f);
            return;
        }
        var visibleSlots = soul.VisibleSlotIds.ToHashSet();
        int chosen = -1, locate = -1;
        InfoClip(viewport, () =>
        {
            int start = buildNoteScroll / rowHeight;
            for (int row = start; row < indices.Length; row++)
            {
                int index = indices[row];
                int y = viewport.Y + row * rowHeight - buildNoteScroll;
                if (y >= viewport.Bottom) break;
                var slot = slots[index];
                var status = statuses[index];
                bool visible = visibleSlots.Contains(slot.Slot);
                string detail = status switch
                {
                    SoulBuildAvailability.InPlace => "已就位",
                    SoulBuildAvailability.Paused => "武器在此剑位，当前暂停",
                    SoulBuildAvailability.OtherSlot => "在这枚剑魂的其他位置",
                    SoulBuildAvailability.Backpack => "在随身剑库",
                    SoulBuildAvailability.OtherSoul => "在背包里的另一枚剑魂中",
                    _ => "随身未找到"
                };
                if (status is not (SoulBuildAvailability.InPlace or SoulBuildAvailability.Paused) && (!visible || !Available(soul, slot.Slot)))
                    detail += " · 原槽未启用";
                var tint = status == SoulBuildAvailability.InPlace ? Accent : Champagne;
                int actionWidth = visible ? Math.Min(114, viewport.Width / 3) : 0;
                string link = !JNavigation ? "" : status switch
                {
                    SoulBuildAvailability.Backpack => "定位背包",
                    SoulBuildAvailability.OtherSlot when SoulBuildNotes.HostedSlot(soul, slot) >= 0 => "现有剑位",
                    SoulBuildAvailability.Missing or SoulBuildAvailability.OtherSoul when SoulBuildNotes.CatalogueType(slot) > 0 => "获取途径",
                    _ => ""
                };
                int linkWidth = link.Length > 0 ? Math.Min(114, viewport.Width / 3) : 0;
                int textWidth = Math.Max(1, viewport.Width - actionWidth - linkWidth - 36);
                if (linkWidth > 0 && InfoAction(new(viewport.Right - actionWidth - linkWidth - 20, y + 14, linkWidth, 32),
                    link, Champagne, glyph: SoulGlyph.Book))
                {
                    locate = index;
                    break;
                }
                Text(Fit(SlotName(slot.Slot) + " · " + slot.Name, textWidth, .72f), new(viewport.X + 12, y + 7), InfoWhite, .72f);
                Text(Fit(detail, textWidth, .62f), new(viewport.X + 12, y + 33), tint, .62f);
                if (visible && InfoAction(new(viewport.Right - actionWidth - 12, y + 14, actionWidth, 32),
                    "定位剑位", tint, glyph: SoulGlyph.Blade))
                {
                    chosen = slot.Slot;
                    break;
                }
                Line(new(viewport.X + 12, y + rowHeight - 1), new(viewport.Right - 12, y + rowHeight - 1), tint * .16f);
            }
        });
        InfoScrollMark(viewport, buildNoteScroll, rowHeight * indices.Length, Accent);
        if (locate >= 0)
        {
            var slot = slots[locate];
            if (statuses[locate] == SoulBuildAvailability.Backpack)
            {
                int bag = SoulBuildNotes.BackpackSlot(Main.LocalPlayer, slot);
                if (bag < 0) { DomainNote(false, "背包里的物品已变化。"); return; }
                LocateInJiansu();
                jTargetSlot = JEmptySlot(soul, slot.Slot) ? slot.Slot : -1;
                if (jTargetSlot < 0 && visibleSlots.Contains(slot.Slot) && Available(soul, slot.Slot))
                    SelectSlot(slot.Slot);
                RevealBackpackSword(soul, bag);
                if (jTargetSlot >= 0) DomainNote(false, $"已定位{slot.Name} · Shift+左键或拖入空处寄宿到{SlotName(slot.Slot)}");
                else if (visibleSlots.Contains(slot.Slot) && Available(soul, slot.Slot))
                {
                    DomainNote(false, $"原位已有剑 · 拖到选中的{SlotName(slot.Slot)}预览交换");
                }
                else DomainNote(false, "原剑位尚未开放，已在剑库标出这把剑。");
            }
            else if (statuses[locate] == SoulBuildAvailability.OtherSlot)
            {
                int actual = SoulBuildNotes.HostedSlot(soul, slot);
                if (actual < 0) return;
                LocateInJiansu();
                jiansuLibraryFilter = 0;
                FocusJiansuStar(soul, actual);
                DomainNote(false, $"当前在{SlotName(actual)} · 方案需要{SlotName(slot.Slot)}");
            }
            else OpenWeaponCatalogue(SoulBuildNotes.CatalogueType(slot));
            return;
        }
        if (chosen < 0) return;
        LocateInJiansu();
        if (!JNavigation)
        {
            SelectSlot(chosen);
            if (DomainMode) SelectArmoryPane(2);
            return;
        }
        if (!soul.ItemAt(chosen).IsAir)
        {
            jiansuLibraryFilter = 0;
            FocusJiansuStar(soul, chosen);
        }
        else if (JEmptySlot(soul, chosen))
        {
            jTargetSlot = chosen;
            jiansuHosting = true;
            jiansuLibraryFilter = 1;
            jiansuLibraryScroll = 0;
            DomainNote(false, $"已指定{SlotName(chosen)} · 将剑拖到天幕空处即可寄宿。");
        }
        else DomainNote(false, SoulProgress.SlotHint(soul, chosen));
    }
}
