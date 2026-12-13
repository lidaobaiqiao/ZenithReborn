using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 成长页（G2）读面：右侧可滚阅读区、段落与动作测量、命中检测、章节与旅程文案。
// 读面只呈现真实数据：封印详情、旅程详情、外域留痕、剑位条件、魂芯状态。绘制不执行请求。
public partial class SoulUI
{
    // ===== 读面段落测量 =====

    // 一段读面内容：标题 / 正文 / 动作按钮 / 章回。测量一次，绘制与滚动上限共用。
    private sealed class JGrowthPara
    {
        public string Heading = "";
        public Color Tint = JPaper;
        public bool TrackRow;
        public string TrackStatus = "";
        public bool StoryChapter;          // 章回：标题在原处，正文按展开高度揭开（展开高度按行数另算，见 JGrowthReaderLimit）。
        public (string Label, int Kind, int Index)? Action; // 动作按钮。
        public float Height;               // 折行后的总高（含行距）。
        public List<string> Lines = [];    // 折行结果。
    }

    // 构建当前读面模式的段落序列（测量一次）。size 26 正文、行距 43 显示像素。
    private static List<JGrowthPara> JGrowthReaderParas(JPageFrame f, SoulItem soul, JGrowthSnapshot data)
    {
        float width = Math.Max(Jpx(40), JGrowthReaderClip(JGrowthReaderBounds(f)).Width - Jpx(10));
        var paras = new List<JGrowthPara>();
        void Add(string heading, string text, Color tint,
            (string, int, int)? action = null, bool story = false, bool track = false)
        {
            var para = new JGrowthPara { Heading = heading, Tint = tint, Action = action, StoryChapter = story, TrackRow = track, TrackStatus = track ? text : "" };
            if (!track && action == null)
                foreach (string line in JTWrap(text, Jpx(26), width)) para.Lines.Add(line);
            para.Height = para.Lines.Count * Jpx(43);
            paras.Add(para);
        }

        if (jGrowthSeal >= 0)
        {
            // 封印详情：按当前能力、个人目标、累计奖励、记忆章回排序。详情正文复用
            // DrawBossUnlocks 的数据口径（目标/奖励），这里用统一字体自行排版。
            var view = data.Views[jGrowthSeal];
            var curse = (SoulCurse)jGrowthSeal;
            Add(SoulCurses.StageName(data.Stages[jGrowthSeal]),
                SoulCurses.StageDescription(soul, curse, data.Stages[jGrowthSeal]),
                data.Stages[jGrowthSeal] switch
                {
                    CurseStage.Blessed => JPale,
                    CurseStage.Released => JJade,
                    CurseStage.Weakened => JPaper,
                    _ => JAsh
                });
            // 个人目标：组内顺序自由，双子两只缺一仍未完成一组。
            Add("挑战目标 · 组内顺序自由", $"已铭刻 {view.Count}/{view.Total}。", JGold * .9f);
            foreach (var target in view.Targets)
                Add(target.Name, target.Status +
                    (target.TotalParts > 1 ? $" · 部分铭刻 {target.RecordedParts}/{target.TotalParts}" : ""),
                    target.Recorded ? JJade : JMuted, track: true);
            // 累计奖励：每一档按 Count、Stage、Status、Description 与 Current 显示，兼容 Legacy 与待附着。
            Add("累计铭刻 → 解锁效果", "组内任选顺序，每个目标贡献一道铭刻。", JGold * .9f);
            foreach (var reward in view.Rewards)
                Add($"第 {reward.Count} 道 · {reward.Status}",
                    reward.Description, reward.Legacy ? JMuted : reward.Unlocked ? JPale : JMuted);
            // 记忆章回：只读 Title、Story、LegacyAbility；旧档保留能力也不补写个人铭刻。
            if (data.Chapter != null)
                Add(data.Chapter.Title, data.Chapter.Story +
                    (data.Chapter.LegacyAbility ? "\n旧档保留了这段解咒的能力；个人铭刻仍需亲自取得。" : ""),
                    JPaper, story: true);
            return paras;
        }
        if (jGrowthJourneyOpen)
        {
            // 旅程详情：真实 Title、Description 与缺失列表，不做屏幕推断。
            var journey = data.Journey;
            Add("当前目标 · " + journey.Title, journey.Description, JInk);
            // 动作按钮按旅程动作给不同文案。
            string label = journey.Action switch
            {
                JourneyAction.Attachment => soul.KingMemory ? "史莱姆王的回应" : "聆听史莱姆王",
                JourneyAction.Hosting => "打开寄宿",
                JourneyAction.Core => journey.Button,
                JourneyAction.Seals => "翻开这段记忆",
                JourneyAction.Catalogue => "查阅图鉴",
                JourneyAction.Environments => "查看环境共鸣",
                _ => journey.Button
            };
            Add("", "", JInk, (label, JGJourney, 0));
            return paras;
        }
        if (jGrowthOuterOpen)
        {
            // 外域留痕：公爵与鹿角怪两项真实状态（按 soul.Seals 位掩码）。
            Add("外域留痕", "这两位不属于六封印，只在击败时留下个人印记。", JGold * .9f);
            Add("猪龙鱼公爵", (data.DukeRecorded ? "已铭刻" : "未取得"), data.DukeRecorded ? JJade : JDim);
            Add("鹿角怪", (data.DeerRecorded ? "已铭刻" : "未取得"), data.DeerRecorded ? JJade : JDim);
            return paras;
        }
        if (jGrowthSlotOpen)
        {
            // 剑位详情：第几位与完整条件。首位对应附着，其余读 SlotGates。
            int slot = Math.Clamp(jGrowthSlotPick, 0, 9);
            bool unlocked = slot < data.SlotsOpen;
            string condition = slot == 0 ? "与友善史莱姆王对话，接受祝福「附着」。" : SoulProgress.SlotGates[slot - 1].Requirement;
            // 材料差异直接复用旅程说明；材料图标只作路线识别，不写成已装备。
            string gate = slot == 0 ? "附着" : SoulProgress.SlotGates[slot - 1].Name;
            Add($"第 {slot + 1:00} 剑位 · {gate}",
                unlocked ? "已解封 · 武器正常提供属性与主剑影。" : condition,
                unlocked ? JJade : JPale);
            string missing = SoulProgress.Missing(soul, slot);
            if (!unlocked && missing.Length > 0 && missing != "条件已满足")
                Add("还差", missing, JPaper);
            if (!soul.KingMemory && slot == 0)
                Add("凝胶信物", "新角色自带信物；旧角色可用凝胶10＋坠落之星1在工作台制作。" +
                    "剑魂可在白天地表聆听回应。", JPaper, ("呼唤史莱姆王", JGKing, 0));
            return paras;
        }
        if (jGrowthCoreOpen)
        {
            // 魂芯详情：CoreInstructions、融入状态与对应胜利。可办动作只在展示索引上出现。
            int core = Math.Clamp(jGrowthCorePick, 0, 5);
            bool owned = (soul.Cores & (1 << core)) != 0;
            Add(SoulProgress.CoreNames[core] + "魂芯 · " + (owned ? "已融入" : "未归位"),
                SoulProgress.CoreInstructions[core], owned ? JPale : JMuted);
            if (data.RecoverableCore >= 0 && data.RecoverableCore == core)
            {
                // 背包有对应物品写「融入」，否则写「凭胜利补办并融入」。点击前命中层会再读一次。
                bool inBag = Main.LocalPlayer.inventory.Any(i => i.type == SoulCore.TypeFor(core) && i.stack > 0);
                Add("", "", JInk, ((inBag ? "融入" : "凭胜利补办并融入") + SoulProgress.CoreNames[core] + "魂芯",
                    JGCoreAction, core));
            }
            else if (data.RecoverableCore >= 0)
                Add("", "", JInk, ("跳到可办理的魂芯", JGCore, data.RecoverableCore));
            else
                Add("补办条件", "遗失的魂芯可凭对应胜利补办；这枚剑魂还没有可补办的胜利记录。", JDim);
            return paras;
        }
        return paras;
    }

