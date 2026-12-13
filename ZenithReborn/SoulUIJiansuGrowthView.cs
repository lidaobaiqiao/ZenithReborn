using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace ZenithReborn;

// 成长页（G2）视图：百分比布局、中心琉璃剑魂晶体、六枚封印、二级导航与章节条、旅程行、
// 剑位与魂芯选择器、试炼入口和外域留痕。只画与产出悬停区，点击一律走命中层。
public partial class SoulUI
{
    // ===== 百分比布局：以下矩形都按内容矩形 C 现算（画布坐标） =====

    // 二级导航：六封印 / 剑位 / 魂芯 / 试炼（有资格才显示）。
    private static Rectangle JGrowthNav(Rectangle c) => new(
        c.X + (int)(c.Width * .10f), c.Y + (int)(c.Height * .01f),
        (int)(c.Width * .80f), Math.Max(1, (int)(c.Height * .08f)));

    // 主景：读面关时居中，开时缩到左侧。按展开度插值。
    private static Rectangle JGrowthStage(Rectangle c)
    {
        float t = JGrowthPanelT;
        var full = new Rectangle(c.X + (int)(c.Width * .08f), c.Y + (int)(c.Height * .10f),
            (int)(c.Width * .84f), (int)(c.Height * .69f));
        var left = new Rectangle(c.X + (int)(c.Width * .06f), full.Y, (int)(c.Width * .51f), full.Height);
        if (t >= 1) return left;
        if (t <= 0) return full;
        return new Rectangle((int)MathHelper.Lerp(full.X, left.X, t), full.Y,
            (int)MathHelper.Lerp(full.Width, left.Width, t), full.Height);
    }

    // 主景中心：收起时在主景中央（约占 C 的 50/44.5），展开时随主景移到左侧。
    private static Vector2 JGrowthCenter(Rectangle c)
    {
        var stage = JGrowthStage(c);
        if (JGrowthPanelT <= 0) return new Vector2(
            c.X + c.Width * .50f, c.Y + c.Height * .4445f);
        return stage.Center.ToVector2();
    }

    // 读面矩形：点选才出现，按展开度从主景右缘滑到位。
    private static Rectangle JGrowthReaderBounds(JPageFrame f)
    {
        var c = f.Content;
        var target = new Rectangle(c.X + (int)(c.Width * .60f), c.Y + (int)(c.Height * .12f),
            (int)(c.Width * .33f), (int)(c.Height * .65f));
        float t = JGrowthPanelT;
        target.X += (int)MathF.Round(Jpx(34) * (1 - t));
        return target;
    }

    // 旅程行：细旧金刻度、一行当前目标、查看详情按钮。
    private static Rectangle JGrowthJourneyRow(Rectangle c) => new(
        c.X + (int)(c.Width * .10f), c.Y + (int)(c.Height * .81f),
        (int)(c.Width * .80f), Math.Max(1, (int)(c.Height * .16f)));

    // 外域留痕在主景下缘内：只在有记录时出现。
    private static Rectangle JGrowthOuterRow(Rectangle c)
    {
        var stage = JGrowthStage(c);
        return new Rectangle(stage.X + stage.Width / 4, stage.Bottom - (int)Jpx(30),
            stage.Width / 2, (int)Jpx(26));
    }

    // ===== 六印布局：主景内部两翼排布，顺时针索引 0..5 =====

    // 各印的局部百分比（任务书 02）：缚身 (32,18)、偏锋 (68,18)、归鞘 (81,50)、
    // 薄刃 (68,81)、独行 (32,81)、断锋 (19,50)。
    private static readonly (float X, float Y)[] JGrowthSealAnchors =
        [(.32f, .18f), (.68f, .18f), (.81f, .50f), (.68f, .81f), (.32f, .81f), (.19f, .50f)];

    // 单印命中区：印章加其下两行文字联合命中，约 176 × 154 显示像素，窄则按相邻中线裁切。
    private static Vector2 JGrowthSealAt(Rectangle stage, int index)
    {
        var (x, y) = JGrowthSealAnchors[index];
        return new(stage.X + stage.Width * x, stage.Y + stage.Height * y + JGrowthSealLand(index));
    }

