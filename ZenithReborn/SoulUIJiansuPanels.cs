using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 详情展示真实战斗读数、族阶位和旅程目标。
public partial class SoulUI
{

    private readonly record struct JDetailSpan(int Stats, int Ability, int Tracks, int Family, int Goal, int Linked);

    // 宽屏剑籍这一帧的排版：各章节的纵坐标、行数和内容末行。先由 PlanJFlow 只排不画，蒙层、命中、悬停和绘制都读这一份，
    // 不再「边画边记」。没画的章节 FamilyShown／GoalShown／TracksShown 为假，不参与悬停和点击。
    // Bottom 是遮罩要盖到的位置；Action 是取回与寄宿的动作区，JReturnButton 在宽屏跟着它走。
    private readonly record struct JFlowLayout(int Stats, int Ability, int Tracks, int Family, int Goal, int Linked, int Action,
        int Bottom, bool AbilityShown, bool TracksShown, bool FamilyShown, bool GoalShown, int AbilityLines, bool AbilityOpen, bool Explain,
        int GoalLines, string Objective, string HostBlock, int HostSlot);

    // 一次排版的全部结果：位置之外，还要把排版时读过、绘制还要用的数据一并带走，同一帧不读第二遍。
    private sealed class JFlowPlan
    {
        public JFlowLayout Layout;
        public JAbility Ability;
        public JiansuSlot[] Linked;
        public JGrowth Growth;
    }

    // 剑籍这一帧要画的内容。寄宿预览时改读预览副本：剑位、成轨和攻速都换成松手后的样子。
    private sealed record JDetailSource(SoulItem Original, SoulItem Soul, JiansuSlot Focus, JiansuLink[] Tracks, int Speed, bool Comparing, JiansuDrop Drop);

    private static JFlowLayout? jFlow;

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

    private static int JLinkedY => SoulJiansuPlacement.WideSky && jFlow is { } flow ? flow.Linked : JOpenSpan().Linked;
    // 宽屏的章节矩形跟着这一帧实际画出的内容走；没画的章节是空矩形，不参与悬停和点击。
    private static Rectangle JFamilyButton
    {
        get
        {
            if (JTallDetail) return new(JRight+22,JTop+791,336,177);
            if (JCompact) return new(JRight + 22, JTop + 556, 336, 92);
            if (SoulJiansuPlacement.WideSky)
                return jFlow is { FamilyShown: true } family ? new Rectangle(JCodexX, family.Family, 336, 96) : default;
            return new(JCodexX, JOpenSpan().Family, 336, Math.Max(96, JOpenSpan().Goal - JOpenSpan().Family - 8));
        }
    }
    private static Rectangle JObjectiveButton
    {
        get
        {
            if (JTallDetail) return new(JRight+22,JTop+989,336,249);
            if (JCompact) return new(JRight + 22, JTop + 655, 336, 92);
            if (SoulJiansuPlacement.WideSky)
                return jFlow is { GoalShown: true } goal ? new Rectangle(JCodexX, goal.Goal, 336, 30 + 3 * 28) : default;
            return new(JCodexX, JOpenSpan().Goal, 336, Math.Max(80, JReturnButton.Y - JOpenSpan().Goal - 8));
        }
    }
    private static Rectangle JInspectWeapon => SoulJiansuPlacement.WideSky
        ? new(JCodexX - 10, JTop + 16, 108, 108)
        : new(JCodexX, JTop + 137, 92, 34);
    private static Vector2 LinkedSwordCenter(int index) => new(JCodexX + 21 + index * 52, JLinkedY);
    // 宽屏的关闭是左缘一枚向右收拢的箭头，离整屏关闭钮远，也不压剑图圆环和剑名；旧三栏仍是右上角的叉。
    private static Rectangle JCodexClose => SoulJiansuPlacement.WideSky ? new(JCodexX - 30, JTop + 4, 30, 30) : new(JCodexX + 300, JTop + 16, 32, 32);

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
            // 能不能放和动作区画出来的是同一份判断（走寄宿预览规则）；真正寄宿时背包交换入口还会再校验一次。
            if (JReturnButton.Contains(pointer) && JHostBlock(soul, focus.Item, JiansuTargetSlot(soul)) == null && jCodex.Bag >= 0)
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

