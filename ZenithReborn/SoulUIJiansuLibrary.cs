using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;

namespace ZenithReborn;

// 剑库分组和行矩形同时服务显示、滚动与取剑。已寄宿行仅用于定位当前剑星。
public partial class SoulUI
{
    private sealed record JiansuLibraryEntry(Item Item, string Family, JiansuSlot Slot, int BackpackSlot);
    private sealed record JiansuLibraryRow(JiansuLibraryEntry Entry, Rectangle Bounds);
    private sealed record JiansuLibraryHeader(string Family, int Y, int Count);
    private sealed record JiansuLibrary(JiansuLibraryHeader[] Headers, JiansuLibraryRow[] Rows, int Scroll, int Limit, int Hosted, int Backpack, int Paused);
    private static Rectangle JPausedFilter => JCompact ? new(4,69,122,56) : new(56, 76, 71, 28);
    private static Rectangle JBeadViewport
    {
        get
        {
            int top = JTop + (int)Jpx(96);
            int bottom = JBottom - (int)Jpx(28);
            return new(0, top, (int)Math.Max(48, Jpx(112)), Math.Max(40, bottom - top));
        }
    }
    private static Rectangle JiansuLibraryList => JCompact ? new(5,191,284,JBottom-261) : SoulJiansuPlacement.WideSky ? JBeadViewport : new(60, 151, 230, JBottom - 192);
    private static int JLibraryStep => JCompact ? 82 : SoulJiansuPlacement.WideSky ? Math.Max(36, (int)Jpx(88)) : 64;
    private static int JLibraryIconX => JCompact ? 46 : 92;
    private static readonly Rectangle[] JCompactFilters =
        [new(0,129,70,51), new(71,129,70,51), new(142,129,70,51)];
    private static Rectangle[] JiansuLibraryFilters => JCompact ? JCompactFilters : JWideFilters;
    private static readonly Rectangle[] JWideFilters =
    [
        new(55, 108, 47, 27), new(103, 108, 61, 27), new(165, 108, 69, 27),
    ];
    private static readonly string[] JiansuLibraryFilterNames = ["全部", "未寄宿", "已在阵中"];
    private static int jiansuLibraryScroll, jiansuLibraryFilter;
    private static bool jSortDamage;
    private sealed record JCodexPick(Item Item, int Bag, int Slot);
    private static JCodexPick jCodex, jBeadArm;
    private static Vector2 jBeadArmAt;
    private static bool jBeadSlid;
    private static Item jBookmarkItem, jBookmarkBlock;
    private static double jBookmarkHold;
    private static float jBookmarkT, jMarkFrom;
    private static int jMarkPhase, jCodexGlow;
    private static bool jMoreOpen, jGearOpen, jFilterOpen;
    private static Rectangle JLibrarySort => JCompact ? new(214,129,78,51) : new(235, 108, 55, 27);

    private static int jLibraryGrab = -1;
    private static Rectangle JLibraryTrack => new(289, JiansuLibraryList.Top, 11, JiansuLibraryList.Height);
    private static Rectangle LibraryThumb(JiansuLibrary shelf) =>
        InfoThumb(JLibraryTrack, shelf.Scroll, JLibraryTrack.Height + shelf.Limit);

    private static void ScrubLibrary(JiansuLibrary shelf, int pointerY)
    {
        int travel = Math.Max(1, JLibraryTrack.Height - 12 - LibraryThumb(shelf).Height);
        float fraction = (pointerY - JLibraryTrack.Top - 6 - jLibraryGrab) / (float)travel;
        jiansuLibraryScroll = (int)MathF.Round(Math.Clamp(fraction, 0, 1) * shelf.Limit);
    }

    private static bool VisibleJiansuRow(Rectangle row) =>
        SoulJiansuPlacement.WideSky ? JiansuLibraryList.Contains(row.Center) : JiansuLibraryList.Contains(row);

