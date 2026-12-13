using System;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 成长页（G2）主文件：五个契约入口、只读快照、局部状态、意图派发与外部定向。
// 只组织这枚剑魂已经拥有的个人进度，不读世界击败标记，不写任何存档字段。
public partial class SoulUI
{
    // ===== 局部状态（全部 jGrowth 前缀，仅内存态） =====

    // 当前章节：0 六封印 / 1 剑位 / 2 魂芯 / 3 试炼。
    private static int jGrowthSection;
    // 六封印章节里当前选中的印索引，-1 表示只看总览；读面里显示对应封印详情。
    private static int jGrowthSeal = -1;
    // 读面的其余模式：旅程详情、外域留痕、剑位详情、魂芯详情。同一时刻读面只呈现一种。
    private static bool jGrowthJourneyOpen, jGrowthOuterOpen, jGrowthSlotOpen, jGrowthCoreOpen;
    // 读面滚动量（画布单位）。
    private static float jGrowthScroll;
    // 章回（记忆故事）展开标记：true 时读面里该章回按真实高度揭开。
    private static bool jGrowthStoryOpen;
    // 上次进入本页的剑魂身份，换魂时重置全部局部状态。
    private static string jGrowthSoul = "";
    // 剑位章节上次选中的剑位序号（0..9），魂芯章节上次选中的晶芯序号（0..5）。
    private static int jGrowthSlotPick, jGrowthCorePick;
    // 试炼章节上次选中的入口（0 生存 / 1 连战 / 2 精确御剑），-1 未选。
    private static int jGrowthTrialPick = -1;
    // 六封印各印的上次选中标记与读面位置（换印再回来时还原）。
    private static readonly bool[] jGrowthSealStory = new bool[6];
    private static readonly float[] jGrowthSealScroll = [0, 0, 0, 0, 0, 0];
    // 最近一次按下反馈：命中的意图种类、索引与按下时刻（动效用）。
    private static int jGrowthPressed = -1, jGrowthPressedIndex = -1;
    private static float jGrowthPressAt;
    // 读面展开度：from/to 的主景插值两端与时刻。0 完全收起，1 完全展开。
    private static float jGrowthPanelFrom, jGrowthPanelTo;
    private static float jGrowthPanelAt = -10f;
    // 章回展开度动画：展开与收起都从这里插值。
    private static float jGrowthStoryAt = -10f;

    // 读面是否开着（任意模式）。
    private static bool JGrowthReaderOpen => jGrowthSeal >= 0 || jGrowthJourneyOpen || jGrowthOuterOpen ||
        jGrowthSlotOpen || jGrowthCoreOpen;

    private static void JGrowthRememberSeal()
    {
        if (jGrowthSeal < 0) return;
        jGrowthSealScroll[jGrowthSeal] = jGrowthScroll;
        jGrowthSealStory[jGrowthSeal] = jGrowthStoryOpen;
    }

    // 关闭读面：清掉全部模式并把主景归心动画记下来。
    private static void JGrowthCloseReader()
    {
        JGrowthRememberSeal();
        jGrowthSeal = -1;
        jGrowthJourneyOpen = jGrowthOuterOpen = jGrowthSlotOpen = jGrowthCoreOpen = false;
        jGrowthStoryOpen = false;
        jGrowthScroll = 0;
        jGrowthPanelFrom = JGrowthPanelT;
        jGrowthPanelTo = 0;
        jGrowthPanelAt = JUiNow;
        if (!jAnimate) { jGrowthPanelFrom = 0; jGrowthPanelTo = 0; jGrowthPanelAt = -10f; }
        JGrowthInvalidate();
    }

