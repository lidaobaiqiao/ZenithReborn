using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 详情展示真实战斗读数、族阶位和旅程目标。
public partial class SoulUI
{

    private readonly record struct JDetailSpan(int Stats, int Ability, int Tracks, int Family, int Goal, int Linked);

    // 宽屏把属性抬进剑名下方的空白，再保证章节之间的最小间距；窄屏沿用原来的紧凑落点。
    private static JDetailSpan JOpenSpan()
    {
        if (JCompact)
            return new(JTop + (JTallDetail ? 294 : 294), JTop + (JTallDetail ? 406 : 350), JTop + (JTallDetail ? 610 : 440),
                JTop + (JTallDetail ? 828 : 573), JTop + (JTallDetail ? 1040 : 665), JTop + (JTallDetail ? 687 : 490));
        int stats = JTop + 224;
        int ability = stats + 88, tracks = ability + 148, family = tracks + 176, goal = family + 108;
        int overflow = goal + 128 - (JReturnButton.Y - 12);
        if (overflow < 0)
        {
            int room = -overflow, step = room / 4;
            ability += step;
            tracks += step * 2;
            family += step * 3;
            goal += room;
        }
        else if (overflow > 0)
        {
            // 从下往上收回，属性标签和专属能力标题不能再叠到一起。
            int[] floor = [72, 128, 172, 96];
            int[] gap = [ability - stats, tracks - ability, family - tracks, goal - family];
            for (int i = 3; i >= 0 && overflow > 0; i--)
            {
                int cut = Math.Min(overflow, Math.Max(0, gap[i] - floor[i]));
                if (cut == 0) continue;
                overflow -= cut;
                if (i <= 0) ability -= cut;
                if (i <= 1) tracks -= cut;
                if (i <= 2) family -= cut;
                goal -= cut;
            }
        }
        return new(stats, ability, tracks, family, goal, tracks + 50);
    }

    private static int JLinkedY => JOpenSpan().Linked;
    private static Rectangle JFamilyButton => JTallDetail ? new(JRight+22,JTop+791,336,177)
        : JCompact ? new(JRight + 22, JTop + 556, 336, 92)
        : new(JCodexX, JOpenSpan().Family, 336, Math.Max(96, JOpenSpan().Goal - JOpenSpan().Family - 8));
    private static Rectangle JObjectiveButton => JTallDetail ? new(JRight+22,JTop+989,336,249)
        : JCompact ? new(JRight + 22, JTop + 655, 336, 92)
        : new(JCodexX, JOpenSpan().Goal, 336, Math.Max(80, JReturnButton.Y - JOpenSpan().Goal - 8));
    private static Rectangle JInspectWeapon => SoulJiansuPlacement.WideSky
        ? new(JCodexX - 10, JTop + 16, 108, 108)
        : new(JCodexX, JTop + 137, 92, 34);
    private static Vector2 LinkedSwordCenter(int index) => new(JCodexX + 21 + index * 52, JLinkedY);
    private static Rectangle JCodexClose => new(JCodexX + 300, JTop + 16, 32, 32);

    private static JiansuSlot[] LinkedSwords(JiansuSlot focus, JiansuLink[] tracks) =>
        tracks.Where(track => !track.Sequence && (track.A.Id == focus.Id || track.B.Id == focus.Id))
            .Select(track => track.A.Id == focus.Id ? track.B : track.A).ToArray();