    // 剑籍遮罩的范围。宽屏只到这一帧内容的末行（动作区下方再留一段余量），下面的剑星照常可停、可点，
    // 剑位不动；旧三栏是整栏高度。滚动捕获、点击拦截、悬停反查和宿名避让都读它。
    // 交叉淡化时屏幕上同时有新旧两份内容，遮罩画面取两者的并集；这里只认已经登记的新内容（jFlow）。
    private static Rectangle JCodexVeil
    {
        get
        {
            int bottom = SoulJiansuPlacement.WideSky && jFlow is { } flow ? flow.Bottom : JBottom;
            return new(JCodexX - 28, JTop, Math.Max(1, JWidth - (JCodexX - 28)), Math.Max(1, bottom - JTop));
        }
    }

    // 宽屏遮罩下缘的目标值、当前实际值、这一段过渡的起点和开始时刻，以及上次排版时的画布尺寸。
    // jVeilBottom 每帧存回实际画到的位置，下一次换目标从它接着走，不再从零开始。
    private static int jVeilTarget = -1, jVeilBottom, jVeilFrom, jVeilWidth, jVeilHeight;
    private static float jVeilAt;

    // 给遮罩定这一帧的下缘。传 0 表示剑籍已清空，状态归零，下次打开直接到位。
    // 内容变长时立刻盖住，免得新字压在没有遮罩的剑星上；变短时从当前下缘用约 0.22 秒收起。
    // 第一次出现、关着动效或画布尺寸变了，都直接落到位，不从旧位置续播。
    private static void SetJVeilTarget(int bottom)
    {
        if (bottom <= 0)
        {
            jVeilTarget = -1;
            jVeilBottom = 0;
            return;
        }
        bool jump = jVeilTarget <= 0 || jVeilWidth != JWidth || jVeilHeight != JHeight || !jAnimate || bottom >= jVeilBottom;
        if (bottom != jVeilTarget && !jump)
        {
            // 目标中途又变了：起点换成此刻的下缘，接着播。
            jVeilFrom = jVeilBottom;
            jVeilAt = JNow;
        }
        if (jump) jVeilBottom = bottom;
        jVeilTarget = bottom;
        jVeilWidth = JWidth;
        jVeilHeight = JHeight;
    }

    // 每帧推进一次过渡，并把实际下缘存回去。
    private static void StepJVeil()
    {
        if (jVeilTarget <= 0) { jVeilBottom = 0; return; }
        float p = jAnimate ? JOut(JElapsed(jVeilAt, .22f)) : 1;
        jVeilBottom = jVeilBottom <= jVeilTarget ? jVeilTarget
            : Math.Max(jVeilTarget, (int)MathF.Round(jVeilFrom + (jVeilTarget - jVeilFrom) * p));
    }

    private static void DrawCodexVeil(float alpha)
    {
        int x = JCodexX, fade = 96, top = JTop, bottom = JBottom, fadeOut = 0;
        if (SoulJiansuPlacement.WideSky)
        {
            // 宽屏的下缘由 SoulUIJiansuDetailMotion 在画蒙层之前先排版定好（SetJVeilTarget），这里只负责推进和绘制。
            StepJVeil();
            bottom = jVeilTarget > 0 ? Math.Min(jVeilBottom, JHeight) : JBottom;
            fadeOut = 56;
        }
        int solid = Math.Max(top, bottom - fadeOut);
        for (int band = 0; band < 24; band++)
            JBox(x - fade + band * 4, top, 4, solid - top, JNight * ((band + 1) / 28f) * alpha);
        JBox(x, top, Math.Max(1, JWidth - x), solid - top, JNight * (24f / 28f) * alpha);
        // 末尾渐隐：十四段每段 4 像素，越往下越透。
        for (int row = 0; row < fadeOut / 4; row++)
        {
            float keep = 1 - (row + 1) / 14f;
            int y = solid + row * 4;
            for (int band = 0; band < 24; band++)
                JBox(x - fade + band * 4, y, 4, 4, JNight * ((band + 1) / 28f) * alpha * keep);
            JBox(x, y, Math.Max(1, JWidth - x), 4, JNight * (24f / 28f) * alpha * keep);
        }
    }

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

