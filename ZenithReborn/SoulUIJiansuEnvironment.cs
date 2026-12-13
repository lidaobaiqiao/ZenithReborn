using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 环境页（宽屏新版）的主文件：五个契约入口、每帧快照、查找与图鉴定向进入的同步，
// 以及全页唯一的写操作（展开领域、恢复自然、常驻开关）。
// 长卷与顶栏布局在 SoulUIJiansuEnvironmentScroll.cs，摘要、详解与按钮在 SoulUIJiansuEnvironmentReader.cs，
// 画景兜底在 SoulUIJiansuEnvironmentScene.cs。旧界面与紧凑档仍走 EnvironmentUI.DrawEnvironments。
public partial class SoulUI
{
    // 本帧快照：缓存键含魂、帧号、自然掩码、查找词和查阅焦点；数据变化即刷，
    // 不能只按帧号缓存输入操作之后的状态（点选、切领域都会改 environmentFocus 或存档字段）。
    private sealed class JEnvFrame
    {
        public SoulItem Soul;
        public uint Tick;
        public string Query = "";
        public int Natural;
        public E Focus, Reading;
        public EnvironmentAttributeDefinition[] Hits = Array.Empty<EnvironmentAttributeDefinition>();
        public int Collection, Blessings, Slots;
        public E Domain;
        // 暂停时 GameUpdateCount 可能不变；是否正手持不跟快照帧号缓存。
        public bool Held => Soul != null &&
            ReferenceEquals(Soul, Main.LocalPlayer.GetModPlayer<EnvironmentPlayer>().Held);
    }

    private static JEnvFrame jEnvFrame;
    private static int jEnvPrevCollection = -1;   // 上一次快照的收藏掩码，用来发现新收藏并触发画景初见
    private static bool jEnvFocusInit;            // 本次打开页面后是否已确定过默认查阅（切图鉴不复位）

    // 查找生效前的页内阅读状态，清空查找时原样还原。
    private sealed record JEnvSearch(E Focus, bool Reader, bool Help, int ReaderScroll, int StripScroll);
    private static JEnvSearch jEnvSearch;
    private static string jEnvQueryForStrip = "";

    // 页内临时状态：阅读层、长卷滚动与各项动效的起点时刻。
    private static bool jEnvReaderOpen, jEnvHelpOpen;
    private static int jEnvReaderScroll, jEnvBeforeHelp, jEnvStripScroll;
    private static float jEnvScrollFrom, jEnvScrollAt = -10f, jEnvScrollSpan = .16f;
    private static E jEnvSelectedFrom, jEnvHoverId, jEnvReveal, jEnvRingId, jEnvDiamondId;
    private static float jEnvSelectedAt = -10f, jEnvReaderAt = -10f, jEnvHoverAt = -10f,
        jEnvRingAt = -10f, jEnvDiamondAt = -10f, jEnvCountAt = -10f, jEnvPressAt = -10f;
    private static Matrix jEnvFit;        // 本帧裁剪矩阵，阅读层正文裁剪用

    // 页内操作意图：只有主文件的 ApplyJEnvIntent 允许落笔存档，Draw 与布局只负责汇报。
    private enum JEnvKind { None, Select, Reader, Help, Close, Domain, Restore, Blessing, Catalogue, Search, Clear, Home, Arrow, View }
    private readonly record struct JEnvIntent(JEnvKind Kind, E Env = E.None, int Value = 0, int Limit = 0);