    private static bool HandleJiansuDetail(SoulItem soul, Player player, Point pointer)
    {
        bool wide = SoulJiansuPlacement.WideSky;
        if (wide && jCodex == null && !JCodexFading) return false;
        bool veil = wide && (jCodex != null || JCodexFading) && JCodexVeil.Contains(pointer);
        if (wide && jCodex != null && JCodexClose.Contains(pointer))
        {
            jCodex = null;
            return true;
        }
        if (wide && !JCodexActionsLive) return veil;
        bool goal = JObjectiveButton.Contains(pointer) && JCodexShowsGoal(soul);
        if (goal && jCompare != null) return true;
        if (goal && JiansuSlots(soul).Length > 0)
        {
            SelectPage(SoulUIPages.Memories);
            SelectMemoryGroup(0);
            growthScroll = 0;
            return true;
        }
        bool returning = JReturnButton.Contains(pointer);
        if (!veil && !returning && !JFamilyButton.Contains(pointer) && !JInspectWeapon.Contains(pointer) && (pointer.X < JCodexX || Math.Abs(pointer.Y - JLinkedY) > 21)) return false;
        var seats = SoulJiansuLayout.Read(soul);
        var stars = ProjectJiansuSlots(soul, seats, false);
        var focus = wide ? jDetail?.Star : FocusJiansuSlot(stars);
        if (focus == null) return veil;
        if (wide && (jCodex == null || !ReferenceEquals(focus.Item, jCodex.Item) || focus.Id != jCodex.Slot)) return veil;
        bool overIcon = wide && Vector2.DistanceSquared(pointer.ToVector2(), new Vector2(JCodexX + 44, JTop + 70)) <= 54f * 54f;
        if (overIcon && WeaponCatalogue.TryGet(focus.Item.type, out _))
        {
            OpenWeaponCatalogue(focus.Item.type);
            return true;
        }
        if (JFamilyListed(soul, focus) && JFamilyButton.Contains(pointer))
        {
            OpenWeaponCatalogue(focus.Item.type);
            catalogueFamily = JPrimaryFamily(focus.Item.type);
            return true;
        }
        if (focus.Id < 0)
        {
            int empty = JiansuTargetSlot(soul);
            if (JReturnButton.Contains(pointer) && empty >= 0 && JEmptySlot(soul, empty) && jCodex.Bag >= 0)
                QuickMoveJiansuSword(soul, player, new JiansuLibraryEntry(focus.Item, focus.Family, null, jCodex.Bag));
            return true;
        }
        if (!wide && JInspectWeapon.Contains(pointer) && WeaponCatalogue.TryGet(focus.Item.type, out _))
        {
            OpenWeaponCatalogue(focus.Item.type);
            return true;
        }
        if (returning)
        {
            ReturnJiansuSword(soul, player, focus);
            return true;
        }

        var linked = LinkedSwords(focus, JiansuLinks(stars, SoulJiansuTracks.Read(soul, seats)));
        for (int i = 0; i < Math.Min(6, linked.Length); i++)
        {
            if (Vector2.DistanceSquared(pointer.ToVector2(), LinkedSwordCenter(i)) > 21 * 21) continue;
            FocusJiansuStar(soul, linked[i].Id);
            return true;
        }
        return veil;
    }

    private static Rectangle JCodexVeil => new(JCodexX - 28, JTop, Math.Max(1, JWidth - (JCodexX - 28)), Math.Max(1, JBottom - JTop));

    private static bool JFamilyListed(SoulItem soul, JiansuSlot focus) =>
        focus != null && focus.Family.Length > 0 && ReadJGrowth(soul, focus.Family).Family.Length > 0;

    private static bool JCodexShowsGoal(SoulItem soul) =>
        !SoulJiansuPlacement.WideSky || (jCodex is { Slot: >= 0 } && !Available(soul, jCodex.Slot));

    // 悬停关联剑点亮相连星，悬停族阶位点亮同族。拖动时不挡天幕。
    private static void TickJCodexGlow(SoulItem soul, Player player, JiansuLink[] tracks)
    {
        jCodexGlow = 0;
        if (!SoulJiansuPlacement.WideSky || jCodex == null || !JIdle || jiansuHostDrag != null || jiansuDrag is { Moving: true }) return;
        var focus = JCodexStar(soul, player);
        if (focus == null) return;
        if (JFamilyListed(soul, focus) && JFamilyButton.Contains(jPointer)) { jCodexGlow = 2; return; }
        if (focus.Id < 0) return;
        var linked = LinkedSwords(focus, tracks);
        for (int i = 0; i < Math.Min(6, linked.Length); i++)
            if (Vector2.DistanceSquared(jPointer.ToVector2(), LinkedSwordCenter(i)) <= 21f * 21f) { jCodexGlow = 1; return; }
    }

    private static void DrawCodexVeil(float alpha)
    {
        int x = JCodexX, fade = 96, top = JTop, height = Math.Max(1, JBottom - JTop);
        for (int band = 0; band < 24; band++)
            JBox(x - fade + band * 4, top, 4, height, JNight * ((band + 1) / 28f) * alpha);
        JBox(x, top, Math.Max(1, JWidth - x), height, JNight * (24f / 28f) * alpha);
    }