    // 正文布局同时供绘制、滚轮与命中。标题固定，不可点击裁剪区外的正文。
    private readonly record struct JGrowthParaRow(JGrowthPara Para, float Y, float Header, float Body,
        Rectangle Click, Rectangle BodyClip);

    private static Rectangle JGrowthReaderClose(Rectangle bounds) =>
        new(bounds.X + (int)Jpx(20), bounds.Y + (int)Jpx(10), (int)Jpx(45), (int)Jpx(48));

    private static Rectangle JGrowthReaderClip(Rectangle bounds)
    {
        int x = (int)Math.Min(Jpx(35), bounds.Width * .09f), head = (int)Jpx(77);
        return new(bounds.X + x, bounds.Y + head, Math.Max(1, bounds.Width - x * 2),
            Math.Max(1, bounds.Height - head - (int)Jpx(26)));
    }

    private static (List<JGrowthParaRow> Rows, float Limit) JGrowthReaderLayout(
        JPageFrame f, JGrowthSnapshot data)
    {
        var bounds = JGrowthReaderBounds(f);
        var clip = JGrowthReaderClip(bounds);
        var paras = JGrowthReaderParas(f, data.Soul, data);
        var rows = new List<JGrowthParaRow>(paras.Count);
        float depth = Jpx(7);
        float story = !jAnimate ? (jGrowthStoryOpen ? 1f : 0f) :
            jGrowthStoryOpen ? JOut(JUiElapsed(jGrowthStoryAt, .18f)) : 1f - JOut(JUiElapsed(jGrowthStoryAt, .13f));
        var sizes = new (float Head, float Body, float Gap)[paras.Count];
        for (int i = 0; i < paras.Count; i++)
        {
            var p = paras[i];
            float head = p.Action != null || p.TrackRow || p.StoryChapter ? Jpx(50) :
                p.Heading.Length > 0 ? Jpx(34) : 0;
            float body = p.Action != null || p.TrackRow ? 0f : p.Height * (p.StoryChapter ? story : 1f);
            float gap = Jpx(p.TrackRow ? 1f : 15f);
            sizes[i] = (head, body, gap);
            depth += head + body + gap;
        }
        float limit = Math.Max(0, depth - clip.Height);
        float y = clip.Top + Jpx(7) - Math.Clamp(jGrowthScroll, 0, limit);
        for (int i = 0; i < paras.Count; i++)
        {
            var p = paras[i];
            var (head, body, gap) = sizes[i];
            int w = p.Action is { } action
                ? Math.Clamp((int)(JMeasure(jBody, action.Label, Jpx(26)) + Jpx(30)), 1, clip.Width)
                : clip.Width;
            var click = new Rectangle(clip.Left, (int)y, w, (int)head);
            var bodyClip = new Rectangle(clip.Left, (int)(y + head), clip.Width, Math.Max(0, (int)MathF.Round(body)));
            // 只让完整可见的按钮/标题接收按下，和完整行绘制共享同一个边界。
            var hitClip = JGrowthLineFits(y + head * .59f, Jpx(26), clip) ? Rectangle.Intersect(clip, click) : Rectangle.Empty;
            rows.Add(new(p, y, head, body, hitClip, Rectangle.Intersect(clip, bodyClip)));
            y += head + body + gap;
        }
        return (rows, limit);
    }