    private static JiansuLibrary ReadJiansuLibrary(JiansuSlot[] stars, Player player)
    {
        JiansuLibraryEntry[] bag = LibraryItems(player)
            .Select(i => new JiansuLibraryEntry(player.inventory[i], JiansuFamily(player.inventory[i].type), null, i)).ToArray();
        var hosted = stars.Select(star => new JiansuLibraryEntry(star.Item, star.Family, star, -1)).ToArray();
        int paused = stars.Count(star => !star.Unlocked);
        JiansuLibraryEntry[] entries = jiansuLibraryFilter switch
        {
            1 => bag,
            2 => hosted.Where(entry => entry.Slot.Unlocked).ToArray(),
            3 => hosted.Where(entry => !entry.Slot.Unlocked).ToArray(),
            _ => hosted.Concat(bag).ToArray()
        };
        string query = JQuery(SoulUIPages.Weapons).Trim();
        if (query.Length > 0)
            entries = entries.Where(e => HasText(e.Item.Name, query) || JMatchesWeapon(e.Item.type, query) ||
                e.Slot != null && HasText(e.Slot.RoleName + e.Slot.Number, query)).ToArray();
        JiansuLibraryEntry[][] groups = jSortDamage && entries.Length > 0
            ? [entries.OrderByDescending(entry => entry.Item.damage).ToArray()]
            : JFamilies.Append("").Select(family => entries.Where(entry => entry.Family == family).ToArray())
                .Where(group => group.Length > 0).ToArray();
        bool beads = SoulJiansuPlacement.WideSky && !JCompact;
        int start = beads ? JBeadViewport.Top : JCompact ? 218 : 172;
        int heading = beads ? (int)Jpx(16) : JCompact ? 46 : 34;
        int step = JLibraryStep;
        int limit = Math.Max(0, start + groups.Sum(group => (beads && jSortDamage ? 0 : heading) + group.Length * step) - (beads ? JBeadViewport.Bottom : JiansuLibraryList.Bottom));
        int scroll = Math.Clamp(jiansuLibraryScroll, 0, limit);
        int y = start - scroll;
        var headers = new List<JiansuLibraryHeader>();
        var rows = new List<JiansuLibraryRow>();
        foreach (var group in groups)
        {
            if (!beads || !jSortDamage)
            {
                headers.Add(new(jSortDamage ? "面板伤害从高到低" : group[0].Family, y - 2, group.Length));
                y += beads ? heading : JCompact ? 26 : 26;
            }
            foreach (var entry in group)
            {
                rows.Add(new(entry, beads
                    ? new Rectangle((int)Jpx(64) - (int)Jpx(35), y, (int)Jpx(70), (int)Jpx(70))
                    : new Rectangle(JiansuLibraryList.X, y + 2, JiansuLibraryList.Width - 2, JLibraryStep - 4)));
                y += step;
            }
            y += JCompact ? 20 : 8;
        }
        return new(headers.ToArray(), rows.ToArray(), scroll, limit, hosted.Length - paused, bag.Length, paused);
    }

    private static int locatedBackpackSlot = -1;
    private static Item locatedBackpackSword;

    private static void RevealBackpackSword(SoulItem soul, int index)
    {
        jiansuLibraryFilter = 1;
        jiansuHosting = true;
        HighlightReturnedSword(soul, index);
    }

    private static Vector2? HighlightReturnedSword(SoulItem soul, int index)
    {
        if (!JMatchesWeapon(Main.LocalPlayer.inventory[index].type, JQuery(SoulUIPages.Weapons).Trim()))
            ChangeJQuery(SoulUIPages.Weapons, "");
        if (jiansuLibraryFilter is 2 or 3) jiansuLibraryFilter = 0;
        var shelf = ReadJiansuLibrary(JiansuSlots(soul), Main.LocalPlayer);
        var row = shelf.Rows.FirstOrDefault(r => r.Entry.BackpackSlot == index);
        if (row == null) return null;
        jScrollTarget = -1;
        locatedBackpackSlot = index;
        locatedBackpackSword = row.Entry.Item;
        jiansuLibraryScroll = Math.Clamp(shelf.Scroll + row.Bounds.Center.Y - JiansuLibraryList.Center.Y, 0, shelf.Limit);
        return new Vector2(JLibraryIconX, row.Bounds.Center.Y + shelf.Scroll - jiansuLibraryScroll);
    }

    private static void FocusJiansuStar(SoulItem soul, int id)
    {
        locatedBackpackSword = null;
        SelectSlot(id);
        if (jiansuLibraryFilter == 1) return;
        if ((jiansuLibraryFilter == 3 && Available(soul,id)) || (jiansuLibraryFilter == 2 && !Available(soul,id)))
            jiansuLibraryFilter = 0;
        var shelf = ReadJiansuLibrary(JiansuSlots(soul), Main.LocalPlayer);
        RevealJRow(shelf,id);
    }