    // 本帧快照。重建前统一执行一次 RegisterEnvironments（禁止在图标循环里、禁止额外发包）。
    private static JEnvFrame JEnvSnapshot(SoulItem soul)
    {
        string query = JQuery(SoulUIPages.Environments).Trim();
        int natural = soul == null ? 0 : Main.LocalPlayer.GetModPlayer<EnvironmentPlayer>().NaturalMask;
        int focus = environmentFocus;
        if (jEnvFrame != null && ReferenceEquals(jEnvFrame.Soul, soul) && jEnvFrame.Tick == Main.GameUpdateCount &&
            jEnvFrame.Query == query && jEnvFrame.Natural == natural && (int)jEnvFrame.Focus == focus)
            return jEnvFrame;
        soul?.RegisterEnvironments();
        var frame = jEnvFrame ??= new JEnvFrame();
        frame.Soul = soul;
        frame.Tick = Main.GameUpdateCount;
        frame.Query = query;
        frame.Natural = natural;
        frame.Focus = (E)Math.Clamp(focus, 1, 21);
        frame.Collection = soul?.EnvironmentCollection ?? 0;
        frame.Blessings = soul?.EnvironmentBlessings ?? 0;
        frame.Slots = EnvironmentRules.BlessingSlots(frame.Collection);
        frame.Domain = soul?.DomainEnvironment ?? E.None;
        frame.Hits = query.Length == 0 ? EnvironmentAttributes.All.ToArray()
            : EnvironmentAttributes.All.Where(d => HasText(d.Name, query) || d.Traits.Any(t => HasText(t, query))).ToArray();
        // 新收藏：让画景组播一次初见，一次只认最早解锁的一境。
        if (jEnvPrevCollection >= 0 && frame.Collection != jEnvPrevCollection)
        {
            int fresh = frame.Collection & ~jEnvPrevCollection & EnvironmentRules.All;
            RecordJRealmDiscovery(soul, fresh);
        }
        jEnvPrevCollection = frame.Collection;
        // 图鉴指定目标：清掉旧筛选备份，让目标进入可见区并优先打开详解，随后消费标志。
        if (revealEnvironment && EnvironmentAttributes.TryGet(frame.Focus, out _))
        {
            jEnvSearch = null;
            jEnvReaderOpen = true;
            jEnvHelpOpen = false;
            jEnvReaderScroll = 0;
            jEnvReveal = frame.Focus;
            jEnvFocusInit = true; // 定向入口优先于首次进入时的默认环境。
            revealEnvironment = false;
        }
        if (!jEnvFocusInit)
        {
            // 默认查阅：已展开领域优先，其次自然掩码首个，最后退回森林。
            E home = frame.Domain != E.None && EnvironmentRules.Has(frame.Collection, frame.Domain) ? frame.Domain
                : EnvironmentAttributes.All.FirstOrDefault(d => EnvironmentRules.Has(natural, d.Id))?.Id ?? E.Forest;
            environmentFocus = (int)home;
            frame.Focus = home;
            jEnvReveal = home;
            jEnvFocusInit = true;
        }
        // 查找把焦点挤出命中时，取首个命中作临时阅读，不改 environmentFocus。
        bool temp = frame.Hits.All(d => d.Id != frame.Focus);
        frame.Reading = temp ? frame.Hits.FirstOrDefault()?.Id ?? E.None : frame.Focus;
        return frame;
    }

    // 查找与页内阅读状态的同步：首个非空词出现时记住原状态，清空时原样还原。
    private static void JEnvSyncSearch(JEnvFrame frame)
    {
        bool active = frame.Query.Length > 0;
        if (active && jEnvSearch == null)
        {
            jEnvSearch = new(frame.Focus, jEnvReaderOpen, jEnvHelpOpen, jEnvReaderScroll, jEnvStripScroll);
            jEnvReaderOpen = jEnvHelpOpen = false;
            jEnvReaderScroll = 0;
        }
        if (active && jEnvQueryForStrip != frame.Query)
        {
            jEnvQueryForStrip = frame.Query;
            jEnvReveal = frame.Reading;
        }
        else if (!active && jEnvSearch != null)
        {
            var back = jEnvSearch;
            jEnvSearch = null;
            jEnvQueryForStrip = "";
            environmentFocus = (int)back.Focus;
            jEnvReaderOpen = back.Reader;
            jEnvHelpOpen = back.Help;
            jEnvReaderScroll = back.ReaderScroll;
            jEnvScrollFrom = jEnvStripScroll = back.StripScroll;
            jEnvScrollAt = -10f;
            jEnvFrame = null; // 焦点变了，让下一次快照立即重建
        }
    }

    // 页面绘制、点击和快捷键都先同步搜索，再读同一个有效查阅目标。
    private static JEnvFrame JEnvRead(SoulItem soul)
    {
        JEnvSyncSearch(JEnvSnapshot(soul));
        return JEnvSnapshot(soul);
    }

    // 图鉴定向进入：把目标滚成长卷起点。输入与绘制各自调一次，消费后即失效。
    private static void JEnvApplyReveal(JEnvFrame frame, JEnvStrip strip)
    {
        if (jEnvReveal == E.None) return;
        int index = Array.FindIndex(frame.Hits, d => d.Id == jEnvReveal);
        if (index >= 0)
        {
            jEnvScrollFrom = jEnvStripScroll = Math.Clamp(index - strip.Columns / 2, 0, strip.MaxStart);
            jEnvScrollAt = -10f;
        }
        jEnvReveal = E.None;
    }

    // 长卷滚动动画：记录起点与时刻，实际位移由 JEnvScrollNow 采样。
    private static void JEnvScrollBy(int items, float span, int max)
    {
        int target = Math.Clamp(jEnvStripScroll + items, 0, max);
        if (target == jEnvStripScroll) return;
        jEnvScrollFrom = JEnvScrollNow();
        jEnvStripScroll = target;
        jEnvScrollAt = JUiNow;
        jEnvScrollSpan = span;
    }