    private static Rectangle JGrowthSealRect(Rectangle stage, int index)
    {
        var at = JGrowthSealAt(stage, index);
        int w = Math.Max(1, Math.Min((int)Jpx(176), (int)(stage.Width * .25f)));
        int h = Math.Max(1, Math.Min((int)Jpx(154), (int)(stage.Height * .29f)));
        return new Rectangle((int)(at.X - w * .5f), (int)(at.Y - h * .40f), w, h);
    }

    private static Rectangle JGrowthNavItem(Rectangle nav, int index, int groups)
    {
        int cell = Math.Max(1, Math.Min((int)Jpx(173), (nav.Width - Math.Min(nav.Width / 5, (int)Jpx(140))) / groups));
        return new(nav.X + cell * index, nav.Y, cell, nav.Height);
    }

    private static Rectangle JGrowthJourneyButton(Rectangle row)
    {
        int w = Math.Max(1, Math.Min(row.Width / 3, (int)Jpx(178)));
        return new(row.Right - w, row.Y + (int)Jpx(17), w, (int)Jpx(58));
    }

    // 网格的点位和命中都使用同一份随面板移动的节点矩形。
    private static Rectangle JGrowthGridNode(Rectangle stage, int columns, int index)
    {
        float centerX = stage.X + stage.Width * (index % columns + .5f) / columns;
        float centerY = stage.Y + stage.Height * (index < columns ? .31f : .68f) + JGrowthEnterLand();
        int w = Math.Max(1, Math.Min(stage.Width / columns, (int)Jpx(columns == 5 ? 205 : 250)));
        int h = Math.Max(1, Math.Min((int)(stage.Height * .29f), (int)Jpx(160)));
        return new((int)(centerX - w * .5f), (int)(centerY - h * .5f), w, h);
    }

    private static Rectangle JGrowthTrialNode(Rectangle stage, int index)
    {
        float cx = stage.X + stage.Width * (.2f + .3f * index);
        float cy = stage.Center.Y + JGrowthEnterLand();
        int w = Math.Max(1, Math.Min((int)(stage.Width * .28f), (int)Jpx(320)));
        int h = Math.Max(1, Math.Min((int)(stage.Height * .29f), (int)Jpx(156)));
        return new((int)(cx - w * .5f), (int)(cy - h * .5f), w, h);
    }

    // 六印入场延迟：从缚身顺时针每枚错 19 ms，首枚延迟 34 ms；选中目标优先，定向进入不等前五枚。
    private static float JGrowthSealDelay(int index) =>
        index == jGrowthSeal ? 0f : .034f + index * .019f;

    // 六印的入场纵向位移：各自从下方 22 显示像素落到印位。
    private static float JGrowthSealLand(int index)
    {
        if (!jAnimate) return 0;
        float t = JEnterPhase(.31f, JGrowthSealDelay(index));
        return t >= 1 ? 0 : JLandY(t, 22f);
    }

    // 按下缩放直接在绘制处取 JPressScale，这里不再单独算。

    // ===== 二级导航条与章节指示 =====

    private static string JGrowthNavLabel(int section, JGrowthSnapshot data) => section switch
    {
        1 => $"剑位 {data.SlotsOpen}/10",
        2 => $"魂芯 {data.CoresOwned}/6",
        3 => "魂域试炼",
        _ => "六封印"
    };

    // ===== 主景：琉璃剑魂晶体 =====

    // 剑魂静置漂移：每 5.6 秒上下漂移约 3 显示像素；读面打开后减半。动效关掉为 0。
    private static float JGrowthDrift => !jAnimate ? 0 :
        MathF.Sin(JNow * MathHelper.TwoPi / 5.6f) * Jpx(JGrowthReaderOpen ? 1.5f : 3f);

    // 晶体本体高度约主景高的 46%，宽为自身高度的 31%。
    private static float JGrowthCoreHeight(Rectangle stage) => stage.Height * .46f;

    // 首次入页主景上浮：JEnterPhase(.31f) + JLandY(t, 22)。直接取终值当动效关闭。
    private static float JGrowthEnterLand()
    {
        if (!jAnimate) return 0;
        float t = JEnterPhase(.31f);
        return t >= 1 ? 0 : JLandY(t, 22f);
    }