    private static float JGrowthReaderLimit(JPageFrame f, JGrowthSnapshot data) =>
        JGrowthReaderLayout(f, data).Limit;

    private static JGrowthIntent? JGrowthReaderHit(JPageFrame f, JGrowthSnapshot data)
    {
        var bounds = JGrowthReaderBounds(f);
        if (!JGrowthReaderOpen || !bounds.Contains(f.Pointer)) return null;
        if (JGrowthReaderClose(bounds).Contains(f.Pointer)) return new(JGClose, 0);
        foreach (var row in JGrowthReaderLayout(f, data).Rows)
        {
            if (!row.Click.Contains(f.Pointer)) continue;
            if (row.Para.Action is { } action) return new(action.Kind, action.Index);
            if (row.Para.StoryChapter) return new(JGStory, 0);
        }
        return null;
    }

    // 主景命中：所有矩形和最终绘制共用同一套节点布局。
    private static JGrowthIntent? JGrowthViewHit(JPageFrame f, JGrowthSnapshot data)
    {
        var c = f.Content;
        var p = f.Pointer;
        var nav = JGrowthNav(c);
        int groups = data.TrialsAllowed ? 4 : 3;
        for (int i = 0; i < groups; i++)
            if (JGrowthNavItem(nav, i, groups).Contains(p)) return new(JGSection, i);

        if (JGrowthJourneyButton(JGrowthJourneyRow(c)).Contains(p)) return new(JGReader, 0);
        var stage = JGrowthStage(c);
        if (jGrowthSection == 0)
        {
            for (int i = 0; i < 6; i++)
                if (JGrowthSealRect(stage, i).Contains(p)) return new(JGSeal, i);
            if ((data.DukeRecorded || data.DeerRecorded) && JGrowthOuterRow(c).Contains(p))
                return new(JGOuter, 0);
        }
        else if (jGrowthSection == 1)
        {
            for (int i = 0; i < 10; i++)
                if (JGrowthGridNode(stage, 5, i).Contains(p)) return new(JGSlot, i);
        }
        else if (jGrowthSection == 2)
        {
            for (int i = 0; i < 6; i++)
                if (JGrowthGridNode(stage, 3, i).Contains(p)) return new(JGCore, i);
        }
        else if (data.TrialsAllowed)
        {
            for (int i = 0; i < 3; i++)
                if (JGrowthTrialNode(stage, i).Contains(p)) return new(JGTrial, i);
        }
        return null;
    }

    // 文字以基线锚点排版。上下留出字面高度；滚动边缘不显示半个字或半行字。
    private static bool JGrowthLineFits(float y, float size, Rectangle viewport) =>
        y - size * .70f >= viewport.Top && y + size * .57f <= viewport.Bottom;