    private static float JEnvScrollNow() =>
        jEnvScrollFrom + (jEnvStripScroll - jEnvScrollFrom) * JOut(JUiElapsed(jEnvScrollAt, jEnvScrollSpan));

    // 环境图标贴图：只在确定有此环境时索引，None 永不进来。
    private static Texture2D JEnvIcon(E id) => TextureAssets.Item[EnvironmentIcons[(int)id]].Value;

    // 统一应用页内意图。领域、恢复自然与常驻是本组唯一的写操作，全部在此落笔。
    private static void ApplyJEnvIntent(JEnvIntent intent, JEnvFrame frame)
    {
        switch (intent.Kind)
        {
            case JEnvKind.Select:
            {
                E id = intent.Env;
                if (id == frame.Reading)
                {
                    // 点当前项：切换详解，阅读滚动归零。
                    jEnvReaderOpen = !jEnvReaderOpen;
                    jEnvHelpOpen = false;
                    jEnvReaderScroll = 0;
                    jEnvReaderAt = JUiNow;
                }
                else
                {
                    // 点另一项：选中并回摘要；记下旧查阅供青玉线平移与图标压弹。
                    environmentFocus = (int)id;
                    jEnvReaderOpen = false;
                    jEnvHelpOpen = false;
                    jEnvReaderScroll = 0;
                    jEnvSelectedFrom = frame.Reading;
                    jEnvSelectedAt = JUiNow;
                }
                break;
            }
            case JEnvKind.Reader:
                jEnvReaderOpen = !jEnvReaderOpen;
                jEnvHelpOpen = false;
                jEnvReaderScroll = 0;
                jEnvReaderAt = JUiNow;
                break;
            case JEnvKind.Help:
                // 说明与详解共用一层：打开说明先记住正文位置，收起时还原。
                if (!jEnvHelpOpen)
                {
                    jEnvBeforeHelp = jEnvReaderOpen ? jEnvReaderScroll : -1;
                    if (!jEnvReaderOpen) jEnvReaderAt = JUiNow;
                    jEnvReaderOpen = jEnvHelpOpen = true;
                    jEnvReaderScroll = 0;
                }
                else
                {
                    jEnvHelpOpen = false;
                    jEnvReaderOpen = jEnvBeforeHelp >= 0;
                    jEnvReaderScroll = Math.Max(0, jEnvBeforeHelp);
                }
                break;
            case JEnvKind.Close:
                jEnvReaderOpen = false;
                jEnvHelpOpen = false;
                jEnvReaderScroll = 0;
                jEnvReaderAt = JUiNow;
                break;
            case JEnvKind.Domain:
            {
                // 已收集且异于当前领域才切换；成功再同步，并让双环回弹一次。
                E id = intent.Env;
                if (frame.Soul == null || !EnvironmentRules.Has(frame.Collection, id) || frame.Domain == id) break;
                jEnvPressAt = JUiNow;
                if (frame.Soul.SetEnvironmentDomain(id))
                {
                    Sync(frame.Soul);
                    jEnvFrame = null;
                    jEnvRingId = id;
                    jEnvRingAt = JUiNow;
                }
                break;
            }
            case JEnvKind.Restore:
                if (frame.Domain != E.None && frame.Soul != null)
                {
                    jEnvPressAt = JUiNow;
                    if (frame.Soul.SetEnvironmentDomain(E.None)) { Sync(frame.Soul); jEnvFrame = null; }
                }
                break;
            case JEnvKind.Blessing:
            {
                E id = intent.Env;
                if (frame.Soul == null || !EnvironmentRules.Has(frame.Collection, id)) break;
                jEnvPressAt = JUiNow;
                if (frame.Soul.ToggleEnvironmentBlessing(id))
                {
                    Sync(frame.Soul);
                    jEnvFrame = null;
                    jEnvDiamondId = id;
                    jEnvDiamondAt = JUiNow;
                    jEnvCountAt = JUiNow;
                }
                else
                {
                    // 满额失败：沿用既有反馈文案，约 180 帧后消失；不自动踢掉其他常驻。
                    feedback = "常驻名额不足；收集更多环境，或取消一个已选机制。";
                    feedbackUntil = Main.GameUpdateCount + 180;
                }
                break;
            }
            case JEnvKind.Catalogue:
                OpenRegionCatalogue(intent.Env);
                break;
            case JEnvKind.Search:
                StartJSearch();
                break;
            case JEnvKind.Clear:
                ChangeJQuery(SoulUIPages.Environments, "");
                break;
            case JEnvKind.Home:
            {
                // 回到所在：只改查阅目标，不解除领域、不动收藏。
                E home = frame.Domain != E.None && EnvironmentRules.Has(frame.Collection, frame.Domain) ? frame.Domain
                    : EnvironmentAttributes.All.FirstOrDefault(d => EnvironmentRules.Has(frame.Natural, d.Id))?.Id ?? E.Forest;
                if (frame.Query.Length > 0)
                {
                    jEnvSearch = null;
                    jEnvQueryForStrip = "";
                    ChangeJQuery(SoulUIPages.Environments, "");
                }
                environmentFocus = (int)home;
                jEnvReveal = home;
                jEnvReaderOpen = jEnvHelpOpen = false;
                jEnvReaderScroll = 0;
                jEnvSelectedFrom = frame.Reading;
                jEnvSelectedAt = JUiNow;
                break;
            }
            case JEnvKind.Arrow:
                // 翻段：按可见数减一移动，235ms 跟上。
                JEnvScrollBy(intent.Value, .235f, intent.Limit);
                break;
            case JEnvKind.View:
                BeginJRealmView(frame.Soul, JEnvViewTarget(frame), true);
                break;
        }
    }