    // 入场亮度：内核 180 ms 峰值、420 ms 退回常亮。
    private static float JGrowthCoreGlow()
    {
        if (!jAnimate) return 1;
        float t = JEnterPhase(.42f);
        if (t >= 1) return 1;
        return t < .43f ? MathHelper.Lerp(.55f, 1.25f, JOut(t / .43f))
            : MathHelper.Lerp(1.25f, 1f, JMove((t - .43f) / .57f));
    }

    // 画主景：晶体核、上下悬浮碎片、六印（六封印章）与外域留痕入口。
    private static void JGrowthDrawStage(Rectangle c, SoulItem soul, JGrowthSnapshot data, List<JiansuIcon> icons)
    {
        var stage = JGrowthStage(c);
        var center = JGrowthCenter(c);
        float land = JGrowthEnterLand();
        float glow = JGrowthCoreGlow();
        center.Y += land + JGrowthDrift;

        if (jGrowthSection == 1) { JGrowthDrawSlots(stage, c, soul, data, icons, land); return; }
        if (jGrowthSection == 2) { JGrowthDrawCores(stage, c, soul, data, icons, land); return; }
        if (jGrowthSection == 3) { JGrowthDrawTrials(stage, c, soul, data, land); return; }

        // ---- 六封印章：晶体居中，六印两翼 ----
        JGrowthDrawCrystal(center, soul, glow);

        // 六印：印章本体与印名、状态两行。阶段取色：诅咒中灰蓝、削弱墨白、解除青玉、祝福旧金。
        for (int i = 0; i < 6; i++)
        {
            var rect = JGrowthSealRect(stage, i);
            var at = JGrowthSealAt(stage, i);
            bool selected = jGrowthSeal == i;
            bool pressed = jGrowthPressed == JGSeal && jGrowthPressedIndex == i;
            float press = pressed ? JPressScale(jGrowthPressAt) : 1;
            var stage4 = data.Stages[i];
            Color tint = stage4 switch
            {
                CurseStage.Blessed => new Color(241, 211, 146),
                CurseStage.Released => new Color(140, 220, 207),
                CurseStage.Weakened => new Color(215, 173, 130),
                _ => new Color(144, 163, 188)
            };
            bool bright = JHover(rect) || selected;
            if (bright)
            {
                tint = Color.Lerp(tint, JJade, selected ? .45f : .23f);
                JHalo(at, (int)Jpx(72), tint * (selected ? .38f : .22f));
            }
            string name = SoulCurses.Names[i];
            float markPx = Math.Min(Jpx(34), Math.Min(rect.Height, rect.Width) * .29f);
            JGrowthDrawStageMark(at, stage4, tint, markPx * press);
            JText(jBody, name[..1], at.X, at.Y + Jpx(1), markPx * .84f, tint, .5f);
            float nameSize = Math.Min(Jpx(29), Math.Min(rect.Width, rect.Height) * .25f);
            float statusSize = Math.Min(Jpx(22), Math.Min(rect.Width, rect.Height) * .19f);
            JText(jBody, name, at.X, at.Y + rect.Height * .35f, nameSize, selected ? JJade : tint, .5f);
            var view = data.Views[i];
            string count = $"{view.Count}/{view.Total}";
            string status = $"{SoulCurses.StageName(stage4)}  ·  {count}";
            if (JMeasure(jBody, status, statusSize) > rect.Width - Jpx(10)) status = count;
            JText(jBody, status, at.X, at.Y + rect.Height * .55f, statusSize, JMuted, .5f);
        }

        // 外域留痕入口：仅公爵或鹿角怪有记录时出现。
        if (data.DukeRecorded || data.DeerRecorded)
            JGrowthDrawOuter(stage, data);
    }