    // 打开读面的某一模式：已是该模式则收起（点相同节点收起），否则切模式回到首段。
    private static void JGrowthOpenReader(bool journey, bool outer, bool slot, bool core, int sealIndex = -1, bool toggle = true)
    {
        bool same = journey ? jGrowthJourneyOpen : outer ? jGrowthOuterOpen :
            slot ? jGrowthSlotOpen : core ? jGrowthCoreOpen : jGrowthSeal >= 0;
        // 封印模式里再点同一枚印也收起；换印保留右框只换内文，由 JGrowthOpenSeal 自己处理。
        if (same && sealIndex < 0 && toggle)
        {
            JGrowthCloseReader();
            return;
        }
        JGrowthRememberSeal();
        bool switchingMode = !JGrowthReaderOpen;
        jGrowthSeal = sealIndex;
        jGrowthJourneyOpen = journey;
        jGrowthOuterOpen = outer;
        jGrowthSlotOpen = slot;
        jGrowthCoreOpen = core;
        jGrowthScroll = 0;
        jGrowthStoryOpen = false;
        if (switchingMode)
        {
            jGrowthPanelFrom = JGrowthPanelT;
            jGrowthPanelTo = 1;
            jGrowthPanelAt = JUiNow;
            if (!jAnimate) { jGrowthPanelFrom = 1; jGrowthPanelTo = 1; jGrowthPanelAt = -10f; }
        }
        JGrowthInvalidate();
    }

    // ===== 读面展开度 =====

    // 当前插值出的读面展开度 0..1。动效关掉直接终值。
    private static float JGrowthPanelT
    {
        get
        {
            if (!jAnimate) return jGrowthPanelTo;
            if (jGrowthPanelFrom == jGrowthPanelTo) return jGrowthPanelTo;
            float t = JUiElapsed(jGrowthPanelAt, .19f);
            return MathHelper.Lerp(jGrowthPanelFrom, jGrowthPanelTo, JOut(t));
        }
    }

    // ===== 只读快照：一帧构建一次，绘制与命中共用 =====

    // 快照过期时刻（按 GameUpdateCount），同帧复用，选中或章节变化立即失效。
    private static ulong jGrowthStamp;
    private static JGrowthSnapshot jGrowthCache;

    // 快照：布局所需的所有只读事实。几何按当帧内容矩形现算，这里只放数据。
    private sealed class JGrowthSnapshot
    {
        public SoulItem Soul;
        public SoulJourneyObjective Journey;
        // 六印的当前阶段与计数视图（0..5），快照时读一次，防止帧中数据漂移。
        public CurseStage[] Stages = new CurseStage[6];
        public SoulBossUnlockView[] Views = new SoulBossUnlockView[6];
        // 外域留痕：公爵与鹿角怪是否在 soul.Seals 有记录。
        public bool DukeRecorded, DeerRecorded;
        // 剑位开放数与下一剑位（0..10；10 表示全部解封，不再高亮）。
        public int SlotsOpen, NextSlot;
        // 魂芯：低六位拥有数与首个可补办索引（-1 无）。
        public int CoresOwned, RecoverableCore;
        // 试炼资格与背包魂芯状态在命中时现读，不进快照。
        public bool TrialsAllowed;
        // 当前选中印的章回（无选中为 null）。
        public SoulMemoryChapter Chapter;
    }

    // 构建或取回同帧快照。所有读取入口都走这里，保证绘制与命中看到同一份数据。
    private static JGrowthSnapshot JGrowthData(SoulItem soul)
    {
        if (jGrowthCache != null && jGrowthStamp == Main.GameUpdateCount &&
            ReferenceEquals(jGrowthCache.Soul, soul)) return jGrowthCache;
        var data = new JGrowthSnapshot { Soul = soul, Journey = SoulJourney.Read(soul) };
        for (int i = 0; i < 6; i++)
        {
            var curse = (SoulCurse)i;
            data.Stages[i] = soul.Curse(curse);
            data.Views[i] = SoulBossUnlocks.Read(soul, curse);
        }
        data.DukeRecorded = (soul.Seals & SoulCurses.Duke) != 0;
        data.DeerRecorded = (soul.Seals & SoulCurses.Deer) != 0;
        data.SlotsOpen = soul.Attached ? soul.Capacity : 0;
        data.NextSlot = Math.Clamp(data.SlotsOpen, 0, 10);
        data.CoresOwned = System.Numerics.BitOperations.PopCount((uint)(soul.Cores & 63));
        data.RecoverableCore = SoulProgress.RecoverableCore(soul);
        data.TrialsAllowed = soul.Attached && soul.Awakened;
        data.Chapter = jGrowthSeal >= 0 ? SoulMemoryStories.Read(data.Views[jGrowthSeal]) : null;
        jGrowthCache = data;
        jGrowthStamp = Main.GameUpdateCount;
        return data;
    }