    // 环境页输入。滚轮按层分配；左键按阅读层动作、阅读层、图景、操作行、长卷、查找的顺序命中；
    // 右键清空只认查找框与无结果区。没命中的按下交回公共层（顶栏）。
    private static bool InputJEnvironment(SoulItem soul, JPageFrame f)
    {
        if (soul == null) return false;
        var frame = JEnvRead(soul);
        var areas = JEnvLayout(f);
        var strip = JEnvStripLayout(frame, areas);
        JEnvApplyReveal(frame, strip);
        strip = JEnvStripLayout(frame, areas);
        if (JTyping || Main.blockInput) return true; // 输入进行中只绘制输入串，不触发任何动作。
        if (f.Wheel != 0)
        {
            int ticks = Math.Clamp(Math.Abs(f.Wheel) / 120, 1, 2);
            var reader = JEnvReaderRect(areas);
            if (jEnvReaderOpen && (jEnvHelpOpen || frame.Hits.Length > 0) && reader.Contains(f.Pointer))
            {
                // 层内滚轮只给正文。
                var plan = JEnvReaderBody(frame, JEnvBodyView(reader), false);
                jEnvReaderScroll = Math.Clamp(jEnvReaderScroll - Math.Sign(f.Wheel) * ticks * (int)Jpx(84), 0, plan.Limit);
            }
            else if (areas.Strip.Contains(f.Pointer) || areas.StripTitle.Contains(f.Pointer))
                JEnvScrollBy(-Math.Sign(f.Wheel) * ticks, .16f, strip.MaxStart);
            else return false;
            return true;
        }
        if (!f.Left && !f.Right) return false;
        if (f.Right)
        {
            // 右键清空：只认查找框与无结果区。
            bool empty = frame.Hits.Length == 0;
            if (frame.Query.Length > 0 &&
                (JEnvSearchRect(areas).Contains(f.Pointer) ||
                 empty && (areas.Strip.Contains(f.Pointer) || areas.StripTitle.Contains(f.Pointer))))
            {
                ChangeJQuery(SoulUIPages.Environments, "");
                return true;
            }
            return false;
        }
        if (jEnvReaderOpen && (jEnvHelpOpen || frame.Hits.Length > 0))
        {
            var (intent, hit) = JEnvReaderHit(frame, areas, f.Pointer);
            if (hit)
            {
                if (intent.Kind != JEnvKind.None) ApplyJEnvIntent(intent, frame);
                return true;
            }
        }
        // 图景空白收起阅读层。
        if (jEnvReaderOpen && areas.Scene.Contains(f.Pointer))
        {
            ApplyJEnvIntent(new JEnvIntent(JEnvKind.Close), frame);
            return true;
        }
        // 操作行（阅读层收起时按钮在画景下方）。
        {
            var (act, actHit) = JEnvActionsHit(frame, areas, f.Pointer);
            if (actHit)
            {
                if (act.Kind != JEnvKind.None) ApplyJEnvIntent(act, frame);
                return true;
            }
        }
        // 长卷条目与翻段箭头。
        {
            var (intent, hit) = JEnvStripHit(strip, frame, areas, f.Pointer);
            if (hit)
            {
                if (intent.Kind != JEnvKind.None) ApplyJEnvIntent(intent, frame);
                return true;
            }
        }
        // 查找入口。
        if (JEnvSearchRect(areas).Contains(f.Pointer))
        {
            ApplyJEnvIntent(new JEnvIntent(JEnvKind.Search), frame);
            return true;
        }
        return false;
    }