    // 琉璃主体按 GPT 原稿的五个折面预烘焙。轨道仍为向量，读面开合时保持干净的边缘。
    private static void JGrowthDrawCrystal(Vector2 center, SoulItem soul, float glow)
    {
        var stage = JGrowthStage(JGrowthCanvas);
        float h = Math.Min(JGrowthCoreHeight(stage), stage.Width * .46f);
        float unit = h / 240f;
        Color rim = soul.Awakened ? new Color(244, 217, 159) : new Color(162, 226, 214);
        float opacity = soul.Attached ? 1f : .58f;
        JHalo(center, Math.Max(1, (int)(unit * 218f)), rim * (.36f * opacity * glow));
        Ellipse(144f, 144f, 0, 0);
        Ellipse(155f, 155f, 0, 1);
        Ellipse(87f, 187f, .56f, 2);
        Ellipse(181f, 80f, -.49f, 3);

        void Ellipse(float rx, float ry, float spin, int style)
        {
            Vector2 At(int i)
            {
                float a = i * MathHelper.TwoPi / 112f;
                float x = MathF.Cos(a) * rx * unit, y = MathF.Sin(a) * ry * unit;
                return center + new Vector2(x * MathF.Cos(spin) - y * MathF.Sin(spin), x * MathF.Sin(spin) + y * MathF.Cos(spin));
            }
            for (int k = 0; k < 112; k++)
            {
                if (style == 1 && k % 3 != 0 || style != 1 && style != 3 && (k % 35 > 30 || k % 47 == 29)) continue;
                JLine(At(k), At(k + 1), rim * ((style == 3 ? .31f : .48f) * opacity), Math.Max(.55f, Jpx(1)));
            }
        }

        JLine(center - new Vector2(0, unit * 224f), center + new Vector2(0, unit * 224f), rim * (.22f * opacity));
        JLine(center - new Vector2(unit * 92f, 0), center + new Vector2(unit * 92f, 0), rim * (.28f * opacity));
        var crystal = JRealmFetch("ZenithReborn/Assets/UI/Jiansu/Growth/Crystal");
        if (crystal != null)
        {
            int w = Math.Max(1, (int)(h * 88f / 240f));
            int ht = Math.Max(1, (int)(h * 248f / 240f));
            var rect = new Rectangle((int)(center.X - w * .5f), (int)(center.Y - ht * .5f), w, ht);
            Main.spriteBatch.Draw(crystal, rect, (soul.Awakened ? new Color(255, 245, 207) : Color.White) * (opacity * Math.Min(1, glow)));
        }
        for (int dy = -1; dy <= 1; dy += 2)
        {
            var tip = center + new Vector2(0, dy * unit * 146f);
            JDiamond(tip, unit * 7f, rim * (.74f * opacity));
        }
    }

    // 原稿四级封印：双菱横闩、缺边斜菱、外开两笔、方框四角。
    private static void JGrowthDrawStageMark(Vector2 at, CurseStage stage, Color tint, float r)
    {
        float edge = Math.Max(.7f, Jpx(1.4f));
        void Outline(float radius, float spin, int omitted, float opacity)
        {
            for (int i = 0; i < 4; i++)
                if (i != omitted)
                    JLine(at + JDirection(spin + i * MathHelper.PiOver2) * radius,
                        at + JDirection(spin + (i + 1) * MathHelper.PiOver2) * radius, tint * opacity, edge);
        }
        Outline(r * .86f, 0, -1, .82f);
        switch (stage)
        {
            case CurseStage.Cursed:
                Outline(r * 1.08f, 0, -1, .32f);
                JLine(at - new Vector2(r * 1.25f, 0), at - new Vector2(r * .91f, 0), tint * .62f, edge);
                JLine(at + new Vector2(r * .91f, 0), at + new Vector2(r * 1.25f, 0), tint * .62f, edge);
                break;
            case CurseStage.Weakened:
                Outline(r * 1.1f, .18f, 3, .7f);
                break;
            case CurseStage.Released:
                for (int d = -1; d <= 1; d += 2)
                    JLine(at + new Vector2(-r * .60f, d * r * 1.04f),
                        at + new Vector2(r * .60f, d * r * 1.04f), tint * .66f, edge);
                break;
            case CurseStage.Blessed:
                Outline(r * 1.06f, MathHelper.PiOver4, -1, .63f);
                for (int i = 0; i < 4; i++)
                    JDiamond(at + JDirection((i + .5f) * MathHelper.PiOver2) * r * 1.06f, r * .085f, tint);
                break;
        }
    }

    private static void JGrowthDrawOuter(Rectangle stage, JGrowthSnapshot data)
    {
        var rect = JGrowthOuterRow(JGrowthCanvas);
        string label = (data.DukeRecorded ? "猪龙鱼公爵" : "") + (data.DukeRecorded && data.DeerRecorded ? " · " : "") +
            (data.DeerRecorded ? "鹿角怪" : "");
        JText(jBody, "外域留痕 · " + label, rect.Center.X, rect.Center.Y, Jpx(22),
            JHover(rect) ? JJade : JMuted, .5f);
    }