    // 选中、章节或剑魂变化时使快照失效（下一帧重建）。
    private static void JGrowthInvalidate() => jGrowthCache = null;

    // ===== 五入口之一：ResetJGrowth。只在关闭或换魂时由主控调用 =====

    private static void ResetJGrowth()
    {
        // 主会话在接收 pendingSealFocus 之后才调这里，所以不清外部定向，防止覆盖请求。
        jGrowthSection = 0;
        jGrowthSeal = -1;
        jGrowthJourneyOpen = jGrowthOuterOpen = jGrowthSlotOpen = jGrowthCoreOpen = false;
        jGrowthScroll = 0;
        jGrowthStoryOpen = false;
        jGrowthSoul = "";
        jGrowthSlotPick = jGrowthCorePick = 0;
        jGrowthTrialPick = -1;
        Array.Clear(jGrowthSealStory);
        Array.Clear(jGrowthSealScroll);
        jGrowthPressed = jGrowthPressedIndex = -1;
        jGrowthPanelFrom = jGrowthPanelTo = 0;
        jGrowthPanelAt = jGrowthStoryAt = -10f;
        JGrowthInvalidate();
    }

    // 换魂检测：身份不同则清空（不清 pendingSealFocus，外部定向指向同一把剑魂）。
    private static void JGrowthEnsureSoul(SoulItem soul)
    {
        if (soul.SoulId == jGrowthSoul) return;
        bool firstVisit = jGrowthSoul.Length == 0;
        int seal = jGrowthSeal;
        ResetJGrowth();
        jGrowthSoul = soul.SoulId;
        // 首次进入时保留外部定向打开的章；页间换魂则回到总览。
        if (firstVisit && seal >= 0) jGrowthSeal = seal;
    }

    // ===== 外部定向：G1 写入的 pendingSealFocus，0..5 有效时优先打开对应章 =====

    // 每帧开头消费一次。返回 true 表示消费了定向。
    private static bool JGrowthTakeFocus()
    {
        if (pendingSealFocus < 0 || pendingSealFocus > 5) return false;
        int focus = pendingSealFocus;
        pendingSealFocus = -1;
        jGrowthSection = 0;
        JGrowthOpenSeal(focus, animate: false, toggle: false);
        return true;
    }

    // 打开一枚印（定向或点击共用）：读面切到封印模式。
    private static void JGrowthOpenSeal(int index, bool animate, bool toggle = true)
    {
        if (jGrowthSeal == index)
        {
            if (toggle) JGrowthCloseReader();
            return;
        }
        JGrowthRememberSeal();
        bool opening = !JGrowthReaderOpen;
        jGrowthJourneyOpen = jGrowthOuterOpen = jGrowthSlotOpen = jGrowthCoreOpen = false;
        jGrowthSeal = index;
        jGrowthScroll = jGrowthSealScroll[index];
        jGrowthStoryOpen = jGrowthSealStory[index];
        jGrowthStoryAt = -10f;
        if (opening)
        {
            jGrowthPanelFrom = JGrowthPanelT;
            jGrowthPanelTo = 1;
            jGrowthPanelAt = JUiNow;
            if (!animate) { jGrowthPanelFrom = 1; jGrowthPanelAt = -10f; }
        }
        JGrowthInvalidate();
    }

    // ===== 意图派发：命中层只产出意图，这里统一执行 =====

    // 意图种类。数值即 jGrowthPressed 的取值，动效层据此选反馈。
    private const int JGNone = 0, JGSeal = 1, JGSection = 2, JGJourney = 3, JGStory = 4,
        JGSlot = 5, JGCore = 6, JGCoreAction = 7, JGTrial = 8, JGKing = 9, JGClose = 10,
        JGOuter = 11, JGReader = 12;

    private readonly record struct JGrowthIntent(int Kind, int Index);