    private static void DrawJiansuDetail(SoulItem soul, Player player, JiansuSlot focus, JiansuLink[] tracks, int speedPercent, List<JiansuIcon> icons, float opacity, bool paintVeil = true)
    {
        var drop = jiansuHostDrag?.Drop;
        var original = soul;
        if (drop?.Preview is { } preview)
        {
            var seats = SoulJiansuLayout.Read(preview);
            var projected = ProjectJiansuSlots(preview, seats, false);
            var formation = SoulJiansuTracks.Read(preview, seats);
            focus = projected.FirstOrDefault(star => star.Id == drop.Slot);
            tracks = JiansuLinks(projected, formation);
            speedPercent = formation.SpeedPercent;
            soul = preview;
        }
        if (focus == null) return;
        bool comparing = drop?.Preview != null;
        int x = JCodexX;
        if (SoulJiansuPlacement.WideSky && paintVeil) DrawCodexVeil(1);
        const int w = 336;
        Item weapon = focus.Item;
        jOpacity = opacity * (SoulJiansuPlacement.WideSky ? JWideAlpha(0f, .10f) : JSectionAlpha(.28f));
        Color family = focus.Unlocked ? JFamilyColor(focus.Family) : JMuted;
        Vector2 icon = new(x + 44, JTop + 70);
        bool overIcon = SoulJiansuPlacement.WideSky && JCodexActionsLive &&
            Vector2.DistanceSquared(jPointer.ToVector2(), icon) <= 54f * 54f;
        JRing(icon, 54, (overIcon ? JJade : family) * (overIcon ? .7f : .16f), 56);
        JRing(icon, 46, family * .42f, 56);
        icons.Add(new(weapon, icon, 74, Color.White*jOpacity));
        if (comparing)
            JText(jKai, drop.Exchange ? "交换预览" : "寄宿预览", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, JCompact ? 22 : JAux, JJade, .5f);
        else if (!SoulJiansuPlacement.WideSky && WeaponCatalogue.TryGet(weapon.type, out _))
            JText(jKai, JCompact ? "图鉴" : "查看图鉴", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, JCompact ? 22 : JAux, JHover(JInspectWeapon) ? JJade : JPale, .5f);
        if (!JCompact)
        {
            DrawJiansuOpenDetail(soul, original, player, focus, tracks, speedPercent, icons, opacity, comparing, drop, x, w, weapon);
            return;
        }
        int length = Math.Clamp(weapon.Name.EnumerateRunes().Count(), 1, JNameLimit);
        const float size = 30, step = 36;
        int column = (length-1)/JNameRows, rows = (length-1)%JNameRows+1;
        DrawJName(weapon.Name, x + 130, JTop + 20, size, step);
        float numbersAt = .33f + length*.05f;
        jOpacity = opacity * JSectionAlpha(numbersAt-.05f);
        JSeal(x + 118 + column*36, JTop + 36 + (int)(step * rows), "剑宿", 24);
        string familyNames = WeaponFamilyTags.Of(weapon.type);
        if (familyNames.Length > 0)
            JVertical(jKai, familyNames, x + 176 + column*36, JTop + 24, JTallDetail ? 26 : 14, Math.Min(JTallDetail ? 32 : 19, 215f / familyNames.Length), JMuted);
        string order = focus.Ordinal < 10 ? "一二三四五六七八九十"[focus.Ordinal].ToString() :
            (focus.Ordinal + 1).ToString(CultureInfo.InvariantCulture);
        JVertical(jKai, $"{focus.RoleName}其{order}", x + (JTallDetail ? 212 : 198) + column*36, JTop + 24, JTallDetail ? 26 : 14, JTallDetail ? 32 : 19, JMuted);

        int current = comparing || JPreviewMove ? SoulJiansuTracks.Read(original).SpeedPercent : speedPercent;
        string benefit = current != speedPercent ? $"剑魂攻速 +{current}% → +{speedPercent}%" :
            $"同族星轨 {tracks.Count(t => !t.Sequence)} 条 · 剑魂攻速 +{speedPercent}%";
        JText(jBody,benefit,x+w*.5f,JTop+234,JTallDetail ? 22 : 17,
            speedPercent < current ? new Color(242,151,120) : JJade,.5f);
        JLine(x, JTop + 262, x + w, JTop + 262, JGold * .22f);
        float[] numbers = [soul.BladeDamage(player, weapon),player.GetWeaponCrit(weapon),player.GetWeaponKnockback(weapon)];
        string[] stats = ["伤害", "暴击", "击退"];
        for (int i = 0; i < stats.Length; i++)
        {
            float cx = x + (i + .5f) * (w / 3f);
            float p = JSectionAlpha(numbersAt + i*.045f);
            jOpacity = opacity*p;
            string value = (numbers[i]*p).ToString(i==0 ? "0" : i==1 ? "0.#" : "0.##",CultureInfo.InvariantCulture);
            JText(jBody, value + (i==1 ? "%" : ""), cx, JTop + 294, 30, JInk, .5f);
            JText(jKai, stats[i], cx, JTop + (JTallDetail ? 341 : 320), JTallDetail ? 27 : 12, JTallDetail ? JMuted : JDim, .5f);
        }

        jOpacity = opacity*JSectionAlpha(numbersAt+.18f);
        JSection(comparing ? "松手后" : "在阵中", x, JTop + (JTallDetail ? 406 : 350), w);
        JText(jBody, $"{focus.RoleName} · {focus.Number}", x, JTop + (JTallDetail ? 459 : 380), JTallDetail ? 30 : 14, JInk);
        string roleDescription = !focus.Unlocked ? "剑位已暂停，原剑保留，可取回。" :
            focus.Role == JiansuRole.Support ? "支援位提供武器特性。" : "此剑使用自己的攻击与伤害。";
        if (focus.Unlocked)
        {
            int type = weapon.type;
            string skill = PrehardOreTypes.All.FirstOrDefault(t=>t.Type==type).Title
                ?? EarlySwordRules.ForItem(type).Name
                ?? CavernSwordRules.All.FirstOrDefault(t=>t.Type==type).Name
                ?? MainlineSwordRules.All.FirstOrDefault(t=>t.Type==type).Name;
            if (!string.IsNullOrEmpty(skill)) roleDescription = $"专属能力 · {skill}";
            else if (focus.Role != JiansuRole.Support) roleDescription = WeaponFamilies.Description(type);
        }
        if (JTallDetail) DrawJiansuObjective(roleDescription.TrimEnd('。'),x,JTop+509,w,26,37,2);
        else JText(jKai, JFit(jKai,roleDescription,13,w), x, JTop + 406, 13, JMuted);

        jOpacity = opacity*JSectionAlpha(numbersAt+.24f);
        var linked = LinkedSwords(focus, tracks);
        JSection(JPreviewMove || comparing ? "成轨预览" : "成轨", x, JTop + (JTallDetail ? 610 : 440), w, linked.Length.ToString(CultureInfo.InvariantCulture));
        for (int i = 0; i < Math.Min(6, linked.Length); i++)
        {
            Vector2 center = LinkedSwordCenter(i);
            bool over = JIdle && Vector2.DistanceSquared(jPointer.ToVector2(), center) <= 21 * 21;
            JRing(center, 21, over ? JJade : family * .45f, 32);
            icons.Add(new(linked[i].Item, center, 32, Color.White*jOpacity));
        }
        string trackEffect = !focus.Unlocked ? "暂停位不参与成轨" :
            $"非支援成轨位 +{SoulJiansuTracks.PercentPerMain}% 攻速 · 最多 +{SoulJiansuTracks.MaxSpeedPercent}%";
        if (JTallDetail) DrawJiansuObjective(trackEffect,x,JTop+738,w,26,35,2);
        else JText(jBody, trackEffect, x, JTop + 520, 13, JMuted);

        jOpacity = opacity*JSectionAlpha(numbersAt+.30f);
        JSection("族阶位", x, JFamilyButton.Y + (JTallDetail ? 37 : 17), w, !comparing && focus.Family.Length > 0
            ? JHover(JFamilyButton) ? "查看同族武器" : "同族图鉴" : "");
        var growth = JiansuGrowth(soul, focus.Family);
        if (comparing && focus.Family.Length > 0)
        {
            int before = JTier(original,focus.Family), after = JTier(soul,focus.Family);
            if (before != after)
                JText(jBody,$"{before} → {after} 阶",x+w,JFamilyButton.Y+(JTallDetail ? 37 : 17),
                    JTallDetail ? 25 : 15,after > before ? JJade : JPale,1);
        }
        JBox(x, JFamilyButton.Y + (JTallDetail ? 76 : 47), w, 2, JDim * .25f);
        if (growth.Progress > 0)
        {
            int fill = (int)(w * growth.Progress);
            JBox(x, JFamilyButton.Y + (JTallDetail ? 75 : 46), fill, 4, family * .9f);
            JDiamond(new(x + fill, JFamilyButton.Y + (JTallDetail ? 77 : 48)), 4, family);
        }
        if (JTallDetail) DrawJiansuObjective(growth.Label,x,JTop+912,w,25,34,3);
        else JText(jBody, growth.Label, x, JTop + 627, 12.5f, JMuted);

        jOpacity = opacity*JSectionAlpha(numbersAt+.36f);
        if (comparing && drop.Exchange)
        {
            DrawJComparison(player, original, original.ItemAt(drop.Slot), weapon, x, icons);
            JText(jKai,"松手确认 · 右键取消",x+w*.5f,JReturnButton.Center.Y,JTallDetail ? 27 : 14,JJade,.5f);
            return;
        }
        if (comparing)
        {
            JSection("武器面板对比", x, JTop + (JTallDetail ? 1040 : 665), w);
            JText(jBody, $"移入{SlotName(drop.Slot)}", x, JTop + (JTallDetail ? 1090 : 696), JTallDetail ? 28 : 14, JInk);
            JText(jBody, $"伤害 {weapon.damage} · 暴击 {weapon.crit}%", x, JTop + (JTallDetail ? 1140 : 722), JTallDetail ? 26 : 14, JInk);
            JText(jKai, $"主攻 {soul.Active.Count()} 把 · 支援容量 {soul.SupportCapacity} 格", x, JTop + (JTallDetail ? 1190 : 750), JTallDetail ? 22 : 13, JMuted);
            JText(jKai, "松手确认 · 右键取消", x + w * .5f, JReturnButton.Center.Y, JTallDetail ? 27 : 14, JJade, .5f);
            return;
        }

        if (jCompare == null)
        {
            JSection(focus.Unlocked ? "下一目标" : "如何重新启用", x, JTop + (JTallDetail ? 1040 : 665), w, JHover(JObjectiveButton) ? "查看成长记忆" : "");
            JBox(x, JTop + (JTallDetail ? 1070 : 686), 3, JTallDetail ? 90 : 46, JCinnabar);
            string objective = focus.Unlocked ? SoulProgress.Next(soul) :
                string.Join(" · ", SoulProgress.SlotHint(soul, focus.Id).Split('\n').Skip(1).Take(2));
            if (JTallDetail) DrawJiansuObjective(objective,x+16,JTop+1091,w-16,28,42,3);
            else DrawJiansuObjective(objective, x + 16, JTop + 698, w - 16);
        }
        int by = JReturnButton.Y;
        Vector2[] border =
        [
            new(x+8,by),new(x+w-8,by),new(x+w,by+8),new(x+w,by+34),new(x+w-8,by+42),
            new(x+8,by+42),new(x,by+34),new(x,by+8),
        ];
        Color edge = JHover(JReturnButton) ? JJade : JGold * .6f;
        for (int i = 0; i < border.Length; i++) JLine(border[i], border[(i + 1) % border.Length], edge);
        JText(jKai, "取回剑库", x + w * .5f, by + 22, JCompact ? JCompactSize : 14, JInk, .5f);
    }