    // ===== 剑位路线：主景换成两排五个实际物品轮廓 =====

    private static void JGrowthDrawSlots(Rectangle stage, Rectangle c, SoulItem soul, JGrowthSnapshot data,
        List<JiansuIcon> icons, float land)
    {
        int open = data.SlotsOpen;
        for (int i = 0; i < 10; i++)
        {
            var cell = JGrowthGridNode(stage, 5, i);
            var at = cell.Center.ToVector2();
            bool unlocked = i < open;
            bool next = i == data.NextSlot && data.NextSlot < 10;
            bool selected = jGrowthSlotPick == i && jGrowthSlotOpen;
            float press = jGrowthPressed == JGSlot && jGrowthPressedIndex == i ? JPressScale(jGrowthPressAt) : 1;
            Color tint = unlocked ? JJade : next ? JPale : JDim;
            if (selected) tint = JJade;
            // 槽框与序号。
            JRing(at, Jpx(34) * press, tint * (unlocked || next ? .6f : .3f), 40);
            JText(jBody, (i + 1).ToString("00"), at.X, at.Y - Jpx(40), Jpx(22), tint, .5f);
            // 物品轮廓：真实 type，图标稍后按像素采样批次统一画。
            int type = SoulProgress.ZenithWeapons[i];
            var item = Terraria.ID.ContentSamples.ItemsByType[type];
            icons.Add(new(item, at, Jpx(44) * press,
                unlocked ? Color.White * .95f : next ? Color.White * .6f : Color.White * .28f));
            // 状态字：已解封 / 下一剑位 / 待解封。
            string label = unlocked ? "已解封" : next ? "下一剑位" : "待解封";
            JText(jBody, label, at.X, at.Y + Jpx(52), Jpx(22), selected ? JJade : JMuted, .5f);
        }
    }

    // ===== 魂芯收藏：两排三枚晶芯 =====

    private static void JGrowthDrawCores(Rectangle stage, Rectangle c, SoulItem soul, JGrowthSnapshot data,
        List<JiansuIcon> icons, float land)
    {
        for (int i = 0; i < 6; i++)
        {
            var cell = JGrowthGridNode(stage, 3, i);
            var at = cell.Center.ToVector2();
            bool owned = (soul.Cores & (1 << i)) != 0;
            bool selected = jGrowthCorePick == i && jGrowthCoreOpen;
            float press = jGrowthPressed == JGCore && jGrowthPressedIndex == i ? JPressScale(jGrowthPressAt) : 1;
            Color tint = owned ? JPale : JDim;
            if (selected) tint = JJade;
            // 晶芯：菱形本体加外圈。补办确认恢复后才点亮对应晶面——这里只按真实状态画。
            JDiamond(at, Jpx(20) * press, tint * (owned ? .8f : .3f));
            JRing(at, Jpx(34), tint * (owned ? .5f : .22f), 40);
            JText(jBody, SoulProgress.CoreNames[i], at.X, at.Y + Jpx(52), Jpx(26),
                selected ? JJade : owned ? JPale : JMuted, .5f);
            string label = owned ? "已融入" : "未归位";
            JText(jBody, label, at.X, at.Y + Math.Min(Jpx(72), cell.Height * .48f), Jpx(22), JMuted, .5f);
            // 图标稍后统一按像素批次画。
            icons.Add(new(Terraria.ID.ContentSamples.ItemsByType[SoulCore.TypeFor(i)], at, Jpx(40) * press,
                owned ? Color.White : Color.White * .3f));
        }
    }

    // ===== 魂域试炼：仅资格满足时展示，三个入口 =====

    private static void JGrowthDrawTrials(Rectangle stage, Rectangle c, SoulItem soul, JGrowthSnapshot data,
        float land)
    {
        string[] names = ["生存试炼", "魂域连战", "精确御剑"];
        string[] notes = ["三段真实主攻与受伤判定", "三波递进 · 限时清场", "六步靶序 · 限时切换"];
        for (int i = 0; i < 3; i++)
        {
            var rect = JGrowthTrialNode(stage, i);
            var at = rect.Center.ToVector2();
            bool selected = jGrowthTrialPick == i;
            bool over = JHover(rect);
            Color tint = over || selected ? JJade : JPaper;
            JGrowthDrawStageMark(at - new Vector2(0, rect.Height * .20f), CurseStage.Released, tint, Jpx(31));
            JText(jKai, names[i], at.X, at.Y + rect.Height * .18f, Jpx(29), tint, .5f);
            float size = Math.Min(Jpx(20), rect.Width / 11f);
            JText(jBody, notes[i], at.X, at.Y + rect.Height * .43f, size, JMuted, .5f);
        }
    }