    // 执行一条意图。返回 true 表示动作成立（输入层据此返回 true）。
    private static bool JGrowthApply(in JGrowthIntent intent, SoulItem soul, JGrowthSnapshot data)
    {
        switch (intent.Kind)
        {
            case JGSeal:
                JGrowthOpenSeal(intent.Index, animate: jAnimate);
                return true;
            case JGOuter:
                // 外域留痕：读面切到留痕模式，列出公爵与鹿角怪两项真实状态。
                JGrowthOpenReader(false, true, false, false);
                return true;
            case JGSection:
                if (jGrowthSection == intent.Index) return false;
                // 换章：收回读面并保留封印章的读面位置；试炼资格失效时清空试炼选中。
                jGrowthSection = intent.Index;
                JGrowthCloseReader();
                if (!data.TrialsAllowed) jGrowthTrialPick = -1;
                JGrowthInvalidate();
                return true;
            case JGJourney:
                return JGrowthJourney(soul, data);
            case JGStory:
                // 展开或收起章回；滚动钳回由读面层处理。
                jGrowthStoryOpen = !jGrowthStoryOpen;
                jGrowthStoryAt = JUiNow;
                JGrowthInvalidate();
                return true;
            case JGSlot:
                bool sameSlot = jGrowthSlotPick == intent.Index;
                jGrowthSlotPick = intent.Index;
                JGrowthOpenReader(false, false, true, false, toggle: sameSlot);
                jGrowthScroll = 0;
                return true;
            case JGCore:
                bool sameCore = jGrowthCorePick == intent.Index;
                jGrowthCorePick = intent.Index;
                JGrowthOpenReader(false, false, false, true, toggle: sameCore);
                jGrowthScroll = 0;
                return true;
            case JGCoreAction:
            {
                // 按下时再读一次，确认可补办索引与展示索引相同才执行，防止错领。
                int core = SoulProgress.RecoverableCore(soul);
                if (core < 0 || core != intent.Index) return false;
                SoulProgress.RequestCoreRecovery(soul);
                JGrowthInvalidate();
                return true;
            }
            case JGTrial:
                // 只切页，不启动或结束试炼；开始、退出、记录与成绩由原系统处理。
                jGrowthTrialPick = intent.Index;
                SelectPage(intent.Index switch
                {
                    1 => SoulUIPages.GauntletTrial,
                    2 => SoulUIPages.PrecisionTrial,
                    _ => SoulUIPages.SurvivalTrial
                });
                return true;
            case JGKing:
                // 史莱姆王路径：在场推进对话，不在场可召唤则请求开始。
                return JGrowthKing(soul);
            case JGClose:
                JGrowthCloseReader();
                return true;
            case JGReader:
                // 旅程行「查看详情」：读面切到旅程模式。
                JGrowthOpenReader(true, false, false, false);
                return true;
            default:
                return false;
        }
    }

    // 旅程动作六类。点击时再读一次，Key 变化则只刷新不执行，防止错领。
    private static bool JGrowthJourney(SoulItem soul, JGrowthSnapshot data)
    {
        var fresh = SoulJourney.Read(soul);
        if (fresh.Key != data.Journey.Key) { JGrowthInvalidate(); return true; }
        switch (fresh.Action)
        {
            case JourneyAction.Attachment:
                return JGrowthKing(soul);
            case JourneyAction.Hosting:
                // 沿用旅程既有操作：定位剑阵并进入寄宿模式、按主攻过滤、滚动归零。
                LocateInJiansu();
                jiansuHosting = true;
                jiansuLibraryFilter = 1;
                jiansuLibraryScroll = 0;
                return true;
            case JourneyAction.Core:
            {
                int core = SoulProgress.RecoverableCore(soul);
                if (core < 0) return false;
                SoulProgress.RequestCoreRecovery(soul);
                JGrowthInvalidate();
                return true;
            }
            case JourneyAction.Seals:
                // 有具体印则打开对应章，否则回六印总览；不把邪恶 Boss 硬绑到单个目标。
                jGrowthSection = 0;
                if (fresh.Curse is { } curse) JGrowthOpenSeal((int)curse, animate: jAnimate, toggle: false);
                else
                {
                        JGrowthCloseReader();
                }
                JGrowthInvalidate();
                return true;
            case JourneyAction.Catalogue:
                // 零值沿用全图鉴路径。
                OpenWeaponCatalogue(fresh.ItemType);
                return true;
            case JourneyAction.Environments:
                // 只切页，不替玩家切换领域。
                SelectPage(SoulUIPages.Environments);
                return true;
            default:
                return false;
        }
    }