    // 剑籍正文。宽屏的排版由 DrawWideCodex 先算好传进来（plan），蒙层才能先于内容画对范围；没传时这里临时排一份。
    private static void DrawJiansuDetail(SoulItem soul, Player player, JiansuSlot focus, JiansuLink[] tracks, int speedPercent, List<JiansuIcon> icons, float opacity, bool paintVeil = true, JFlowPlan plan = null)
    {
        var original = soul;
        var source = JResolveDetail(soul, focus, tracks, speedPercent);
        var drop = source.Drop;
        soul = source.Soul;
        focus = source.Focus;
        tracks = source.Tracks;
        speedPercent = source.Speed;
        if (focus == null) return;
        bool comparing = source.Comparing;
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
            JText(jKai, source.Drop.Exchange ? "交换预览" : "寄宿预览", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, JCompact ? 22 : JAux, JJade, .5f);
        else if (!SoulJiansuPlacement.WideSky && WeaponCatalogue.TryGet(weapon.type, out _))
            JText(jKai, JCompact ? "图鉴" : "查看图鉴", JInspectWeapon.Center.X, JInspectWeapon.Center.Y, JCompact ? 22 : JAux, JHover(JInspectWeapon) ? JJade : JPale, .5f);
        if (!JCompact)
        {
            DrawJiansuOpenDetail(soul, player, source, icons, opacity, x, w, weapon,
                plan ?? PlanJFlow(soul, player, source, false, x, w, weapon));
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

    // 剑籍这一帧画什么。Original 是背包里那把真实的剑魂，Soul 是要显示的那一份：拖着剑停在剑星上时是预览副本，
    // 剑位换成落点那一颗，成轨和攻速换成松手后的样子；其余时候两者是同一个对象。
    private static JDetailSource JResolveDetail(SoulItem soul, JiansuSlot focus, JiansuLink[] tracks, int speedPercent)
    {
        if (jiansuHostDrag?.Drop is not { Preview: { } preview } drop) return new(soul, soul, focus, tracks, speedPercent, false, null);
        var seats = SoulJiansuLayout.Read(preview);
        var projected = ProjectJiansuSlots(preview, seats, false);
        var formation = SoulJiansuTracks.Read(preview, seats);
        return new(soul, preview, projected.FirstOrDefault(star => star.Id == drop.Slot), JiansuLinks(projected, formation),
            formation.SpeedPercent, true, drop);
    }

    // 剑籍只排不画：算出这一帧各章节的纵坐标、行数、展开状态和内容末行，蒙层、命中和绘制都读这一份。
    // 宽屏从上一章的实际底边接着排下一章，没有内容的章节不占高度；旧三栏读 JOpenSpan 的固定落点。
    // 悬停才展开的两处（专属能力换读全文、星轨读规则）按上一帧登记的布局判断；same 为假表示换了剑，不接着上一帧的悬停算。
    // 印章压到属性数字时（五、十、十五、二十字的名字）属性整体下让。
    private static JFlowPlan PlanJFlow(SoulItem soul, Player player, JDetailSource source, bool same, int x, int w, Item weapon)
    {
        bool wide = SoulJiansuPlacement.WideSky;
        var focus = source.Focus;
        bool comparing = source.Comparing;
        var drop = source.Drop;
        var span = JOpenSpan();
        JFlowLayout prior = same && jFlow is { } last ? last : default;
        var plan = new JFlowPlan();
        plan.Ability = ReadJAbility(weapon.type);
        if (!focus.Unlocked) plan.Ability = new("暂停", "剑位已暂停，原剑保留，可以取回背包。");
        else if (plan.Ability.Name.Length == 0 && plan.Ability.Detail.Length == 0)
            plan.Ability = new(focus.Role == JiansuRole.Support ? "支援" : "寄宿",
                focus.Role == JiansuRole.Support ? "支援位提供武器特性。" : "此剑使用自己的攻击与伤害。");
        plan.Linked = LinkedSwords(focus, source.Tracks);
        plan.Growth = ReadJGrowth(soul, focus.Family);
        bool showFamily = focus.Family.Length > 0 && plan.Growth.Family.Length > 0;
        // 旧三栏里不计入族阶的剑仍留一章占位说明。
        if (!showFamily && !wide) plan.Growth = new("阶位", "", "这把剑不计入族阶", "", 0);

        int statsY = span.Stats;
        if (wide)
        {
            int rows = (Math.Clamp(weapon.Name.EnumerateRunes().Count(), 1, JNameLimit) - 1) % JNameRows + 1;
            statsY = Math.Max(span.Stats, JTop + 16 + 36 * rows + 32 + 16);
        }
        int cursor = statsY + 60;

        // 专属能力。旧三栏固定落点、标题单独一行；宽屏跟着属性往下排，悬停整章换读完整原文时多占一行。
        int abilityY = span.Ability, abilityLines = 0;
        bool abilityShown = !wide || focus.Id >= 0 || plan.Ability.Name.Length > 0, abilityOpen = false;
        if (wide && abilityShown)
        {
            abilityY = cursor + 28;
            abilityOpen = prior.AbilityShown && JHover(new Rectangle(x, prior.Ability, w, 40 + 4 * 26)) &&
                plan.Ability.Full.Length > plan.Ability.Detail.Length;
            abilityLines = DrawJiansuObjective(abilityOpen ? plan.Ability.Full : plan.Ability.Detail, x, abilityY + 34, w, JRead, 26,
                abilityOpen ? 4 : 3, false);
            cursor = abilityY + 34 + abilityLines * 26;
        }

        // 星轨共鸣。宽屏里还没寄宿的剑没有星轨，这一章整个不占高度；读规则说明的那两行会让后面的章节让出高度。
        int tracksY = span.Tracks, linkedY = span.Linked;
        bool tracksShown = !wide || comparing || focus.Id >= 0, explain = false;
        if (tracksShown)
        {
            if (wide) tracksY = cursor + 36;
            if (wide && focus.Unlocked && plan.Linked.Length > 0) linkedY = tracksY + 50;
            explain = focus.Unlocked && focus.Id >= 0 && (prior.TracksShown || !wide) &&
                JHover(new Rectangle(x, wide ? prior.Tracks + 82 : tracksY + 82, w, 34));
            if (wide) cursor = tracksY + 116 + (explain ? 56 : 0);
        }

        // 族阶位。
        int familyY = span.Family;
        bool familyShown = wide ? showFamily : true;
        if (wide && familyShown)
        {
            familyY = cursor + 36;
            cursor = familyY + (plan.Growth.Next.Length > 0 ? 96 : plan.Growth.Count.Length > 0 ? 68 : 44);
        }

        int goalY = span.Goal, goalLines = 0, actionY, actionBottom, hostSlot = -1;
        string objective = "", hostBlock = null;
        bool goalShown = jCompare == null && !comparing && !(wide && focus.Unlocked);
        if (comparing)
        {
            // 交换和寄宿预览固定落在「下一目标」的位置；动作区位置沿用原来的算法，不改已有的落点。
            actionY = wide ? Math.Min(JBottom - 64, cursor + 24) : JReturnButton.Y;
            actionBottom = actionY + 42;
        }
        else
        {
            if (goalShown)
            {
                // 宽屏里已启用的剑不列下一目标（留给成长页），只给暂停的剑写怎么重新启用；旧三栏两种都列。
                if (wide) goalY = cursor + 36;
                objective = focus.Unlocked ? SoulProgress.Next(soul) :
                    string.Join(" · ", SoulProgress.SlotHint(soul, focus.Id).Split('\n').Skip(1).Take(2));
                goalLines = DrawJiansuObjective(objective, x + 16, goalY + 30, w - 16, JRead, 28, 3, false);
            }
            // 动作区：宽屏紧跟在内容后面（最多落到右栏底部），旧三栏固定在右栏底部。
            actionY = wide ? Math.Min(JBottom - 64, cursor + 24) : JReturnButton.Y;
            actionBottom = actionY + 42;
            // 待寄宿的剑：能不能放进当前指定的空位走寄宿预览规则，放不进去就只写原因、不留可点的按钮。
            if (wide && focus.Id < 0)
            {
                hostSlot = JiansuTargetSlot(soul);
                hostBlock = JHostBlock(soul, weapon, hostSlot);
                if (hostBlock != null) actionBottom = actionY + 36;
            }
        }
        plan.Layout = new(statsY, abilityY, tracksY, familyY, goalY, linkedY, actionY,
            Math.Max(statsY + 120, actionBottom + 28), abilityShown, tracksShown, familyShown, goalShown,
            abilityLines, abilityOpen, explain, goalLines, objective, hostBlock, hostSlot);
        return plan;
    }

    // 剑籍正文（非紧凑）。各章节的位置、行数和展开状态都读 plan，这里只负责画，不再自己排位置。
    private static void DrawJiansuOpenDetail(SoulItem soul, Player player, JDetailSource source, List<JiansuIcon> icons,
        float opacity, int x, int w, Item weapon, JFlowPlan plan)
    {
        bool wide = SoulJiansuPlacement.WideSky;
        var original = source.Original;
        var focus = source.Focus;
        int speedPercent = source.Speed;
        bool comparing = source.Comparing;
        var drop = source.Drop;
        var flow = plan.Layout;
        var ability = plan.Ability;
        var linked = plan.Linked;
        var growth = plan.Growth;
        int statsY = flow.Stats, abilityY = flow.Ability, tracksY = flow.Tracks, familyY = flow.Family, goalY = flow.Goal, linkedY = flow.Linked;
        int length = Math.Clamp(weapon.Name.EnumerateRunes().Count(), 1, JNameLimit);
        // 宽屏剑名用 30 字号、36 步距；旧三栏沿用 32 和 38。
        float size = wide ? 30 : JArt, step = wide ? 36 : 38;
        int column = (length - 1) / JNameRows, rows = (length - 1) % JNameRows + 1;
        if (wide) jOpacity = opacity * JWideAlpha(.03f, .18f);
        DrawJName(weapon.Name, x + 128, JTop + 16, size, step);
        // 宽屏的印章从最后一列的矩形推导，贴在它正下方；旧三栏沿用原来的偏移。
        if (wide) JSeal(x + 128 + column * (int)step + ((int)size - 24) / 2, JTop + 16 + (int)(step * rows) + 8, "剑宿", 24);
        else JSeal(x + 116 + column * 40, JTop + 28 + (int)(step * rows), "剑宿", 24);
        string familyNames = WeaponFamilyTags.Of(weapon.type);
        float side = JRead;
        int sideStep = wide ? 36 : 40;
        if (familyNames.Length > 0)
            JVertical(jKai, familyNames, x + 176 + column * sideStep, JTop + 22, side, Math.Min(24, 180f / familyNames.Length), JGold);
        string order = focus.Ordinal < 10 ? "一二三四五六七八九十"[focus.Ordinal].ToString() :
            (focus.Ordinal + 1).ToString(CultureInfo.InvariantCulture);
        JVertical(jKai, focus.Id < 0 ? "待寄宿" : $"{focus.RoleName}其{order}",
            wide ? Math.Min(x + 214 + column * sideStep, x + w - 20) : x + 214 + column * sideStep, JTop + 22, side, 24, JPaper);

        jOpacity = opacity * (wide ? JWideAlpha(.04f, .18f) : JSectionAlpha(.4f));
        float[] numbers = [soul.BladeDamage(player, weapon), player.GetWeaponCrit(weapon), player.GetWeaponKnockback(weapon)];
        string[] stats = ["伤害", "暴击", "击退"];
        for (int i = 0; i < stats.Length; i++)
        {
            float cx = x + (i + .5f) * (w / 3f);
            string value = numbers[i].ToString(i == 0 ? "0" : i == 1 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
            JText(jBody, value + (i == 1 ? "%" : ""), cx, statsY, JCore, JInk, .5f);
            JText(jBody, stats[i], cx, statsY + 40, JAux, JPaper, .5f);
        }

        jOpacity = opacity * (wide ? JWideAlpha(.10f, .24f) : JSectionAlpha(.48f));
        string abilityTitle = ability.Name.Length == 0 ? "基础攻击" : ability.Name;
        if (flow.AbilityShown)
        {
            if (!wide)
            {
                JSection("专属能力", x, abilityY, w);
                JText(jBody, abilityTitle, x, abilityY + 30, JMain, JInk);
                DrawJiansuObjective(ability.Detail, x, abilityY + 58, w, JRead, 26, 3);
            }
            else
            {
                // 悬停整章换读完整原文，多给一行。读哪一份、占几行由排版定，绘制不另算。
                JSection(abilityTitle, x, abilityY, w);
                DrawJiansuObjective(flow.AbilityOpen ? ability.Full : ability.Detail, x, abilityY + 34, w, JRead, 26, flow.AbilityOpen ? 4 : 3);
            }
        }

        jOpacity = opacity * (wide ? JWideAlpha(.10f, .24f) : JSectionAlpha(.56f));
        int current = comparing || JPreviewMove ? SoulJiansuTracks.Read(original).SpeedPercent : speedPercent;
        string benefit = current != speedPercent ? $"全阵攻速 +{current}% → +{speedPercent}%" : $"全阵攻速 +{speedPercent}%";
        Color benefitColor = speedPercent < current ? new Color(242, 151, 120) : JJade;
        if (flow.TracksShown)
        {
            string trackNote = !focus.Unlocked ? "暂停" : $"直连 {linked.Length} 把";
            JSection(JPreviewMove || comparing ? "成轨预览" : "星轨共鸣", x, tracksY, w, "", trackNote, JPaper);
            if (focus.Unlocked && linked.Length > 0)
            {
                for (int i = 0; i < Math.Min(6, linked.Length); i++)
                {
                    Vector2 center = new(JCodexX + 21 + i * 52, linkedY);
                    bool over = JIdle && JCodexActionsLive && Vector2.DistanceSquared(jPointer.ToVector2(), center) <= 21 * 21;
                    JRing(center, 21, over ? JJade : JFamilyColor(focus.Family) * .45f, 32);
                    icons.Add(new(linked[i].Item, center, 34, Color.White * jOpacity));
                }
            }
            if (!focus.Unlocked)
                JText(jBody, "暂停位不参与成轨。", x, tracksY + 96, JRead, JPaper);
            else if (focus.Id >= 0)
            {
                JText(jBody, benefit, x, tracksY + 96, JMain, benefitColor);
                if (flow.Explain)
                    DrawJiansuObjective($"每个成轨的非支援剑位提供{SoulJiansuTracks.PercentPerMain}%攻速，最多提升{SoulJiansuTracks.MaxSpeedPercent}%。",
                        x, tracksY + 124, w, JRead, 24, 2);
            }
        }

        jOpacity = opacity * (wide ? JWideAlpha(.10f, .24f) : JSectionAlpha(.64f));
        if (flow.FamilyShown)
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
            JSection(growth.Family, x, familyY, w, glance, stage, stageTint);
            int bar = familyY + 32;
            JBox(x, bar, w, 3, JAsh * .28f);
            if (growth.Progress > 0)
            {
                int fill = (int)(w * Math.Clamp(growth.Progress, 0, 1));
                JBox(x, bar - 1, Math.Max(fill, 2), 5, JFamilyColor(focus.Family) * .92f);
                JDiamond(new(x + fill, bar + 1), 4.5f, JFamilyColor(focus.Family));
            }
            if (growth.Count.Length > 0)
                JText(jBody, growth.Count, x, familyY + 48, JRead, JInk);
            if (growth.Next.Length > 0)
                JText(jBody, JFit(jBody, growth.Next, JRead, w), x, familyY + 76, JRead, JJade);
        }

        jOpacity = opacity * (wide ? JWideAlpha(.16f, .28f) : JSectionAlpha(.72f));
        if (comparing && drop.Exchange)
        {
            JSection("交换对比", x, goalY, w);
            DrawJComparison(player, original, original.ItemAt(drop.Slot), weapon, x, icons, goalY + 32, w);
            DrawJReturnPlate(x, w, "松手确认 · 右键取消", JJade, flow.Action);
            return;
        }
        if (comparing)
        {
            JSection("寄宿预览", x, goalY, w);
            JText(jBody, $"移入{SlotName(drop.Slot)}", x, goalY + 32, JMain, JInk);
            JText(jBody, $"伤害 {weapon.damage} · 暴击 {weapon.crit}%", x, goalY + 62, JRead, JPaper);
            JText(jBody, $"主攻 {soul.Active.Count()} 把 · 支援容量 {soul.SupportCapacity} 格", x, goalY + 90, JAux, JAsh);
            DrawJReturnPlate(x, w, "松手确认 · 右键取消", JJade, flow.Action);
            return;
        }

        if (flow.GoalShown)
        {
            JSection(focus.Unlocked ? "下一目标" : "如何重新启用", x, goalY, w, JHover(JObjectiveButton) ? "查看成长记忆" : "");
            DrawJiansuObjective(flow.Objective, x + 16, goalY + 30, w - 16, JRead, 28, 3);
            JBox(x, goalY + 28, 3, Math.Max(18, (flow.GoalLines - 1) * 28 + 16), JCinnabar);
        }
        if (wide)
        {
            // 关闭是左缘一枚向右收拢的箭头，离整屏关闭钮远，也不压剑图圆环和剑名。
            Vector2 close = JCodexClose.Center.ToVector2();
            Color edge = JHover(JCodexClose) ? JCinnabar : JPaper;
            JLine(close.X - 6, close.Y - 8, close.X + 4, close.Y, edge, 1.6f);
            JLine(close.X + 4, close.Y, close.X - 6, close.Y + 8, edge, 1.6f);
        }
        if (wide && focus.Id < 0)
        {
            // 放得进指定空位才给按钮；放不进去只写真实原因，这一块按下去也不会寄宿。
            if (flow.HostBlock == null) DrawJReturnPlate(x, w, $"寄宿至{SlotName(flow.HostSlot)}", JInk, flow.Action);
            else
            {
                jOpacity = opacity * JWideAlpha(.10f, .24f);
                JText(jBody, JFit(jBody, flow.HostBlock, JRead, w), x, flow.Action + 8, JRead, JPaper * .92f);
            }
        }
        else DrawJReturnPlate(x, w, "取回剑库", JInk, flow.Action);
    }

    // 动作区边框。by 省略时用当前布局的动作区纵坐标（旧三栏固定在右栏底部，宽屏跟着内容走）。
    private static void DrawJReturnPlate(int x, int w, string label, Color ink, int by = int.MinValue)
    {
        Rectangle bounds = JReturnButton;
        if (by == int.MinValue) by = bounds.Y;
        Vector2[] border =
        [
            new(x+8,by),new(x+w-8,by),new(x+w,by+8),new(x+w,by+34),new(x+w-8,by+42),
            new(x+8,by+42),new(x,by+34),new(x,by+8),
        ];
        Color edge = JHover(bounds) ? JJade : JGold * .75f;
        for (int i = 0; i < border.Length; i++) JLine(border[i], border[(i + 1) % border.Length], edge, 1.5f);
        JText(jBody, label, x + w * .5f, by + 22, JRead, ink, .5f);
    }

    // 待寄宿剑没有空位时，逐个剑位试一次交换，找出挡住它的真实原因；有哪个剑位收得下就返回空串。
    // 试一次要克隆整把剑魂，所以按剑魂、物品、剑位和剑位状态缓存，另外每两秒重算一次，免得剑位开放状态变了还显示旧原因。
    private readonly record struct JSwapCheck(SoulItem Soul, Item Item, string Stamp, float At, string Reason);
    private static JSwapCheck jSwapCheck;

    // 剑位的开放状态和里面放的剑。任何一处变了，缓存里的结论都作废。
    private static string JSwapStamp(SoulItem soul, Item item) => item.type + ":" + item.prefix + "|" +
        string.Join(",", soul.VisibleSlotIds.Select(id => (Available(soul, id) ? "+" : "-") + soul.ItemAt(id).type));

    private static string JSwapBlock(SoulItem soul, Item item)
    {
        string stamp = JSwapStamp(soul, item);
        bool stale = !ReferenceEquals(jSwapCheck.Soul, soul) || !ReferenceEquals(jSwapCheck.Item, item) ||
            jSwapCheck.Stamp != stamp || JNow - jSwapCheck.At > 2;
        if (stale)
        {
            string reason = "";
            foreach (int id in soul.VisibleSlotIds)
            {
                if (SoulArmoryPreview.TrySwapCopy(soul, id, item, out _, out string why)) { reason = ""; break; }
                if (reason.Length == 0) reason = why;
            }
            jSwapCheck = new(soul, item, stamp, JNow, reason);
        }
        return jSwapCheck.Reason.Length > 0 ? jSwapCheck.Reason : "剑位已满，拖至剑星可交换";
    }

    // 待寄宿的剑能不能放进这个空位。放得进返回 null，否则返回挡住它的真实原因。
    // 和拖到天幕的落点（ResolveJiansuDrop）走同一条寄宿预览规则：物品重复、支援位不适用等都在规则里判，不只看有没有空位。
    // 预览要克隆整把剑魂，所以按剑魂、物品、剑位和剑位状态缓存，每两秒重算一次；真正寄宿时背包交换入口还会再校验一次。
    private readonly record struct JHostCheck(SoulItem Soul, Item Item, int Slot, string Stamp, float At, bool Ready, string Reason);
    private static JHostCheck jHostCheck;

    private static string JHostBlock(SoulItem soul, Item item, int slot)
    {
        if (slot < 0) return JSwapBlock(soul, item);
        if (!JEmptySlot(soul, slot)) return "指定剑位已不可用，请重新选择。";
        string stamp = JSwapStamp(soul, item);
        if (!ReferenceEquals(jHostCheck.Soul, soul) || !ReferenceEquals(jHostCheck.Item, item) || jHostCheck.Slot != slot ||
            jHostCheck.Stamp != stamp || JNow - jHostCheck.At > 2)
        {
            bool ready = SoulArmoryPreview.TrySwapCopy(soul, slot, item, out _, out string reason);
            jHostCheck = new(soul, item, slot, stamp, JNow, ready, ready ? "" : reason);
        }
        return jHostCheck.Ready ? null : jHostCheck.Reason;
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
            // 设计负责人点名的剑，主屏先给玩家短文案；完整原文（比如百炼积攒）留在悬停展开的那一份里。
            string brief = JTraitHandwritten(type);
            return new(trait.Title, brief.Length > 0 ? brief : JBrief(trait.Description), trait.Description);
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

    // 把一段说明按可用宽度折行画出来，返回实际行数（最多 rows 行）。draw 为假时只数行、不画，排版用它量高度。
    private static int DrawJiansuObjective(string description, int x, int y, int width, float size = 14, int lineHeight = 22, int rows = 3, bool draw = true)
    {
        string line = "";
        int row = 0;
        foreach (var rune in description.EnumerateRunes())
        {
            if (rune.ToString() == "\n")
            {
                if (draw) JText(jBody, line, x, y + row * lineHeight, size, JPaper);
                line = "";
                if (++row >= rows) return row;
                continue;
            }
            string next = line + rune;
            if (line.Length > 0 && JMeasure(jBody, next, size) > width)
            {
                if (draw) JText(jBody, row == rows - 1 ? JFit(jBody, next, size, width) : line, x, y + row * lineHeight, size, JPaper);
                if (++row >= rows) return row;
                line = rune.ToString();
            }
            else line = next;
        }
        if (line.Length > 0)
        {
            if (draw) JText(jBody, line, x, y + row * lineHeight, size, JPaper);
            row++;
        }
        return Math.Max(1, row);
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
