using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 详情展示真实战斗读数、族阶位和旅程目标。
public partial class SoulUI
{

    private static Rectangle JFamilyButton => new(JRight + 22, JTop + 556, 336, 92);
    private static Rectangle JObjectiveButton => new(JRight + 22, JTop + 655, 336, 92);
    private static Rectangle JInspectWeapon => new(JRight + 22, JTop + 137, 92, 34);
    private static Vector2 LinkedSwordCenter(int index) => new(JRight + 43 + index * 52, JTop + 490);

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
        if (!returning && !JFamilyButton.Contains(pointer) && !JInspectWeapon.Contains(pointer) && (pointer.X < JRight + 22 || pointer.Y < JTop + 469 || pointer.Y > JTop + 511)) return false;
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
        Color family = JGold;
        Vector2 icon = new(x + 44, JTop + 70);

        JRing(icon, 54, family * .16f, 56);
        JRing(icon, 46, family * .42f, 56);
        icons.Add(new(weapon, icon, 74, Color.White*jOpacity));
        if (comparing)
            JText(jKai, drop.Exchange ? "交换预览" : "寄宿预览", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, 14, JJade, .5f);
        else if (WeaponCatalogue.TryGet(weapon.type, out _))
            JText(jKai, "查看图鉴", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, 14, JHover(JInspectWeapon) ? JJade : JPale, .5f);
        int length = Math.Max(1, weapon.Name.EnumerateRunes().Count());
        float step = Math.Min(36, 190f / length), size = step * 30 / 36;
        DrawJName(weapon.Name, x + 130, JTop + 20, size, step);
        float numbersAt = .33f + length*.05f;
        jOpacity = opacity * JSectionAlpha(numbersAt-.05f);
        JSeal(x + 118, JTop + 36 + (int)(step * length), "剑宿", 24);
        string familyNames = WeaponFamilyTags.Of(weapon.type);
        if (familyNames.Length > 0)
            JVertical(jKai, familyNames, x + 176, JTop + 24, 14, Math.Min(19, 215f / familyNames.Length), JMuted);
        string order = focus.Ordinal < 10 ? "一二三四五六七八九十"[focus.Ordinal].ToString() :
            (focus.Ordinal + 1).ToString(CultureInfo.InvariantCulture);
        JVertical(jKai, $"{focus.RoleName}其{order}", x + 198, JTop + 24, 14, 19, JMuted);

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
            JText(jKai, stats[i], cx, JTop + 320, 12, JDim, .5f);
        }

        jOpacity = opacity*JSectionAlpha(numbersAt+.18f);
        JSection(comparing ? "松手后" : "在阵中", x, JTop + 350, w);
        JText(jBody, $"{focus.RoleName} · {focus.Number}", x, JTop + 380, 14, JInk);
        string roleDescription = !focus.Unlocked ? "剑位已暂停，原剑保留，可取回。" :
            focus.Role == JiansuRole.Support ? "支援位提供武器特性。" : "此剑使用自己的攻击与伤害。";
        JText(jKai, roleDescription, x, JTop + 406, 13, JMuted);

        jOpacity = opacity*JSectionAlpha(numbersAt+.24f);
        var linked = LinkedSwords(focus, tracks);
        JSection(JPreviewMove || comparing ? "成轨预览" : "成轨", x, JTop + 440, w, linked.Length.ToString(CultureInfo.InvariantCulture));
        for (int i = 0; i < Math.Min(6, linked.Length); i++)
        {
            Vector2 center = LinkedSwordCenter(i);
            bool over = JIdle && Vector2.DistanceSquared(jPointer.ToVector2(), center) <= 21 * 21;
            JRing(center, 21, over ? JJade : family * .45f, 32);
            icons.Add(new(linked[i].Item, center, 32, Color.White*jOpacity));
        }
        string trackEffect = comparing ? $"剑魂攻速 +{SoulJiansuTracks.Read(original).SpeedPercent}% → +{speedPercent}%" :
            JPreviewMove ? $"松手后 · 剑魂攻速 +{speedPercent}%" : speedPercent > 0 ? $"同族星轨 · 剑魂攻速 +{speedPercent}%" :
            linked.Length > 0 ? "同族星轨 · 邻接主攻剑位可提速" : "靠近同族剑星可成轨";
        JText(jBody, trackEffect, x, JTop + 520, 13, JMuted);

        jOpacity = opacity*JSectionAlpha(numbersAt+.30f);
        JSection("族阶位", x, JTop + 573, w, !comparing && focus.Family.Length > 0
            ? JHover(JFamilyButton) ? "查看同族武器" : "同族图鉴" : "");
        var growth = JiansuGrowth(soul, focus.Family);
        JBox(x, JTop + 603, w, 2, JDim * .25f);
        if (growth.Progress > 0)
        {
            int fill = (int)(w * growth.Progress);
            JBox(x, JTop + 602, fill, 4, family * .9f);
            JDiamond(new(x + fill, JTop + 604), 4, family);
        }
        JText(jBody, growth.Label, x, JTop + 627, 12.5f, JMuted);

        jOpacity = opacity*JSectionAlpha(numbersAt+.36f);
        if (comparing && drop.Exchange)
        {
            DrawJComparison(player, original, original.ItemAt(drop.Slot), weapon, x, icons);
            JText(jKai,"松手确认 · 右键取消",x+w*.5f,JReturnButton.Center.Y,14,JJade,.5f);
            return;
        }
        if (comparing)
        {
            JSection("武器面板对比", x, JTop + 665, w);
            JText(jBody, $"移入{SlotName(drop.Slot)}", x, JTop + 696, 14, JInk);
            JText(jBody, $"伤害 {weapon.damage} · 暴击 {weapon.crit}%", x, JTop + 722, 14, JInk);
            JText(jKai, $"主攻 {soul.Active.Count()} 把 · 支援容量 {soul.SupportCapacity} 格", x, JTop + 750, 13, JMuted);
            JText(jKai, "松手确认 · 右键取消", x + w * .5f, JReturnButton.Center.Y, 14, JJade, .5f);
            return;
        }

        if (jCompare == null)
        {
            JSection(focus.Unlocked ? "下一目标" : "如何重新启用", x, JTop + 665, w, JHover(JObjectiveButton) ? "查看成长记忆" : "");
            JBox(x, JTop + 686, 3, 46, JCinnabar);
            string objective = focus.Unlocked ? SoulProgress.Next(soul) :
                string.Join(" · ", SoulProgress.SlotHint(soul, focus.Id).Split('\n').Skip(1).Take(2));
            DrawJiansuObjective(objective, x + 16, JTop + 698, w - 16);
        }
        int by = JReturnButton.Y;
        Vector2[] border =
        [
            new(x+8,by),new(x+w-8,by),new(x+w,by+8),new(x+w,by+34),new(x+w-8,by+42),
            new(x+8,by+42),new(x,by+34),new(x,by+8),
        ];
        Color edge = JHover(JReturnButton) ? JJade : JGold * .6f;
        for (int i = 0; i < border.Length; i++) JLine(border[i], border[(i + 1) % border.Length], edge);
        JText(jKai, "取回剑库", x + w * .5f, by + 22, 14, JInk, .5f);
    }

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
            return ($"{family} · 第 {stage} 阶　{count}/{max}", Math.Clamp(count / (float)max, 0, 1));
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
        JText(jKai, title, x, y, 12.5f, JDim);
        float start = x + JMeasure(jKai, title, 12.5f) + 14;
        if (extra.Length > 0)
        {
            JText(jBody, extra, start, y, 12.5f, JMuted);
            start += JMeasure(jBody, extra, 12.5f) + 14;
        }
        JLine(start, y - 1, x + width, y - 1, JGold * .20f);
    }

    private static void DrawJiansuObjective(string description, int x, int y, int width)
    {
        string line = "";
        int row = 0;
        foreach (var rune in description.EnumerateRunes())
        {
            string next = line + rune;
            if (line.Length > 0 && JMeasure(jBody, next, 14) > width)
            {
                JText(jBody, row == 2 ? JFit(jBody, next, 14, width) : line, x, y + row * 22, 14, row == 0 ? JInk : JMuted);
                if (++row > 2) return;
                line = rune.ToString();
            }
            else line = next;
        }
        JText(jBody, line, x, y + row * 22, 14, row == 0 ? JInk : JMuted);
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