    // 史莱姆王路径：在场则推进对话，不在场且可召唤则请求开始。禁用状态写实际原因。
    private static bool JGrowthKing(SoulItem soul)
    {
        NPC king = AttachmentStory.FindKing(Main.LocalPlayer, soul.SoulId);
        if (king != null)
        {
            // 在场：ai[2] > 0 是归位状态，只看旅程不再推进；否则推进到下一句或接受祝福。
            if ((int)king.ai[2] > 0) return false;
            AttachmentStory.RequestAdvance(king);
            JGrowthInvalidate();
            return true;
        }
        if (soul.KingMemory) return false;
        if (!AttachmentStory.CanStart(Main.LocalPlayer, soul))
        {
            DomainNote(false, AttachmentStory.Requirement(Main.LocalPlayer, soul));
            return true;
        }
        AttachmentStory.RequestStart(soul);
        JGrowthInvalidate();
        return true;
    }

    // ===== 五入口之二：InputJGrowth。命中层产出意图，同次只走一条分支 =====

    private static bool InputJGrowth(SoulItem soul, JPageFrame f)
    {
        JGrowthEnsureSoul(soul);
        JGrowthTakeFocus();
        var data = JGrowthData(soul);
        Point p = f.Pointer;

        // 滚轮：只在读面展开且指针落在读面里时滚正文，每档约 96 显示像素。
        if (f.Wheel != 0 && JGrowthReaderOpen && JGrowthReaderBounds(f).Contains(p))
        {
            float limit = JGrowthReaderLimit(f, data);
            jGrowthScroll = Math.Clamp(jGrowthScroll - f.Wheel / 120f * Jpx(96), 0, limit);
            return true;
        }

        if (!f.Left && !f.Right)
        {
            if (jGrowthPressed >= 0) { jGrowthPressed = jGrowthPressedIndex = -1; }
            return false;
        }
        // 右键不绑定动作，只消费。
        if (f.Right) return true;

        // 命中顺序：读面（最上）→ 旅程行 → 二级导航 → 主景节点（六印/剑位/魂芯/试炼）。
        bool inReader = JGrowthReaderOpen && JGrowthReaderBounds(f).Contains(p);
        var intent = inReader ? JGrowthReaderHit(f, data) : JGrowthViewHit(f, data);
        if (inReader && intent == null) return true;
        if (intent == null) return false;
        // 按下反馈记录：动效层读 jGrowthPressed / jGrowthPressedIndex / jGrowthPressAt。
        jGrowthPressed = intent.Value.Kind;
        jGrowthPressedIndex = intent.Value.Index;
        jGrowthPressAt = JUiNow;
        return JGrowthApply(intent.Value, soul, data);
    }

    // ===== 五入口之三：ExitJGrowth。每次只退一层：展开的章回 → 读面 → 交外层 =====

    private static bool ExitJGrowth()
    {
        if (jGrowthStoryOpen)
        {
            jGrowthStoryOpen = false;
            jGrowthStoryAt = JUiNow;
            JGrowthInvalidate();
            return true;
        }
        if (JGrowthReaderOpen)
        {
            JGrowthCloseReader();
            return true;
        }
        // 读面之外没有本页的层，交外层历史。
        return false;
    }

    // ===== 五入口之五：HintJGrowth。只给当前层一句简短操作提示 =====

    private static string HintJGrowth()
    {
        if (jGrowthStoryOpen) return "Esc 收起这一段记忆";
        // 读面的收起方式随打开它的入口而异：封印、剑位、晶芯再点同一个节点即可收起；旅程与外域只有收起箭头。
        if (JGrowthReaderOpen) return jGrowthSeal >= 0 ? "点同一枚印或收起箭头关闭 · 滚轮翻阅"
            : jGrowthSlotOpen ? "点同一个剑位或收起箭头关闭 · 滚轮翻阅"
            : jGrowthCoreOpen ? "点同一枚晶芯或收起箭头关闭 · 滚轮翻阅"
            : "点收起箭头关闭 · 滚轮翻阅";
        if (jGrowthSection == 0) return "点一枚封印查看它的记忆";
        if (jGrowthSection == 1) return "点一个剑位查看解封条件";
        if (jGrowthSection == 2) return "点一枚晶芯查看融入状态";
        return "";
    }
}
