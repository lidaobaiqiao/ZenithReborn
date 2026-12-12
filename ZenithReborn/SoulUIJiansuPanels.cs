using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 详情展示真实战斗读数、族阶位和旅程目标。
public partial class SoulUI
{

    private static int JLinkedY => JTop + (JTallDetail ? 687 : 490);
    private static Rectangle JFamilyButton => JTallDetail ? new(JRight+22,JTop+791,336,177) : new(JRight + 22, JTop + 556, 336, 92);
    private static Rectangle JObjectiveButton => JTallDetail ? new(JRight+22,JTop+989,336,249) : new(JRight + 22, JTop + 655, 336, 92);
    private static Rectangle JInspectWeapon => new(JRight + 22, JTop + 137, 92, 34);
    private static Vector2 LinkedSwordCenter(int index) => new(JRight + 43 + index * 52, JLinkedY);

    private static JiansuSlot[] LinkedSwords(JiansuSlot focus, JiansuLink[] tracks) =>
        tracks.Where(track => !track.Sequence && (track.A.Id == focus.Id || track.B.Id == focus.Id))
            .Select(track => track.A.Id == focus.Id ? track.B : track.A).ToArray();

    private static bool HandleJiansuDetail(SoulItem soul, Player player, Point pointer)
    {
        if (JObjectiveButton.Contains(pointer) && jCompare != null) return true;
        if (JObjectiveButton.Contains(pointer) && JiansuSlots(soul).Length > 0)
        {
            SelectPage(SoulUIPages.Memories);
            SelectMemoryGroup(0);
            growthScroll = 0;
            return true;
        }
        bool returning = JReturnButton.Contains(pointer);
        if (!returning && !JFamilyButton.Contains(pointer) && !JInspectWeapon.Contains(pointer) && (pointer.X < JRight + 22 || Math.Abs(pointer.Y-JLinkedY) > 21)) return false;
        var seats = SoulJiansuLayout.Read(soul);
        var stars = ProjectJiansuSlots(soul, seats, false);
        var focus = FocusJiansuSlot(stars);
        if (focus == null) return false;
        if (JFamilyButton.Contains(pointer) && focus.Family.Length > 0)
        {
            OpenWeaponCatalogue(focus.Item.type);
            catalogueFamily = JPrimaryFamily(focus.Item.type);
            return true;
        }
        if (JInspectWeapon.Contains(pointer) && WeaponCatalogue.TryGet(focus.Item.type, out _))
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
        return false;
    }

    private static void DrawJiansuDetail(SoulItem soul, Player player, JiansuSlot focus, JiansuLink[] tracks, int speedPercent, List<JiansuIcon> icons, float opacity)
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
        int x = JRight + 22;
        const int w = 336;
        Item weapon = focus.Item;
        jOpacity = opacity * JSectionAlpha(.28f);
        Color family = focus.Unlocked ? JFamilyColor(focus.Family) : JMuted;
        Vector2 icon = new(x + 44, JTop + 70);

        JRing(icon, 54, family * .16f, 56);
        JRing(icon, 46, family * .42f, 56);
        icons.Add(new(weapon, icon, 74, Color.White*jOpacity));
        if (comparing)
            JText(jKai, drop.Exchange ? "交换预览" : "寄宿预览", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, JCompact ? 22 : 14, JJade, .5f);
        else if (WeaponCatalogue.TryGet(weapon.type, out _))
            JText(jKai, JCompact ? "图鉴" : "查看图鉴", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, JCompact ? 22 : 14, JHover(JInspectWeapon) ? JJade : JPale, .5f);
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
            linked.Length == 0 ? "移近同族剑星可成轨" :
            speedPercent >= SoulJiansuTracks.MaxSpeedPercent ? "星轨攻速已达上限" :
            $"每颗成轨主攻星 +{SoulJiansuTracks.PercentPerMain}% · 上限 +{SoulJiansuTracks.MaxSpeedPercent}%";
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

    private static void JSection(string title, int x, int y, int width, string extra = "")
    {
        float size = JTallDetail ? 27 : 12.5f;
        JText(jKai, title, x, y, size, JTallDetail ? JPale : JDim);
        float start = x + JMeasure(jKai, title, size) + 14;
        if (extra.Length > 0)
        {
            JText(jBody, extra, start, y, size, JMuted);
            start += JMeasure(jBody, extra, size) + 14;
        }
        if (start < x + width) JLine(start, y - 1, x + width, y - 1, JGold * .20f);
    }

    private static void DrawJiansuObjective(string description, int x, int y, int width, float size = 14, int lineHeight = 22, int rows = 3)
    {
        string line = "";
        int row = 0;
        foreach (var rune in description.EnumerateRunes())
        {
            string next = line + rune;
            if (line.Length > 0 && JMeasure(jBody, next, size) > width)
            {
                JText(jBody, row == rows-1 ? JFit(jBody, next, size, width) : line, x, y + row * lineHeight, size, row == 0 ? JInk : JMuted);
                if (++row >= rows) return;
                line = rune.ToString();
            }
            else line = next;
        }
        JText(jBody, line, x, y + row * lineHeight, size, row == 0 ? JInk : JMuted);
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