    private static void DrawJiansuOpenDetail(SoulItem soul, SoulItem original, Player player, JiansuSlot focus,
        JiansuLink[] tracks, int speedPercent, List<JiansuIcon> icons, float opacity, bool comparing, JiansuDrop drop,
        int x, int w, Item weapon)
    {
        var span = JOpenSpan();
        int hostHintY = span.Ability + 140;
        int length = Math.Clamp(weapon.Name.EnumerateRunes().Count(), 1, JNameLimit);
        const float size = JArt, step = 38;
        int column = (length - 1) / JNameRows, rows = (length - 1) % JNameRows + 1;
        if (SoulJiansuPlacement.WideSky) jOpacity = opacity * JWideAlpha(.03f, .18f);
        DrawJName(weapon.Name, x + 128, JTop + 16, size, step);
        JSeal(x + 116 + column * 40, JTop + 28 + (int)(step * rows), "剑宿", 24);
        string familyNames = WeaponFamilyTags.Of(weapon.type);
        float side = JRead;
        if (familyNames.Length > 0)
            JVertical(jKai, familyNames, x + 176 + column * 40, JTop + 22, side, Math.Min(24, 180f / familyNames.Length), JGold);
        string order = focus.Ordinal < 10 ? "一二三四五六七八九十"[focus.Ordinal].ToString() :
            (focus.Ordinal + 1).ToString(CultureInfo.InvariantCulture);
        JVertical(jKai, focus.Id < 0 ? "待寄宿" : $"{focus.RoleName}其{order}", x + 214 + column * 40, JTop + 22, side, 24, JPaper);

        jOpacity = opacity * (SoulJiansuPlacement.WideSky ? JWideAlpha(.04f, .18f) : JSectionAlpha(.4f));
        float[] numbers = [soul.BladeDamage(player, weapon), player.GetWeaponCrit(weapon), player.GetWeaponKnockback(weapon)];
        string[] stats = ["伤害", "暴击", "击退"];
        for (int i = 0; i < stats.Length; i++)
        {
            float cx = x + (i + .5f) * (w / 3f);
            string value = numbers[i].ToString(i == 0 ? "0" : i == 1 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
            JText(jBody, value + (i == 1 ? "%" : ""), cx, span.Stats, JCore, JInk, .5f);
            JText(jBody, stats[i], cx, span.Stats + 40, JAux, JPaper, .5f);
        }

        jOpacity = opacity * (SoulJiansuPlacement.WideSky ? JWideAlpha(.10f, .24f) : JSectionAlpha(.48f));
        var ability = ReadJAbility(weapon.type);
        if (!focus.Unlocked)
            ability = new("暂停", "剑位已暂停，原剑保留，可以取回背包。");
        else if (ability.Name.Length == 0 && ability.Detail.Length == 0)
            ability = new(focus.Role == JiansuRole.Support ? "支援" : "寄宿", focus.Role == JiansuRole.Support ? "支援位提供武器特性。" : "此剑使用自己的攻击与伤害。");
        string abilityTitle = ability.Name.Length == 0 ? "基础攻击" : ability.Name;
        if (SoulJiansuPlacement.WideSky)
        {
            var abilityRect = new Rectangle(x, span.Ability, w, Math.Max(40, span.Tracks - span.Ability - 8));
            string body = JHover(abilityRect) && ability.Full.Length > ability.Detail.Length ? ability.Full : ability.Detail;
            JSection(abilityTitle, x, span.Ability, w);
            int abilityLines = DrawJiansuObjective(body, x, span.Ability + 34, w, JRead, 26, JHover(abilityRect) ? 4 : 3);
            hostHintY = span.Ability + 34 + abilityLines * 26 + 22;
        }
        else
        {
            JSection("专属能力", x, span.Ability, w);
            JText(jBody, abilityTitle, x, span.Ability + 30, JMain, JInk);
            DrawJiansuObjective(ability.Detail, x, span.Ability + 58, w, JRead, 26, 3);
        }

        jOpacity = opacity * (SoulJiansuPlacement.WideSky ? JWideAlpha(.10f, .24f) : JSectionAlpha(.56f));
        var linked = LinkedSwords(focus, tracks);
        int current = comparing || JPreviewMove ? SoulJiansuTracks.Read(original).SpeedPercent : speedPercent;
        string benefit = current != speedPercent ? $"全阵攻速 +{current}% → +{speedPercent}%" : $"全阵攻速 +{speedPercent}%";
        Color benefitColor = speedPercent < current ? new Color(242, 151, 120) : JJade;
        bool showTracks = !SoulJiansuPlacement.WideSky || comparing || focus.Id >= 0;
        if (showTracks)
        {
            string trackNote = !focus.Unlocked ? "暂停" : $"直连 {linked.Length} 把";
            JSection(JPreviewMove || comparing ? "成轨预览" : "星轨共鸣", x, span.Tracks, w, "", trackNote, JPaper);
            if (focus.Unlocked && linked.Length > 0)
                for (int i = 0; i < Math.Min(6, linked.Length); i++)
                {
                    Vector2 center = LinkedSwordCenter(i);
                    bool over = JIdle && JCodexActionsLive && Vector2.DistanceSquared(jPointer.ToVector2(), center) <= 21 * 21;
                    JRing(center, 21, over ? JJade : JFamilyColor(focus.Family) * .45f, 32);
                    icons.Add(new(linked[i].Item, center, 34, Color.White * jOpacity));
                }
            if (!focus.Unlocked)
                JText(jBody, "暂停位不参与成轨。", x, span.Tracks + 96, JRead, JPaper);
            else if (focus.Id >= 0)
            {
                var rule = new Rectangle(x, span.Tracks + 82, w, 34);
                JText(jBody, benefit, x, span.Tracks + 96, JMain, benefitColor);
                if (JHover(rule))
                    DrawJiansuObjective($"每个成轨的非支援剑位提供{SoulJiansuTracks.PercentPerMain}%攻速，最多提升{SoulJiansuTracks.MaxSpeedPercent}%。",
                        x, span.Tracks + 124, w, JRead, 24, 2);
            }
        }

        jOpacity = opacity * (SoulJiansuPlacement.WideSky ? JWideAlpha(.10f, .24f) : JSectionAlpha(.64f));
        var growth = ReadJGrowth(soul, focus.Family);
        bool showFamily = focus.Family.Length > 0 && growth.Family.Length > 0;
        if (!showFamily && !SoulJiansuPlacement.WideSky) growth = new("阶位", "", "这把剑不计入族阶", "", 0);
        if (showFamily || !SoulJiansuPlacement.WideSky)
        {
        string glance = !comparing && JFamilyListed(soul, focus) && JHover(JFamilyButton) ? "查看同族武器" : "";
        string stage = growth.Stage;
        Color stageTint = default;
        if (comparing && focus.Family.Length > 0)
        {
            int before = JTier(original, focus.Family), after = JTier(soul, focus.Family);
            if (before != after)
            {
                stage = $"{before} → {after} 阶";
                stageTint = after > before ? JJade : JPale;
            }
        }
        JSection(growth.Family, x, span.Family, w, glance, stage, stageTint);
        int bar = span.Family + 32;
        JBox(x, bar, w, 3, JAsh * .28f);
        if (growth.Progress > 0)
        {
            int fill = (int)(w * Math.Clamp(growth.Progress, 0, 1));
            JBox(x, bar - 1, Math.Max(fill, 2), 5, JFamilyColor(focus.Family) * .92f);
            JDiamond(new(x + fill, bar + 1), 4.5f, JFamilyColor(focus.Family));
        }
        if (growth.Count.Length > 0)
            JText(jBody, growth.Count, x, span.Family + 48, JRead, JInk);
        if (growth.Next.Length > 0)
            JText(jBody, JFit(jBody, growth.Next, JRead, w), x, span.Family + 76, JRead, JJade);
        hostHintY = span.Family + 112;
        }

        jOpacity = opacity * (SoulJiansuPlacement.WideSky ? JWideAlpha(.16f, .28f) : JSectionAlpha(.72f));
        if (comparing && drop.Exchange)
        {
            JSection("交换对比", x, span.Goal, w);
            DrawJComparison(player, original, original.ItemAt(drop.Slot), weapon, x, icons, span.Goal + 32, w);
            DrawJReturnPlate(x, w, "松手确认 · 右键取消", JJade);
            return;
        }
        if (comparing)
        {
            JSection("寄宿预览", x, span.Goal, w);
            JText(jBody, $"移入{SlotName(drop.Slot)}", x, span.Goal + 32, JMain, JInk);
            JText(jBody, $"伤害 {weapon.damage} · 暴击 {weapon.crit}%", x, span.Goal + 62, JRead, JPaper);
            JText(jBody, $"主攻 {soul.Active.Count()} 把 · 支援容量 {soul.SupportCapacity} 格", x, span.Goal + 90, JAux, JAsh);
            DrawJReturnPlate(x, w, "松手确认 · 右键取消", JJade);
            return;
        }

        if (jCompare == null && !(SoulJiansuPlacement.WideSky && focus.Unlocked))
        {
            JSection(focus.Unlocked ? "下一目标" : "如何重新启用", x, span.Goal, w, JHover(JObjectiveButton) ? "查看成长记忆" : "");
            string objective = focus.Unlocked ? SoulProgress.Next(soul) :
                string.Join(" · ", SoulProgress.SlotHint(soul, focus.Id).Split('\n').Skip(1).Take(2));
            int lines = DrawJiansuObjective(objective, x + 16, span.Goal + 30, w - 16, JRead, 28, 3);
            JBox(x, span.Goal + 28, 3, Math.Max(18, (lines - 1) * 28 + 16), JCinnabar);
        }
        if (SoulJiansuPlacement.WideSky)
        {
            Vector2 close = JCodexClose.Center.ToVector2();
            JLine(close - new Vector2(6, 6), close + new Vector2(6, 6), JHover(JCodexClose) ? JCinnabar : JPaper);
            JLine(close - new Vector2(6, -6), close + new Vector2(6, -6), JHover(JCodexClose) ? JCinnabar : JPaper);
        }
        if (SoulJiansuPlacement.WideSky && focus.Id < 0)
        {
            int empty = JiansuTargetSlot(soul);
            if (empty >= 0 && JEmptySlot(soul, empty))
                DrawJReturnPlate(x, w, $"寄宿至{SlotName(empty)}", JInk);
            else
            {
                jOpacity = opacity * JWideAlpha(.10f, .24f);
                JText(jBody, "拖至天幕寄宿", x, hostHintY, JRead, JPaper * .85f);
            }
        }
        else DrawJReturnPlate(x, w, "取回剑库", JInk);
    }

    private static void DrawJReturnPlate(int x, int w, string label, Color ink)
    {
        int by = JReturnButton.Y;
        Vector2[] border =
        [
            new(x+8,by),new(x+w-8,by),new(x+w,by+8),new(x+w,by+34),new(x+w-8,by+42),
            new(x+8,by+42),new(x,by+34),new(x,by+8),
        ];
        Color edge = JHover(JReturnButton) ? JJade : JGold * .75f;
        for (int i = 0; i < border.Length; i++) JLine(border[i], border[(i + 1) % border.Length], edge, 1.5f);
        JText(jBody, label, x + w * .5f, by + 22, JRead, ink, .5f);
    }

    private readonly record struct JAbility(string Name, string Detail, string Full = "");
    private readonly record struct JGrowth(string Family, string Stage, string Count, string Next, float Progress);

    private static JAbility ReadJAbility(int type)
    {
        var early = EarlySwordRules.ForItem(type);
        if (early.Type == type && !string.IsNullOrEmpty(early.Name))
            return new(early.Name, JBrief(early.Action), early.Action);
        foreach (var rule in CavernSwordRules.All)
            if (rule.Type == type) return new(rule.Name, JBrief(rule.Description), rule.Description);
        foreach (var rule in MainlineSwordRules.All)
            if (rule.Type == type) return new(rule.Name, JBrief(rule.Description), rule.Description);
        int ore = PrehardOreTypes.Index(type);
        if (ore >= 0)
        {
            var trait = PrehardOreTypes.All[ore];
            return new(trait.Title, JBrief(trait.Description), trait.Description);
        }
        int hard = HardOreTypes.Index(type);
        if (hard >= 0) return SplitAbility(HardOreTypes.Description(type));
        string familyText = WeaponFamilies.Description(type);
        return new("", JBrief(familyText), familyText);
    }

    private static JAbility SplitAbility(string text)
    {
        int cut = text.IndexOf('：');
        if (cut is > 0 and <= 8) return new(text[..cut], JBrief(text[(cut + 1)..]), text);
        return new("", JBrief(text), text);
    }

    private static string JBrief(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        int end = text.IndexOf('。');
        if (end < 0) end = text.IndexOf('；');
        return end is >= 8 and <= 56 ? text[..(end + 1)] : text;
    }

    private static JGrowth ReadJGrowth(SoulItem soul, string family)
    {
        if (family is "矿石族" or "木质族")
        {
            var state = family == "矿石族" ? BondSnapshot.Ore(soul) : BondSnapshot.Wood(soul);
            string next = state.IsMax ? "已满阶" : $"再寄宿 {state.Thresholds[state.Tier] - state.Count} 种进入下一阶";
            return new(family, state.StageLine, $"已寄宿 {state.Count} / {state.MaxCount} 种", next, state.Count / (float)Math.Max(1, state.MaxCount));
        }
        if (family == "飞刃族")
        {
            int stage = FlyingBladeFamily.Stage(soul), count = FlyingBladeFamily.Count(soul);
            int max = FlyingBladeFamily.Stages[^1];
            bool full = stage >= FlyingBladeFamily.Stages.Length;
            string next = full ? "已满阶" : $"再寄宿 {FlyingBladeFamily.Stages[stage] - count} 把进入下一阶";
            string rank = full ? "满阶" : stage <= 0 ? "未入阶" : $"第{"一二三四五六"[stage - 1]}阶";
            return new(family, rank, $"已寄宿 {count} / {max} 把", next, Math.Clamp(count / (float)Math.Max(1, max), 0, 1));
        }
        if (family == "剑灵")
        {
            var growth = LivingArmamentProgression.For(soul);
            int next = LivingArmamentProgression.NextThreshold(growth.Tier);
            return new(family, LivingArmamentProgression.StageNames[growth.Tier], $"已寄宿 {growth.Count} 种",
                next == 0 ? "五档均已激活" : $"再集齐 {next} 种进入下一档", growth.Tier / 5f);
        }
        if (family == "神圣天堂族")
        {
            bool active = HolyHeavenFamily.Enabled(soul);
            return new(family, active ? "已启用" : "未启用", "", active ? "族效果已经生效" : "寄宿成员后启用", active ? 1 : 0);
        }
        return new("", "", "", "", 0);
    }

    private static int JTier(SoulItem soul,string family) => family switch
    {
        "矿石族" => BondSnapshot.Ore(soul).Tier,
        "木质族" => BondSnapshot.Wood(soul).Tier,
        "飞刃族" => FlyingBladeFamily.Stage(soul),
        "剑灵" => LivingArmamentProgression.For(soul).Tier,
        _ => 0
    };

    private static (string Label, float Progress) JiansuGrowth(SoulItem soul, string family)
    {
        if (family is "矿石族" or "木质族")
        {
            var state = family == "矿石族" ? BondSnapshot.Ore(soul) : BondSnapshot.Wood(soul);
            string goal = state.IsMax ? "" : $" · 再寄宿 {state.Thresholds[state.Tier] - state.Count} 种晋入下一阶";
            return ($"{family} · {state.StageLine}{goal}", state.Count / (float)state.MaxCount);
        }
        if (family == "飞刃族")
        {
            int stage = FlyingBladeFamily.Stage(soul), count = FlyingBladeFamily.Count(soul);
            int max = FlyingBladeFamily.Stages[^1];
            string goal = stage < FlyingBladeFamily.Stages.Length ? $" · 再寄宿 {FlyingBladeFamily.Stages[stage]-count} 把进阶" : " · 满阶";
            return ($"{family} · 第 {stage} 阶　{count}/{max}{goal}", Math.Clamp(count / (float)max, 0, 1));
        }
        if (family == "剑灵")
        {
            var growth = LivingArmamentProgression.For(soul);
            return ($"{family} · {LivingArmamentProgression.StageNames[growth.Tier]}", growth.Tier / 5f);
        }
        if (family == "神圣天堂族")
        {
            bool active = HolyHeavenFamily.Enabled(soul);
            return (active ? "神圣天堂族 · 已启用" : "神圣天堂族 · 未启用", active ? 1 : 0);
        }
        return ("", 0);
    }

    private static void JSection(string title, int x, int y, int width, string extra = "", string right = "", Color rightTint = default)
    {
        bool open = !JCompact && !JTallDetail;
        float size = JTallDetail ? 27 : JCompact ? 12.5f : JChapter;
        SoulInkFont font = open ? jBody : jKai;
        JText(font, title, x, y, size, JTallDetail ? JPale : open ? JGold : JDim);
        float start = x + JMeasure(font, title, size) + 14;
        if (extra.Length > 0)
        {
            JText(jBody, extra, start, y, size, open ? JJade : JMuted);
            start += JMeasure(jBody, extra, size) + 14;
        }
        float end = x + width;
        if (right.Length > 0)
        {
            JText(jBody, right, end, y, size, rightTint.A == 0 ? JInk : rightTint, 1);
            end -= JMeasure(jBody, right, size) + 12;
        }
        if (start < end) JLine(start, y - 1, end, y - 1, JGold * (open ? .34f : .20f));
    }

    private static int DrawJiansuObjective(string description, int x, int y, int width, float size = 14, int lineHeight = 22, int rows = 3)
    {
        string line = "";
        int row = 0;
        foreach (var rune in description.EnumerateRunes())
        {
            if (rune.ToString() == "\n")
            {
                JText(jBody, line, x, y + row * lineHeight, size, JPaper);
                line = "";
                if (++row >= rows) return row;
                continue;
            }
            string next = line + rune;
            if (line.Length > 0 && JMeasure(jBody, next, size) > width)
            {
                JText(jBody, row == rows - 1 ? JFit(jBody, next, size, width) : line, x, y + row * lineHeight, size, JPaper);
                if (++row >= rows) return row;
                line = rune.ToString();
            }
            else line = next;
        }
        if (line.Length > 0)
            JText(jBody, line, x, y + row * lineHeight, size, JPaper);
        return Math.Max(1, row + (line.Length > 0 ? 1 : 0));
    }

    private static string JFit(SoulInkFont font, string text, float size, int width)
    {
        if (JMeasure(font, text, size) <= width) return text;
        var line = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (JMeasure(font, line.ToString() + rune + "…", size) > width) break;
            line.Append(rune);
        }
        return line.Append('…').ToString();
    }
}