    private static bool HandleJiansuLibrary(SoulItem soul, Player player, Vector2 mouse, bool pressed)
    {
        if (AdvanceJBeadPress(soul)) return true;
        Point pointer = mouse.ToPoint();
        if (JLibraryFind.Contains(pointer))
        {
            if (pressed)
            {
                Main.mouseLeftRelease = false;
                StartJSearch();
                return true;
            }
            if (Main.mouseRight && Main.mouseRightRelease)
            {
                Main.mouseRightRelease = false;
                ChangeJQuery(SoulUIPages.Weapons, "");
                return true;
            }
        }
        if (SoulJiansuPlacement.WideSky && pressed && JFilterButton.Contains(pointer))
        {
            jFilterOpen = !jFilterOpen;
            jMoreOpen = jGearOpen = false;
            Main.mouseLeftRelease = false;
            return true;
        }
        if (SoulJiansuPlacement.WideSky && jFilterOpen && pressed)
        {
            int choice = JFilterChoice(pointer);
            if (choice >= 0)
            {
                if (choice == 4) jSortDamage = !jSortDamage;
                else { jiansuLibraryFilter = choice; locatedBackpackSword = null; }
                jiansuLibraryScroll = 0;
                jFilterOpen = false;
                Main.mouseLeftRelease = false;
                return true;
            }
            jFilterOpen = false;
        }
        if (pressed && !SoulJiansuPlacement.WideSky)
        {
            if (JPausedFilter.Contains(pointer))
            {
                ChangeJQuery(SoulUIPages.Weapons, "");
                var paused = JiansuSlots(soul).FirstOrDefault(star => !star.Unlocked);
                jiansuLibraryFilter = jiansuLibraryFilter == 3 || paused == null ? 0 : 3;
                jiansuLibraryScroll = 0;
                locatedBackpackSword = null;
                if (jiansuLibraryFilter == 3) FocusJiansuStar(soul, paused.Id);
                else if (paused == null) DomainNote(false, "当前没有暂停的剑位。");
                return true;
            }
            if (JLibrarySort.Contains(pointer))
            {
                jSortDamage = !jSortDamage;
                jiansuLibraryScroll = 0;
                return true;
            }
            int filter = Array.FindIndex(JiansuLibraryFilters, button => button.Contains(pointer));
            if (filter >= 0)
            {
                locatedBackpackSword = null;
                jiansuLibraryFilter = filter;
                jiansuLibraryScroll = 0;
                return true;
            }
        }
        bool onTrack = !SoulJiansuPlacement.WideSky && JLibraryTrack.Contains(pointer);
        var shelf = ReadJiansuLibrary(JiansuSlots(soul), player);
        bool onBookmark = SoulJiansuPlacement.WideSky && shelf.Rows.Any(row => JBeadHit(row, pointer));
        if (!onTrack && !onBookmark && !JiansuLibraryList.Contains(pointer)) return false;
        int wheel = PlayerInput.ScrollWheelDelta;
        bool inspect = Main.mouseRight && Main.mouseRightRelease;
        if (!pressed && !inspect && wheel == 0) return false;
        if (onTrack && pressed && shelf.Limit > 0)
        {
            Rectangle thumb = LibraryThumb(shelf);
            jLibraryGrab = thumb.Contains(pointer) ? pointer.Y - thumb.Y : thumb.Height / 2;
            ScrubLibrary(shelf, pointer.Y);
            Main.mouseLeftRelease = false;
            return true;
        }
        if (wheel != 0)
        {
            jiansuLibraryScroll = Math.Clamp(shelf.Scroll - wheel / 120 * JLibraryStep, 0, shelf.Limit);
            jBookmarkItem = null;
            jBookmarkT = jMarkFrom = 0;
            jMarkPhase = 0;
            return true;
        }

        var row = shelf.Rows.FirstOrDefault(entry => SoulJiansuPlacement.WideSky ? JBeadHit(entry, pointer) : VisibleJiansuRow(entry.Bounds) && entry.Bounds.Contains(pointer));
        if (row == null) return true;
        if (inspect)
        {
            Main.mouseRightRelease = false;
            if (WeaponCatalogue.TryGet(row.Entry.Item.type, out _)) OpenWeaponCatalogue(row.Entry.Item.type);
            else DomainNote(false, "图鉴暂未收录此物品。");
            return true;
        }
        locatedBackpackSword = null;
        if (Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift))
        {
            Main.mouseLeftRelease = false;
            QuickMoveJiansuSword(soul, player, row.Entry);
            return true;
        }
        if (SoulJiansuPlacement.WideSky)
        {
            // 按下只记住来源。移过阈值才拖背包剑，原地抬起才开关剑籍。
            jBeadArm = new(row.Entry.Item, row.Entry.BackpackSlot, row.Entry.Slot?.Id ?? -1);
            jBeadArmAt = pointer.ToVector2();
            jBeadSlid = false;
            Main.mouseLeftRelease = false;
            return true;
        }
        if (row.Entry.Slot != null)
            SelectSlot(row.Entry.Slot.Id);
        else
        {
            jiansuHostDrag = new(soul, row.Entry.BackpackSlot, row.Entry.Item, row.Entry.Item.type, mouse, null, jiansuHosting);
            jiansuHosting = true;
        }
        return true;
    }

    private static bool JBeadShown(Rectangle bounds) =>
        bounds.Center.Y >= JBeadViewport.Top && bounds.Center.Y <= JBeadViewport.Bottom;

    private static bool JBeadHit(JiansuLibraryRow row, Point pointer)
    {
        if (!SoulJiansuPlacement.WideSky) return row.Bounds.Contains(pointer);
        if (!JBeadShown(row.Bounds)) return false;
        Vector2 center = row.Bounds.Center.ToVector2();
        float radius = row.Bounds.Width * .5f;
        if (Vector2.DistanceSquared(pointer.ToVector2(), center) <= radius * radius) return true;
        if (!ReferenceEquals(row.Entry.Item, jBookmarkItem) || jBookmarkT <= .2f) return false;
        float half = radius * .92f;
        float join = center.X + MathF.Sqrt(Math.Max(0, radius * radius - half * half));
        float right = join + JBookmarkFull(row) * jBookmarkT;
        return pointer.X >= center.X + radius * .35f && pointer.X <= right && Math.Abs(pointer.Y - center.Y) <= half;
    }

    private static float JBookmarkFull(JiansuLibraryRow row)
    {
        var entry = row.Entry;
        bool paused = entry.Slot is { Unlocked: false };
        string place = entry.Slot == null ? "待寄宿" : paused ? $"暂停 {entry.Slot.Number}" : $"{entry.Slot.RoleName} {entry.Slot.Number}";
        string identity = entry.Family.Length == 0 ? place : $"{entry.Family} · {place}";
        float text = Math.Max(JMeasure(jBody, entry.Item.Name, JMain), JMeasure(jBody, identity, JAux));
        return text + row.Bounds.Width * .5f + Jpx(28);
    }

    private static Rectangle JBookmarkBounds(JiansuLibraryRow row)
    {
        int extra = (int)(JBookmarkFull(row) * Math.Clamp(jBookmarkT, 0, 1));
        return new(row.Bounds.X, row.Bounds.Y - 2, row.Bounds.Width + extra, row.Bounds.Height + 4);
    }

    // 书签占位每帧只按这一帧的剑库计算一次，绘制前更新。宿名和流星避让共用，不再各自重读剑库。
    private static Rectangle jBookmarkRect;

    private static void UpdateJBookmarkRect(JiansuLibrary shelf)
    {
        var row = jBookmarkT > .2f && jBookmarkItem != null && editing != null
            ? shelf.Rows.FirstOrDefault(entry => ReferenceEquals(entry.Entry.Item, jBookmarkItem)) : null;
        jBookmarkRect = row == null ? default : JBookmarkBounds(row);
    }

    private static void DrawJBookmark(Vector2 center, float radius, float open, Color family, string name, string identity)
    {
        float half = radius * .92f;
        float join = center.X + MathF.Sqrt(Math.Max(0, radius * radius - half * half));
        float reach = (Math.Max(JMeasure(jBody, name, JMain), JMeasure(jBody, identity, JAux)) + radius + Jpx(28)) * open;
        float right = join + reach;
        float cut = Math.Min(Jpx(10), Math.Max(Jpx(4), reach * .22f));
        int top = (int)MathF.Round(center.Y - half);
        int height = Math.Max(1, (int)MathF.Round(half * 2));
        int left = (int)MathF.Round(join);
        int bodyRight = (int)MathF.Round(right - cut);
        if (bodyRight > left) JBox(left, top, bodyRight - left, height, JNight * (.9f * open));
        int cuts = Math.Max(1, (int)MathF.Round(cut));
        for (int s = 0; s < cuts; s++)
        {
            int inset = (int)MathF.Round(half * ((s + .5f) / cuts));
            JBox(bodyRight + s, top + inset, 1, Math.Max(1, height - inset * 2), JNight * (.9f * open));
        }
        Color edge = family * (.62f * open);
        JLine(join, center.Y - half, right - cut, center.Y - half, edge, 1.15f);
        JLine(right - cut, center.Y - half, right, center.Y, edge, 1.15f);
        JLine(right, center.Y, right - cut, center.Y + half, edge, 1.15f);
        JLine(right - cut, center.Y + half, join, center.Y + half, edge, 1.15f);
        float nameA = Math.Clamp((open - .42f) / .28f, 0, 1);
        float roleA = Math.Clamp((open - .64f) / .26f, 0, 1);
        float textX = center.X + radius + Jpx(16);
        int room = Math.Max(8, (int)(right - textX - Jpx(12)));
        if (nameA > .04f)
            JText(jBody, JFit(jBody, name, JMain, room), textX, center.Y - Jpx(16), JMain, JInk * nameA);
        if (roleA > .04f)
            JText(jBody, JFit(jBody, identity, JAux, room), textX, center.Y + Jpx(16), JAux, JPaper * .72f * roleA);
    }

    private static void ToggleJCodex(JCodexPick pick)
    {
        bool same = jCodex != null && ReferenceEquals(jCodex.Item, pick.Item) && jCodex.Bag == pick.Bag && jCodex.Slot == pick.Slot;
        jCodex = same ? null : pick;
        jBookmarkBlock = pick.Item;
        jBookmarkItem = null;
        jBookmarkT = jMarkFrom = 0;
        jMarkPhase = 0;
        jFilterOpen = jMoreOpen = jGearOpen = false;
    }

    private static bool AdvanceJBeadPress(SoulItem soul)
    {
        if (!SoulJiansuPlacement.WideSky || jBeadArm == null) return false;
        if (jiansuHostDrag != null)
        {
            jBeadArm = null;
            jBeadSlid = false;
            return false;
        }
        if (!Main.mouseLeft)
        {
            var arm = jBeadArm;
            bool slid = jBeadSlid;
            jBeadArm = null;
            jBeadSlid = false;
            // 按下和抬起必须还在同一颗剑珠上；拖出后再松开不算选中。
            if (!slid && JSameBead(soul, arm)) ToggleJCodex(arm);
            return true;
        }
        if (!jBeadSlid && Vector2.Distance(jPointer.ToVector2(), jBeadArmAt) >= Math.Max(3f, Jpx(6)))
        {
            jBeadSlid = true;
            if (jBeadArm.Slot < 0 && jBeadArm.Bag >= 0)
            {
                jiansuHostDrag = new(soul, jBeadArm.Bag, jBeadArm.Item, jBeadArm.Item.type, jPointer.ToVector2(), null, jiansuHosting);
                jiansuHosting = true;
                jBeadArm = null;
                jBookmarkT = jMarkFrom = 0;
                jMarkPhase = 0;
                jBookmarkItem = null;
            }
        }
        return true;
    }

    private static bool JSameBead(SoulItem soul, JCodexPick arm)
    {
        if (arm?.Item == null) return false;
        var row = ReadJiansuLibrary(JiansuSlots(soul), Main.LocalPlayer).Rows.FirstOrDefault(r => JBeadHit(r, jPointer));
        return row != null && ReferenceEquals(row.Entry.Item, arm.Item) && row.Entry.BackpackSlot == arm.Bag
            && (row.Entry.Slot?.Id ?? -1) == arm.Slot;
    }

    private static bool JCanFill(SoulItem soul, int id, Item item) =>
        JEmptySlot(soul,id) && !soul.Stored.Any(old=>!old.IsAir && old.type == item.type) &&
        (SoulItem.SupportOrdinal(id)<0 || SoulSupport.CanSupport(item));

    private static Rectangle JFilterButton => new((int)Jpx(22), JTop + 8 + (int)Jpx(44), (int)Jpx(40), (int)Jpx(40));

    private static int JFilterChoice(Point pointer)
    {
        for (int i = 0; i < 5; i++)
            if (new Rectangle((int)Jpx(70), JTop + 8 + (int)Jpx(44) + i * (int)Jpx(32), (int)Jpx(120), (int)Jpx(30)).Contains(pointer))
                return i;
        return -1;
    }

    // 停留 80ms、展开 210ms、离开宽限 90ms、收起 160ms。划走会倒放，快速划过只重置停留。
    private static void TickJBookmark(Item hover)
    {
        if (ReferenceEquals(hover, jBookmarkBlock)) hover = null;
        else jBookmarkBlock = null;
        float nowP = JMarkProgress();
        bool same = hover != null && ReferenceEquals(hover, jBookmarkItem);
        double age = JNow - jBookmarkHold;
        if (hover == null)
        {
            if (jMarkPhase == 1) BeginJMark(0, null, 0);
            else if (jMarkPhase is 2 or 3) BeginJMark(4, jBookmarkItem, nowP);
            else if (jMarkPhase == 4 && age >= .09) BeginJMark(5, jBookmarkItem, jMarkFrom);
            else if (jMarkPhase == 5 && nowP <= .01f) BeginJMark(0, null, 0);
        }
        else if (!same)
        {
            if (jMarkPhase is 0 or 1) BeginJMark(1, hover, 0);
            else if (jMarkPhase is 2 or 3 or 4) BeginJMark(5, jBookmarkItem, jMarkPhase == 4 ? jMarkFrom : nowP);
            else if (jMarkPhase == 5 && nowP <= .01f) BeginJMark(1, hover, 0);
        }
        else if (jMarkPhase == 0) BeginJMark(1, hover, 0);
        else if (jMarkPhase == 1 && age >= .08) BeginJMark(2, hover, 0);
        else if (jMarkPhase == 2 && nowP >= .999f) BeginJMark(3, hover, 1);
        else if (jMarkPhase is 4 or 5) BeginJMark(2, hover, jMarkPhase == 4 ? jMarkFrom : nowP);
        jBookmarkT = jMarkPhase == 0 ? 0 : JMarkProgress();
    }

    private static void BeginJMark(int phase, Item item, float from)
    {
        jMarkPhase = phase;
        jBookmarkItem = phase == 0 ? null : item;
        jMarkFrom = from;
        jBookmarkHold = JNow;
    }

    private static float JMarkProgress()
    {
        float span = jMarkPhase == 5 ? .16f : .21f;
        float t = jAnimate ? MathHelper.Clamp((float)((JNow - jBookmarkHold) / span), 0, 1) : 1;
        return jMarkPhase switch
        {
            2 => MathHelper.Lerp(jMarkFrom, 1, t),
            3 => 1,
            4 => jMarkFrom,
            5 => MathHelper.Lerp(jMarkFrom, 0, t),
            _ => 0
        };
    }

    private static void DrawJBeads(JiansuLibrary shelf, JiansuSlot hoveredStar, List<JiansuIcon> icons)
    {
        if (jCodex != null && !shelf.Rows.Any(row => ReferenceEquals(row.Entry.Item, jCodex.Item)))
            jCodex = null;
        if (jiansuHostDrag != null || jiansuDrag is { Moving: true })
        {
            jMarkPhase = 0;
            jBookmarkT = jMarkFrom = 0;
            jBookmarkItem = null;
        }
        Item hover = JIdle ? shelf.Rows.FirstOrDefault(row => JBeadHit(row, jPointer))?.Entry.Item : null;
        if (hover == null && jCodex == null && hoveredStar != null) hover = hoveredStar.Item;
        if (jCodex != null && JHover(new Rectangle(JCodexX, JTop, JWidth - JCodexX, JBottom - JTop))) hover = null;
        TickJBookmark(hover);
        bool finding = JTyping || JQuery(SoulUIPages.Weapons).Length > 0;
        JRing(JLibraryFind.Center.ToVector2(), Jpx(11), finding || JHover(JLibraryFind) ? JJade : JGold * .8f, 24);
        JLine(JLibraryFind.Center.X + Jpx(6), JLibraryFind.Center.Y + Jpx(6), JLibraryFind.Right - Jpx(4), JLibraryFind.Bottom - Jpx(4), finding || JHover(JLibraryFind) ? JJade : JGold * .8f, 1.5f);
        JText(jBody, "≡", JFilterButton.Center.X, JFilterButton.Center.Y, JMain, jFilterOpen || JHover(JFilterButton) ? JJade : JPaper, .5f);
        if (jFilterOpen)
        {
            string[] names = ["全部", "待寄宿", "已在阵中", "暂停", jSortDamage ? "按族" : "按伤害"];
            for (int i = 0; i < names.Length; i++)
            {
                var rect = new Rectangle((int)Jpx(70), JTop + 8 + (int)Jpx(44) + i * (int)Jpx(32), (int)Jpx(120), (int)Jpx(30));
                bool on = i < 4 && i == jiansuLibraryFilter;
                JBox(rect.X, rect.Y, rect.Width, rect.Height, JNight * .92f);
                JText(jBody, names[i], rect.X + 10, rect.Center.Y, JAux, JHover(rect) || on ? JJade : JPaper);
            }
        }
        if (shelf.Rows.Length == 0)
            JText(jBody, finding ? "没有匹配 · 右键清空" : "暂无剑", Jpx(28), JBeadViewport.Top + 24, JAux, JPaper);
        foreach (var row in shelf.Rows)
        {
            if (!JBeadShown(row.Bounds)) continue;
            var entry = row.Entry;
            bool dragging = jiansuHostDrag != null || jiansuDrag is { Moving: true };
            bool source = dragging && ReferenceEquals(entry.Item, jiansuHostDrag?.Item ?? jiansuDrag?.Item);
            float presence = !dragging ? 1f : source ? .5f : .28f;
            bool chosen = !dragging && jCodex != null && ReferenceEquals(jCodex.Item, entry.Item);
            bool marked = ReferenceEquals(entry.Item, jBookmarkItem);
            float open = marked ? jBookmarkT : 0;
            Vector2 center = row.Bounds.Center.ToVector2();
            Color family = entry.Slot == null ? JGold * .75f : entry.Slot.Unlocked ? JFamilyColor(entry.Family) : JMuted;
            float radius = row.Bounds.Width * .5f;
            bool paused = entry.Slot is { Unlocked: false };
            if (open > .02f)
            {
                string place = entry.Slot == null ? "待寄宿" : paused ? $"暂停 {entry.Slot.Number}" : $"{entry.Slot.RoleName} {entry.Slot.Number}";
                string identity = entry.Family.Length == 0 ? place : $"{entry.Family} · {place}";
                DrawJBookmark(center, radius, open, family, entry.Item.Name, identity);
            }
            JSolid(center, radius - 3f, family * (paused ? .08f : .16f) * presence);
            JRing(center, radius - 4.5f, family * .24f * presence, 24);
            JRing(center, radius, family * (paused ? .42f : .88f) * presence, 32);
            for (int arc = 0; arc < 5; arc++)
            {
                float a0 = -2.45f + arc * .18f;
                float rim = radius - 1.7f;
                JLine(center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * rim,
                    center + new Vector2(MathF.Cos(a0 + .18f), MathF.Sin(a0 + .18f)) * rim,
                    Color.White * (paused ? .12f : .32f), 1.35f);
            }
            if (chosen) JRing(center, radius + Jpx(4), JJade * .85f, 32);
            if (entry.Slot is { Unlocked: false }) DrawPauseMark(center, Jpx(8));
            else if (entry.Slot != null) JDiamond(center + new Vector2(-row.Bounds.Width * .42f, 0), Jpx(3.5f), family);
            icons.Add(new(entry.Item, center, Jpx(44), Color.White * ((entry.Slot is { Unlocked: false } ? .4f : 1f) * presence)));
        }
        if (shelf.Limit > 0 && (jLibraryGrab >= 0 || JHover(JBeadViewport)))
        {
            int span = Math.Max(1, JBeadViewport.Height - 28);
            int y = JBeadViewport.Top + (int)(span * shelf.Scroll / (float)shelf.Limit);
            JBox(4, y, 2, 22, JJade * .85f);
        }
    }

    private static void DrawJiansuLibrary(JiansuLibrary shelf, JiansuSlot focus, JiansuSlot hovered, List<JiansuIcon> icons)
    {
        if (SoulJiansuPlacement.WideSky) { DrawJBeads(shelf, hovered, icons); return; }
        if (JCompact) DrawJCompactFilters(shelf);
        else DrawJWideFilters(shelf);
        int target = JiansuTargetSlot(editing);
        foreach (var row in shelf.Rows)
        {
            if (!VisibleJiansuRow(row.Bounds)) continue;
            DrawJLibraryRow(row, focus, hovered, icons, target);
        }
        if (JCompact)
            JText(jBody,$"在阵 {shelf.Hosted} · 待寄 {shelf.Backpack}",147,JBottom-34,JCompactSize*.86f,JMuted,.5f);
        else
            JText(jBody,$"在阵 {shelf.Hosted} 把 · 待寄宿 {shelf.Backpack} 把",60,JBottom-22,JAux,JPaper);
        if (shelf.Limit > 0 && (jLibraryGrab >= 0 || JHover(JLibraryTrack)))
        {
            var thumb = LibraryThumb(shelf);
            JBox(291,thumb.Y,6,thumb.Height,JJade*.82f);
        }
    }

    private static void DrawJWideFilters(JiansuLibrary shelf)
    {
        JVertical(jKai, "随身剑库", 26, 84, 22, 28, JInk);
        JBox(23, 204, 8, 8, JCinnabar);
        JText(jBody, $"暂停 {shelf.Paused}", 60, 90, JAux,
            JHover(JPausedFilter) || jiansuLibraryFilter == 3 ? JJade : shelf.Paused > 0 ? JPale : JPaper);
        if (jiansuLibraryFilter == 3) JActiveTab(83, 104);
        bool finding = JTyping || JQuery(SoulUIPages.Weapons).Length > 0;
        string findLabel = JFindLabel("查找 · Ctrl+F");
        const float findIcon = 282;
        JText(jBody, JFit(jBody, findLabel, JAux, 140), findIcon - 16, 90, JAux, finding || JHover(JLibraryFind) ? JJade : JPaper, 1);
        JRing(new(findIcon, 88), 5, finding ? JJade : JMuted, 16);
        JLine(findIcon + 4, 92, findIcon + 9, 97, finding ? JJade : JMuted, 1.5f);
        if (shelf.Rows.Length == 0)
            JText(jBody, finding ? "没有匹配项 · 右键清空查找" : "暂无可寄宿的剑", 60, 186, JRead, JPaper);
        int filter = jiansuLibraryFilter;
        for (int i = 0; i < JiansuLibraryFilters.Length; i++)
        {
            float x = JiansuLibraryFilters[i].X + 5;
            string label = JiansuLibraryFilterNames[i];
            JText(jBody, label, x, 121, JAux, JHover(JiansuLibraryFilters[i]) ? JJade : i == filter ? JInk : JPaper);
            if (i == filter) JActiveTab((int)(x + JMeasure(jBody, label, JAux) / 2), 136);
        }
        JText(jBody, jSortDamage ? "伤害↓" : "按族", JLibrarySort.Center.X, 121, JAux,
            JHover(JLibrarySort) ? JJade : jSortDamage ? JPale : JPaper, .5f);
        JLine(60, 146, 286, 146, JGold * .28f);

        foreach (var header in shelf.Headers)
        {
            if (header.Y < JiansuLibraryList.Top + 7 || header.Y > JiansuLibraryList.Bottom - 7) continue;
            JSection(header.Family.Length == 0 ? "其他" : header.Family,60,header.Y,226);
        }
    }

    private static void DrawJLibraryRow(JiansuLibraryRow row, JiansuSlot focus, JiansuSlot hovered,
        List<JiansuIcon> icons, int target)
    {
        var entry = row.Entry;
        var box = row.Bounds;
        int center = box.Center.Y;
        var slot = entry.Slot;
        bool paused = slot is { Unlocked:false };
        bool located = focus == null && entry.BackpackSlot == locatedBackpackSlot && ReferenceEquals(entry.Item,locatedBackpackSword);
        bool drawn = jiansuHostDrag?.InventorySlot == entry.BackpackSlot;
        bool lit = slot != null ? slot.Id == (focus ?? hovered)?.Id : drawn || located || focus == null && JHover(box);
        bool flash = jFlight is { Returning:true } f && ReferenceEquals(f.Item,entry.Item) && JFlightAge >= JFlightTime;
        if (lit || JHover(box))
        {
            Color wash = (paused ? JMuted : JJade)*(lit ? .135f : .067f);
            for (int i=0;i<12;i++)
            {
                int x0=box.X+i*box.Width/12;
                JBox(x0,box.Y+1,box.X+(i+1)*box.Width/12-x0,box.Height-2,wash*(1-i/13f));
            }
        }
        Color dot = paused ? JDim : JFamilyColor(entry.Family);
        Vector2 p = new(JCompact ? 14 : 66,center);
        if (!paused) JHalo(p,lit ? 28 : 16,dot*(lit ? .85f : .38f));
        if (slot != null) DrawStarBody(p, ShapeOf(slot), ShapeOf(slot) switch
            { JShape.Strike=>8, JShape.Grace=>3.5f, _=>5 }, dot,JNight,true);
        else JSolid(p,3,dot);
        int x = JCompact ? 72 : 119;
        float size = JCompact ? JCompactSize : 15;
        int width = JCompact ? slot == null ? 192 : 159 : 112;
        if (lit) JLine(x-68,center-14,x-68,center+14,JJade,JCompact ? 4 : 2);
        Vector2 icon = new(JLibraryIconX,center);
        if (flash) JHalo(icon,52,JInk*(1-JElapsed(jFlight.At+JFlightTime,.32f)));
        icons.Add(new(entry.Item,icon,JCompact ? 44 : 40,Color.White*(paused ? .30f : lit ? 1 : .86f), Paused: JCompact && paused));
        float nameSize = JCompact ? size : JMain;
        int nameWidth = JCompact ? width : 148;
        JText(jBody,JFit(jBody,entry.Item.Name,nameSize,nameWidth),x,jSortDamage ? center-nameSize*.62f : center,
            nameSize,paused ? JAsh : lit ? JJade : JInk);
        if (jSortDamage)
            JText(jBody,JCompact ? $"伤害 {entry.Item.damage}" : $"伤害 {entry.Item.damage} · 暴击 {entry.Item.crit}%",
                x,center+nameSize*.55f,JCompact ? size*.8f : JAux,JPaper);
        if (slot != null)
            JText(jBody,paused && !JCompact ? $"暂停 {slot.Number}" : slot.Number,286,center,
                JCompact ? size*.79f : JAux,paused ? JAsh : JJade,1);
        else if (jiansuHosting && JCanFill(editing,target,entry.Item))
            JDiamond(new(278,center),JCompact ? 7 : 4,JGold);
    }
}