    private static void JGrowthReaderText(string text, float x, float y, float size,
        Color ink, Rectangle viewport, float anchor = 0f)
    {
        if (JGrowthLineFits(y, size, viewport)) JText(jBody, text, x, y, size, ink, anchor);
    }

    private static void JGrowthDrawReader(Rectangle bounds, JPageFrame f, SoulItem soul, JGrowthSnapshot data)
    {
        float alpha = MathHelper.Lerp(.6f, 1f, JGrowthPanelT);
        // 仅在读面压暗原来的星野；不另画背景，也不做条纹近似。
        JBox(bounds.X, bounds.Top, bounds.Width, bounds.Height, new Color(5, 14, 28) * (alpha * .82f));
        JLine(bounds.Left, bounds.Top, bounds.Right, bounds.Top, JMuted * (.22f * alpha));
        string title = jGrowthSeal >= 0 ? SoulCurses.Names[jGrowthSeal] :
            jGrowthJourneyOpen ? "旅程" : jGrowthOuterOpen ? "外域留痕" :
            jGrowthSlotOpen ? $"剑位 · {(jGrowthSlotPick + 1):00}" : jGrowthCoreOpen ? "魂芯" : "";
        var closeRect = JGrowthReaderClose(bounds);
        JText(jKai, title, closeRect.Right + Jpx(11), closeRect.Center.Y, Jpx(36), JGold * alpha);
        var close = closeRect.Center.ToVector2();
        Color closeTint = (closeRect.Contains(f.Pointer) ? JJade : JMuted) * alpha;
        JLine(close + new Vector2(Jpx(6), -Jpx(8)), close, closeTint, Jpx(2));
        JLine(close, close + new Vector2(Jpx(6), Jpx(8)), closeTint, Jpx(2));

        var clip = JGrowthReaderClip(bounds);
        var layout = JGrowthReaderLayout(f, data);
        jGrowthScroll = Math.Clamp(jGrowthScroll, 0, layout.Limit);
        JTraitClip(clip, f.Fit, () =>
        {
            foreach (var row in layout.Rows)
            {
                var para = row.Para;
                float y = row.Y, x = clip.X + Jpx(3);
                if (y > clip.Bottom || y + row.Header + row.Body < clip.Top) continue;
                if (para.Action is { } action)
                {
                    Color tint = row.Click.Contains(f.Pointer) ? JJade : JGold;
                    string label = JFit(jBody, action.Label, Jpx(26), Math.Max(1, clip.Width - (int)Jpx(12)));
                    JGrowthReaderText(label, x, y + row.Header * .59f, Jpx(26), tint * alpha, clip);
                    continue;
                }
                if (para.TrackRow)
                {
                    float size = Math.Min(Jpx(25), clip.Width / 13f);
                    int half = Math.Max(1, clip.Width / 2 - (int)Jpx(6));
                    JGrowthReaderText(JFit(jBody, para.Heading, size, half), x, y + row.Header * .55f, size, JPaper * alpha, clip);
                    string status = JFit(jBody, para.TrackStatus, size, half);
                    JGrowthReaderText(status, clip.Right - Jpx(5), y + row.Header * .55f, size, para.Tint * alpha, clip, 1);
                    JLine(x, y + row.Header, clip.Right - Jpx(4), y + row.Header, JMuted * (.2f * alpha));
                    continue;
                }
                if (para.Heading.Length > 0)
                {
                    float size = Jpx(26);
                    bool over = para.StoryChapter && row.Click.Contains(f.Pointer);
                    string heading = para.StoryChapter ? (jGrowthStoryOpen ? "-  " : "+  ") + para.Heading : para.Heading;
                    JGrowthReaderText(JFit(jBody, heading, size, Math.Max(1, clip.Width - (int)Jpx(10))),
                        x, y + row.Header * .59f, size, (over ? JJade : para.StoryChapter ? JGold : para.Tint) * alpha, clip);
                }
                if (row.BodyClip.Height <= 0) continue;
                for (int i = 0; i < para.Lines.Count; i++)
                {
                    float baseline = y + row.Header + Jpx(19 + i * 43);
                    if (para.StoryChapter && baseline + Jpx(26) * .57f > y + row.Header + row.Body) break;
                    JGrowthReaderText(para.Lines[i], x, baseline, Jpx(26), JInk * alpha, clip);
                }
            }
        });
        if (layout.Limit > 0)
        {
            float x = bounds.Right - Jpx(13);
            float height = Math.Max(Jpx(24), clip.Height * (clip.Height / (clip.Height + layout.Limit)));
            float top = clip.Top + (clip.Height - height) * (jGrowthScroll / layout.Limit);
            JLine(x, clip.Top, x, clip.Bottom, JMuted * (.18f * alpha));
            JLine(x, top, x, top + height, JJade * (.57f * alpha), Jpx(2));
        }
    }
}