    // ===== 公共 chrome：二级导航、旅程行、外域留痕（六封印页才有） =====

    private static void JGrowthDrawChrome(Rectangle c, SoulItem soul, JGrowthSnapshot data)
    {
        // 二级导航：四个分组（试炼满足条件才显示）。
        var nav = JGrowthNav(c);
        int groups = data.TrialsAllowed ? 4 : 3;

        for (int i = 0; i < groups; i++)
        {
            var rect = JGrowthNavItem(nav, i, groups);
            bool here = jGrowthSection == i;
            JText(jBody, JGrowthNavLabel(i, data), rect.Center.X, rect.Center.Y, Jpx(29),
                here ? JJade : JHover(rect) ? JPaper : JAsh, .5f);
            if (here) JLine(rect.Center.X - Jpx(22), rect.Bottom - Jpx(2), rect.Center.X + Jpx(22),
                rect.Bottom - Jpx(2), JJade, 2);
        }

        // 右侧附着状态。
        string attach = !soul.Attached ? "未附着" : soul.Awakened ? "已复生" : "已附着";
        JText(jBody, attach, nav.Right, nav.Center.Y, Jpx(22),
            soul.Attached ? soul.Awakened ? JPale : JJade : JCinnabar * .9f, 1);

        // 旅程行：细旧金刻度、一行当前目标、查看详情按钮。
        var row = JGrowthJourneyRow(c);
        JLine(row.X, row.Y, row.Right, row.Y, JGold * .35f);
        var journey = data.Journey;
        JText(jBody, "当前旅程", row.X, row.Y + Jpx(39), Jpx(21), JMuted);
        var lines = JTWrap(journey.Title, Jpx(31), row.Width - Jpx(300));
        for (int i = 0; i < lines.Count && i < 2; i++)
            JText(jBody, lines[i], row.X + Jpx(132), row.Y + Jpx(39) + i * Jpx(43), Jpx(31), JInk);
        // 查看详情按钮。
        var button = JGrowthJourneyButton(row);
        bool hover = JHover(button);
        JText(jBody, "查看目标", button.Center.X, button.Center.Y, Jpx(26), hover ? JJade : JGold, .5f);
        var point = new Vector2(button.Right - Jpx(14), button.Center.Y);
        JLine(point + new Vector2(-Jpx(6), -Jpx(6)), point, hover ? JJade : JGold);
        JLine(point, point + new Vector2(-Jpx(6), Jpx(6)), hover ? JJade : JGold);

        // 外域留痕入口由主景层画，这里不重复。
    }

    // ===== 五入口之一：DrawJGrowth =====

    private static void DrawJGrowth(SoulItem soul, JPageFrame f)
    {
        // 换魂检测与外部定向在绘制路径也消费一次：玩家切页进来不点任何东西时，
        // pendingSealFocus 也要生效，换魂后的旧状态不能留到下一帧。
        JGrowthEnsureSoul(soul);
        JGrowthTakeFocus();
        var data = JGrowthData(soul);
        var icons = new List<JiansuIcon>();
        JGrowthCanvas = f.Content;
        JGrowthDrawChrome(f.Content, soul, data);
        JGrowthDrawStage(f.Content, soul, data, icons);
        // 读面（展开度大于 0 才画）。裁剪按 f.Fit 变换。
        if (JGrowthReaderOpen)
            JGrowthDrawReader(JGrowthReaderBounds(f), f, soul, data);
        // 图标按像素采样批次统一画（字形批次里画原版物品会糊）。
        var batch = Main.spriteBatch;
        batch.End();
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, f.Fit);
        try
        {
            foreach (var icon in icons) ArmoryItem(icon.Item, icon.At, icon.Size, icon.Tint);
        }
        finally
        {
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone, null, f.Fit);
        }
    }

    // 当帧内容矩形缓存：视图内部多处要用（晶体尺寸等）。Draw 开头写入。
    private static Rectangle JGrowthCanvas;
}