    // Esc 层序：输入焦点（公共层）→ 说明 → 详解 → 非空查询（公共层）→ 返回 false 交外层。
    private static bool ExitJEnvironment()
    {
        if (JTyping || Main.blockInput) return false;
        if (jEnvHelpOpen)
        {
            jEnvHelpOpen = false;
            jEnvReaderOpen = jEnvBeforeHelp >= 0;
            jEnvReaderScroll = Math.Max(0, jEnvBeforeHelp);
            return true;
        }
        if (jEnvReaderOpen)
        {
            jEnvReaderOpen = false;
            jEnvReaderScroll = 0;
            jEnvReaderAt = JUiNow;
            return true;
        }
        return false;
    }

    // 关闭剑魂或换魂时由主控调用：只清页内临时状态，不动 environmentFocus 与存档。
    private static void ResetJEnvironment()
    {
        jEnvFrame = null;
        jEnvPrevCollection = -1;
        jEnvFocusInit = false;
        jEnvSearch = null;
        jEnvQueryForStrip = "";
        jEnvReaderOpen = jEnvHelpOpen = false;
        jEnvReaderScroll = jEnvBeforeHelp = jEnvStripScroll = 0;
        jEnvScrollFrom = 0f;
        jEnvScrollAt = jEnvScrollSpan = -10f;
        jEnvScrollSpan = .16f;
        jEnvSelectedFrom = jEnvHoverId = jEnvReveal = jEnvRingId = jEnvDiamondId = E.None;
        jEnvSelectedAt = jEnvReaderAt = jEnvHoverAt = jEnvRingAt = jEnvDiamondAt = jEnvCountAt = jEnvPressAt = -10f;
    }

    // 底栏提示：优先级低于公共反馈（ Books 已先画 feedback），只给一条当前动作。
    private static string HintJEnvironment()
    {
        if (JTyping) return "";
        if (jEnvHelpOpen) return "Esc 收起规则说明 · 说明与详解共用一层";
        if (jEnvReaderOpen) return "Esc 收起详解 · 滚轮阅读正文";
        var frame = jEnvFrame;
        if (frame != null && frame.Query.Length > 0)
            return $"匹配 {frame.Hits.Length} 项 · Esc 清空查找 · 右键查找框清空";
        return "滚轮浏览 · 选择环境查阅 · 按住 O 观境 · Ctrl+F 查找";
    }

    // 搜索、详解或观境时不夺取画面。新境的初见等回到该项的正常读面。
    private static bool JEnvCanReveal(E id) => !JTyping && !Main.blockInput && !jEnvReaderOpen && !jEnvHelpOpen &&
        !JRealmViewing && jEnvFrame != null && jEnvFrame.Query.Length == 0 && jEnvFrame.Reading == id;

    // 搜索可临时改变查阅，但没有命中就没有观境目标；背景兜底不等于可观赏。
    private static E JEnvViewTarget(JEnvFrame frame) =>
        frame.Hits.Length != 0 && JRealmSummaryAlpha(frame.Reading) >= .999f ? frame.Reading : E.None;

    // 环境页绘制：景物已由 DrawJBook 统一铺满全屏，这里接着画顶栏、题名、摘要、操作行与长卷，最后阅读层压在右侧。
    private static void DrawJEnvironment(SoulItem soul, JPageFrame f)
    {
        if (soul == null || jOpacity <= .001f) return;
        var frame = JEnvRead(soul);
        var areas = JEnvLayout(f);
        var strip = JEnvStripLayout(frame, areas);
        JEnvApplyReveal(frame, strip);
        strip = JEnvStripLayout(frame, areas);
        jEnvFit = f.Fit;
        DrawJEnvHeader(frame, areas);
        if (frame.Hits.Length > 0)
        {
            DrawJEnvTitle(frame, areas);
            DrawJEnvSummary(frame, areas);
            DrawJEnvActions(frame, areas);
        }
        DrawJEnvStripTitle(frame, areas, strip);
        DrawJEnvStrip(strip, frame, areas);
        if (jEnvReaderOpen && (jEnvHelpOpen || frame.Hits.Length > 0)) DrawJEnvReader(frame, areas);
        int index = JEnvStripIndexAt(strip, areas.Strip, frame.Hits.Length, f.Pointer);
        E hover = index < 0 ? E.None : frame.Hits[index].Id;
        if (hover != jEnvHoverId)
        {
            jEnvHoverId = hover;
            jEnvHoverAt = JUiNow;
        }
    }
}
