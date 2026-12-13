using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 剑宿「图鉴 · 剑阁」页（宽屏新版）的统一状态：快照、意图、导航、排序过滤与阅读位置。
// 架体与工具行的布局、绘制在 SoulUIJiansuCatalogueShelf.cs；剑籍读面的排布与绘制在
// SoulUIJiansuCatalogueShelf 的姊妹文件 SoulUIJiansuCatalogueReader.cs。
// 旧版字段（weaponScope、weaponEra、catalogueFamily、catalogueRegion、catalogueType、
// weaponFocus、revealWeapon）继续由 SoulUIWeaponCatalogue.cs 管理，这里按同样的口径直接读写；
// WeaponCatalogue.cs 的名册数据只读，不提供任何取回、生成或伪造收藏的入口。
public partial class SoulUI
{
    // ---------- 页面状态 ----------

    private static bool jCatOpen;             // 剑籍是否处于展开状态（旧版默认选第一条的逻辑不搬过来）
    private static bool jCatReaderOpen;       // 剑籍滑入动效的目标状态
    private static float jCatReaderAt = -100f; // 剑籍滑入 / 收起动效的起点时刻
    private static float jCatSwapAt = -100f;  // 开着剑籍换剑时，内容换入动效的起点
    private static int jCatReaderScroll;      // 剑籍正文的滚动量（画布单位）
    private static string jCatFullKey = "";   // 当前展开的「完整规则」段 Key，空串表示全部收起
    private static int jCatColour;            // 玩家在合组内主动选择的颜色 type，0 表示未选
    private static float jCatColourAt = -100f; // 切色动效的起点时刻
    private static int jCatColourFrom;        // 切色前展示的颜色 type，用于交叉淡化
    private static int jCatScroll;            // 架体纵向滚动量（画布单位）
    private static int jCatScrollSave;        // 展开剑籍前的架体滚动量，收起时恢复
    private static int jCatMenu = -1;         // 打开的下拉序号：0 持有 1 阶段 2 种族 3 环境，-1 全关
    private static float jCatMenuAt = -100f;  // 下拉展开动效的起点
    private static int jCatMenuScroll;        // 下拉列表自身的滚动量

    // ---------- 跨页与搜索协同 ----------

    private static int jCatLastRegion = -1; // 上一帧的区域筛选（按枚举整数记），值变化即清理一次
    private static int jCatLastExternal;      // 上一帧的外部精确 type（catalogueType），变化即清主动选色
    private static string jCatWord = "";      // 查找生效中上一次的词，用来识别「换了一个词」
    private static JCatSearchSave jCatSearchSave; // 开始查找时记录的阅读位置，清空查找时恢复
    private sealed record JCatSearchSave(int Number, int Scroll, int Colour, bool Open);
    private static float jCatEnterAt = -100f; // 入页时刻，逐行落架动效从它起算
    private static int jCatSeenPage = -1;     // 上一帧所在页面，识别入页

    // ---------- 锚点与滚动请求 ----------

    private static (int Number, float Held) jCatPendingAnchor; // 展开剑籍时的重排锚点：Number 与点击前行顶相对视口顶的距离
    private static int jCatCenterRequest = -1; // 跨页定位请求：把该 Number 的行滚到架体中部

    // ---------- 悬停与按压反馈 ----------

    private static int jCatHoverNumber = -1, jCatPrevHover = -1;
    private static float jCatHoverAt = -100f, jCatPrevHoverAt = -100f;
    private static int jCatPressedNumber = -1;
    private static float jCatPressedAt = -100f;
    private static string jCatHint = "";      // 悬停时交底栏的全名提示，由架体绘制时写

    // ---------- 布局动效：每个 Number 记自己的位移、出生与离场 ----------

    private static readonly Dictionary<int, Vector2> jCatCenters = new();                       // 上一帧每个 Number 的架体局部圆心
    private static readonly Dictionary<int, (Vector2 From, float At, float Span)> jCatMove = new(); // 进行中的位移
    private static readonly Dictionary<int, float> jCatBorn = new();                            // 新出现项的淡入起点
    private static readonly Dictionary<int, (Vector2 At, float Time)> jCatGone = new();         // 离场项的屏幕位置与时刻
    private static int jCatLastColumns = -1;  // 上一帧列数，列数变化的重排用更长时值（开合重排 230ms）

    // ---------- 意图 ----------

    private enum JCatIntentKind
    {
        None, Open, CloseReader, Colour, Scope, Era, Family, Region, Reset,
        LocateStar, LocateBag, Trait, FamilyTrait, Environment, Menu, MenuClose,
        ClearSearch, Full
    }
    private readonly record struct JCatIntent(JCatIntentKind Kind, int Number = 0, int Type = 0,
        SwordFamily Family = SwordFamily.None, SwordEnvironment Env = SwordEnvironment.None,
        string Key = null, float Held = 0);

    // ---------- 本帧快照 ----------

    // 池里的每行是一条名册条目。有效、持有、暂停三个集合都按 type 记，展示与状态判定共用。
    internal sealed class JCatFrame
    {
        public SoulItem Soul;
        public uint Tick;
        public string Query = "";
        public int Scope, Era;
        public SwordFamily Family;
        public SwordEnvironment Region;
        public int Focus;
        public bool Open;
        public int ContentW, ContentH;
        public WeaponCatalogueEntry[] Pool = [], Rows = [];
        public int PoolOwned;
        public HashSet<int> Effective = new(), Possessed = new(), Paused = new();
        public JCatLayout Layout;
    }
    private static JCatFrame jCatFrame;

    // 种族下拉与特性族入口共用的一份顺序（与旧 JFamilyOrder 等效，独立持有避免跨文件耦合）。
    private static readonly SwordFamily[] jCatFamilies =
        [SwordFamily.Ore, SwordFamily.Wood, SwordFamily.Holy, SwordFamily.Living, SwordFamily.Flying];

    // 范围下拉的四个标签（与旧 weaponScopes 等效的字面量）。
    private static readonly string[] jCatScopes = ["全部武器", "当前持有", "有效寄宿", "尚未持有"];

    // 环境下拉的候选：名册里真实绑定的环境，按 EnvironmentAttributes 的实际顺序去重排列。
    private static readonly SwordEnvironment[] jCatRegions = [.. EnvironmentAttributes.All
        .Where(d => WeaponCatalogue.All.Any(e => e.Types.Any(t =>
            WeaponEnvironmentAttributes.ForType(t).Any(b => b.Id == d.Id))))
        .Select(d => d.Id)];

    // 旧 FamilyCategory 的等效复制：族 → 特性页分类，族入口跳转用。
    private static TraitCategory jCatFamilyCategory(SwordFamily family) => family switch
    {
        SwordFamily.Ore => TraitCategory.Ore,
        SwordFamily.Wood => TraitCategory.Wood,
        SwordFamily.Holy => TraitCategory.Heaven,
        SwordFamily.Living => TraitCategory.Living,
        SwordFamily.Flying => TraitCategory.Flying,
        _ => TraitCategory.Sword
    };

    // 剑籍面板宽度：内容区宽的 31%–36%，贴右缘。
    private static int JCatReaderWidth(Rectangle content)
    {
        return (int)(content.Width * .365f);
    }

    // 剑籍滑入进度 0–1：展开 235ms、收起 140ms；动效关闭时 JUiElapsed 直接给终值。
    private static float JCatReaderProgress()
    {
        float t = JUiElapsed(jCatReaderAt, jCatReaderOpen ? .235f : .14f);
        return jCatReaderOpen ? JOut(t) : 1f - JOut(t);
    }

    // 换魂 / 关闭界面时释放本页动画、下拉、锚点与选色。旧字段的清理由 ResetWeaponCatalogue 负责，这里不重复。
    private static void ResetJCatalogue()
    {
        jCatOpen = jCatReaderOpen = false;
        jCatReaderAt = jCatSwapAt = jCatColourAt = jCatMenuAt = jCatEnterAt = -100f;
        jCatReaderScroll = jCatScroll = jCatScrollSave = jCatMenuScroll = 0;
        jCatMenu = -1;
        jCatColour = jCatColourFrom = 0;
        jCatFullKey = "";
        jCatWord = "";
        jCatSearchSave = null;
        jCatLastRegion = -1;
        jCatLastExternal = 0;
        jCatPendingAnchor = default;
        jCatCenterRequest = -1;
        jCatHoverNumber = jCatPrevHover = jCatPressedNumber = -1;
        jCatHoverAt = jCatPrevHoverAt = jCatPressedAt = -100f;
        jCatHint = "";
        jCatCenters.Clear();
        jCatMove.Clear();
        jCatBorn.Clear();
        jCatGone.Clear();
        jCatLastColumns = -1;
        jCatFrame = null;
    }

    // ---------- 每帧同步：区域变化清理、查找锚点、外部定位消费、入页时刻 ----------

    private static void JCatSync(SoulItem soul)
    {
        // 入页时刻：进入图鉴页的第一帧记下，逐行落架从它起算。
        if (page == SoulUIPages.Catalogue && jCatSeenPage != SoulUIPages.Catalogue) jCatEnterAt = JUiNow;
        jCatSeenPage = page;

        // 区域值变化（环境页进入、清除区域、重置全部都会改它）：清理一次详情、架滚动与选色，保留区域显示本身。
        if ((int)catalogueRegion != jCatLastRegion)
        {
            jCatLastRegion = (int)catalogueRegion;
            jCatOpen = jCatReaderOpen = false;
            jCatReaderAt = JUiNow;
            jCatReaderScroll = jCatScroll = 0;
            jCatColour = 0;
            jCatFullKey = "";
            jCatMenu = -1;
        }

        // 查找协同：开始时记录原位置；换词回首行并清主动选色；清空时恢复仍有效的锚点。
        string query = JQuery(SoulUIPages.Catalogue).Trim();
        if (query != jCatWord)
        {
            bool hadWord = jCatWord.Length > 0;
            if (jCatWord.Length == 0 && query.Length > 0)
                jCatSearchSave = new(weaponFocus, jCatScroll, jCatColour, jCatOpen);
            if (query.Length > 0)
            {
                jCatScroll = 0;
                jCatColour = 0;
                // 查找中由公共层设下的 revealWeapon 只代表「结果变了」，不自动弹出剑籍。
                revealWeapon = false;
            }
            else if (jCatSearchSave != null)
            {
                var save = jCatSearchSave;
                jCatSearchSave = null;
                if (save.Number > 0 && WeaponCatalogue.All.Any(e => e.Number == save.Number))
                {
                    weaponFocus = save.Number;
                    jCatColour = save.Colour;
                    jCatCenterRequest = save.Number;
                }
                // 恢复查找前的架体滚动与剑籍状态。
                jCatScroll = save.Scroll;
                if (save.Open) { jCatOpen = jCatReaderOpen = true; jCatReaderAt = JUiNow; }
            }
            else if (hadWord) jCatScroll = 0;
            jCatWord = query;
        }

        // 外部精确目标变化（剑阵右键相位武器等）同样清掉上一组主动选色。
        if (catalogueType != jCatLastExternal)
        {
            jCatLastExternal = catalogueType;
            jCatColour = 0;
        }

        // 消费一次 revealWeapon：外部精确指定色时优先打开并居中；否则只把焦点行滚到可见。
        if (revealWeapon)
        {
            revealWeapon = false;
            var entry = WeaponCatalogue.All.FirstOrDefault(e => e.Number == weaponFocus);
            if (entry != null)
            {
                if (catalogueType > 0 && entry.Contains(catalogueType))
                {
                    jCatScrollSave = jCatScroll;
                    jCatOpen = jCatReaderOpen = true;
                    jCatReaderAt = JUiNow;
                    jCatReaderScroll = 0;
                    jCatFullKey = "";
                    jCatCenterRequest = entry.Number;
                }
                else jCatCenterRequest = entry.Number;
            }
        }
    }

    // ---------- 过滤口径 ----------

    // 单条名册条目是否通过当前筛选：族与环境必须由同一个 type 同时满足，阶段与范围按组判定。
    private static bool JCatPass(WeaponCatalogueEntry entry, string query, int scope, int era,
        SwordFamily family, SwordEnvironment region, HashSet<int> effective, HashSet<int> possessed)
    {
        if (era >= 0 && (int)entry.Era != era) return false;
        if (family != SwordFamily.None && !entry.Types.Any(t => (WeaponFamilyTags.Membership(t) & family) != 0)) return false;
        if (region != SwordEnvironment.None && !entry.Types.Any(t =>
            WeaponEnvironmentAttributes.ForType(t).Any(b => b.Id == region))) return false;
        if (query.Length > 0 && !HasText(entry.Name, query) && !entry.Types.Any(t => JMatchesWeapon(t, query))) return false;
        return scope switch
        {
            1 => entry.Types.Any(possessed.Contains),
            2 => entry.Types.Any(effective.Contains),
            3 => !entry.Types.Any(possessed.Contains),
            _ => true
        };
    }

    // 池：区域 + 种族过滤后的名册（旧 CataloguePool 的等效复制）。
    private static WeaponCatalogueEntry[] JCatPool(SwordFamily family, SwordEnvironment region) =>
        family == SwordFamily.None && region == SwordEnvironment.None ? [.. WeaponCatalogue.All] :
        [.. WeaponCatalogue.All.Where(entry => entry.Types.Any(type =>
            (family == SwordFamily.None || (WeaponFamilyTags.Membership(type) & family) != 0) &&
            (region == SwordEnvironment.None || WeaponEnvironmentAttributes.ForType(type).Any(e => e.Id == region))))];

    // 条目的展示代表物：外部精确指定色 → 玩家主动选色 → 查询精确命中色 → 当前有效色 → 当前持有色 → entry.Type。
    private static int JCatDisplayed(JCatFrame frame, WeaponCatalogueEntry entry)
    {
        if (catalogueType > 0 && entry.Contains(catalogueType)) return catalogueType;
        if (jCatColour > 0 && entry.Contains(jCatColour)) return jCatColour;
        if (frame.Query.Length > 0 && !HasText(entry.Name, frame.Query))
        {
            int hit = entry.Types.FirstOrDefault(t => HasText(CatalogueName(t), frame.Query));
            if (hit > 0) return hit;
        }
        int effective = entry.Types.FirstOrDefault(frame.Effective.Contains);
        if (effective > 0) return effective;
        int owned = entry.Types.FirstOrDefault(frame.Possessed.Contains);
        return owned > 0 ? owned : entry.Type;
    }

    // ---------- 快照 ----------

    // 按当前剑魂、更新计数、筛选、查询、焦点、颜色、展开与视口宽缓存；选择后字段变化当帧即失效重建。
    // 布局与布局动效也在这里推进（每更新帧至多一次）。
    private static JCatFrame JCatSnapshot(SoulItem soul, Rectangle content)
    {
        string query = JQuery(SoulUIPages.Catalogue).Trim();
        if (jCatFrame != null && ReferenceEquals(jCatFrame.Soul, soul) && jCatFrame.Tick == Main.GameUpdateCount &&
            jCatFrame.Query == query && jCatFrame.Scope == weaponScope && jCatFrame.Era == weaponEra &&
            jCatFrame.Family == catalogueFamily && jCatFrame.Region == catalogueRegion &&
            jCatFrame.Focus == weaponFocus && jCatFrame.Open == jCatOpen && jCatFrame.ContentW == content.Width &&
            jCatFrame.ContentH == content.Height)
            return jCatFrame;

        var frame = jCatFrame ??= new();
        frame.Soul = soul;
        frame.Tick = Main.GameUpdateCount;
        frame.Query = query;
        frame.Scope = weaponScope;
        frame.Era = weaponEra;
        frame.Family = catalogueFamily;
        frame.Region = catalogueRegion;
        frame.Focus = weaponFocus;
        frame.Open = jCatOpen;
        frame.ContentW = content.Width;
        frame.ContentH = content.Height;
        frame.Effective = soul.Attached
            ? [.. soul.Active.Concat(soul.Supports).Select(i => i.type)]
            : [];
        frame.Possessed = WeaponCatalogue.Possessed(Main.LocalPlayer);
        frame.Paused = [];
        foreach (var star in JiansuSlots(soul))
            if (!star.Unlocked && !star.Item.IsAir) frame.Paused.Add(star.Item.type);

        frame.Pool = JCatPool(catalogueFamily, catalogueRegion);
        frame.PoolOwned = frame.Pool.Count(e => e.Types.Any(frame.Possessed.Contains));
        frame.Rows = [.. frame.Pool.Where(e => JCatPass(e, query, weaponScope, weaponEra, catalogueFamily,
            catalogueRegion, frame.Effective, frame.Possessed))];
        frame.Layout = JCatBuildLayout(content, frame, jCatScroll);
        return frame;
    }

    // ---------- 布局动效采样 ----------

    // 采样某个 Number 当前的显示圆心（架体局部坐标，不含滚动）：位移中按缓动插值，结束即清除。
    private static Vector2 JCatSample(int number, Vector2 target)
    {
        if (!jCatMove.TryGetValue(number, out var move)) return target;
        float t = JMove(JUiElapsed(move.At, move.Span));
        if (t >= 1f)
        {
            jCatMove.Remove(number);
            return target;
        }
        return Vector2.Lerp(move.From, target, t);
    }

    // 新出现项的淡入进度；没有记录视为早已出现。
    private static float JCatBornAlpha(int number)
    {
        float at = jCatBorn.GetValueOrDefault(number, -100f);
        return JOut(JUiElapsed(at, .125f));
    }

    // 推进每 Number 的布局动效：目标变化改从当前采样位置续走；新出现记淡入；消失记离场位置。
    private static void JCatAdvanceLayout(JCatLayout layout, JCatFrame frame, int scroll)
    {
        float span = layout.Columns != jCatLastColumns ? .23f : .18f;
        jCatLastColumns = layout.Columns;
        foreach (var (number, target) in layout.Centers)
        {
            if (jCatCenters.TryGetValue(number, out var old))
            {
                if (old != target)
                {
                    // 中断时从当前采样位置重新起步，不跳变。
                    Vector2 from = JCatSample(number, old);
                    jCatMove[number] = (from, JUiNow, span);
                }
            }
            else jCatBorn[number] = JUiNow;
        }
        foreach (var (number, old) in jCatCenters)
            if (!layout.Centers.ContainsKey(number))
            {
                // 离场项按消失那一刻的屏幕位置淡出，不可再点。
                jCatGone[number] = (new Vector2(layout.Shelf.X + old.X, layout.Shelf.Y + old.Y - scroll), JUiNow);
                jCatMove.Remove(number);
            }
        jCatCenters.Clear();
        foreach (var (number, center) in layout.Centers) jCatCenters[number] = center;
        // 清理过期记录。
        foreach (var (number, born) in jCatBorn)
            if (JUiNow - born > .2f) { jCatBorn.Remove(number); break; }
        foreach (var (number, gone) in jCatGone)
            if (JUiNow - gone.Time > .12f) { jCatGone.Remove(number); break; }
    }

    // ---------- 锚点与居中请求 ----------

    // 展开剑籍后的重排锚点：按新布局求锚 Number 的新行顶，减去记录的相对距离后钳到有效区间。
    private static void JCatApplyAnchor(JCatFrame frame, JCatLayout layout)
    {
        if (jCatPendingAnchor.Number >= 0)
        {
            int index = Array.FindIndex(frame.Rows, r => r.Number == jCatPendingAnchor.Number);
            if (index >= 0)
            {
                int row = index / layout.Columns;
                int target = (int)MathF.Round(row * layout.RowH - jCatPendingAnchor.Held);
                jCatScroll = Math.Clamp(target, 0, JCatScrollLimit(frame, layout));
            }
            jCatPendingAnchor = default;
        }
        if (jCatCenterRequest >= 0)
        {
            int index = Array.FindIndex(frame.Rows, r => r.Number == jCatCenterRequest);
            if (index >= 0)
            {
                int row = index / layout.Columns;
                int target = (int)MathF.Round(row * layout.RowH + layout.RowH * .5f - layout.Shelf.Height * .5f);
                jCatScroll = Math.Clamp(target, 0, JCatScrollLimit(frame, layout));
            }
            jCatCenterRequest = -1;
        }
    }

    private static int JCatScrollLimit(JCatFrame frame, JCatLayout layout) =>
        Math.Max(0, (int)MathF.Ceiling(layout.Rows * layout.RowH - layout.Shelf.Height));

    // ---------- 状态变更 ----------

    private static void JCatCloseReader()
    {
        if (!jCatOpen) return;
        jCatOpen = jCatReaderOpen = false;
        jCatReaderAt = JUiNow;
        jCatReaderScroll = 0;
        jCatFullKey = "";
        jCatScroll = jCatScrollSave;
    }

    // 焦点条目：当前筛出行里的 weaponFocus；数据变化后不在行里就收起剑籍。
    private static WeaponCatalogueEntry JCatFocusEntry(JCatFrame frame) =>
        frame.Rows.FirstOrDefault(e => e.Number == weaponFocus);

    // 筛选变更后的统一收尾：仍命中的保留选中并滚到可见，失效则收起剑籍并清临时选择。
    private static void JCatAfterFilter(SoulItem soul)
    {
        jCatMenu = -1;
        jCatMenuScroll = 0;
        string query = JQuery(SoulUIPages.Catalogue).Trim();
        var possessed = WeaponCatalogue.Possessed(Main.LocalPlayer);
        var effective = soul.Attached ? [.. soul.Active.Concat(soul.Supports).Select(i => i.type)] : new HashSet<int>();
        var entry = WeaponCatalogue.All.FirstOrDefault(e => e.Number == weaponFocus);
        bool kept = entry != null && JCatPass(entry, query, weaponScope, weaponEra, catalogueFamily,
            catalogueRegion, effective, possessed);
        if (kept)
        {
            revealWeapon = true;
        }
        else
        {
            jCatOpen = jCatReaderOpen = false;
            jCatReaderAt = JUiNow;
            catalogueType = 0;
            jCatColour = 0;
            jCatReaderScroll = 0;
            jCatScroll = 0;
            jCatFullKey = "";
        }
    }

    // ---------- 意图应用 ----------

    private static void JCatApply(JCatIntent intent, SoulItem soul, JCatFrame frame, JCatLayout layout)
    {
        switch (intent.Kind)
        {
            case JCatIntentKind.Open:
                // 点同一图标：收起剑籍。
                if (jCatOpen && weaponFocus == intent.Number) { JCatCloseReader(); break; }
                if (!jCatOpen)
                {
                    // 首次展开：记录展开前滚动，并以点击前行顶为锚求新滚动。
                    jCatScrollSave = jCatScroll;
                    jCatPendingAnchor = (intent.Number, intent.Held);
                }
                if (weaponFocus != intent.Number)
                {
                    catalogueType = 0; jCatColour = 0; jCatReaderScroll = 0; jCatFullKey = "";
                    // 开着剑籍换剑：标题、实物图与短文按同一 type 同步换入 150ms，旧长文滚动量不带到新物品。
                    jCatSwapAt = JUiNow;
                }
                weaponFocus = intent.Number;
                jCatOpen = jCatReaderOpen = true;
                jCatReaderAt = JUiNow;
                break;
            case JCatIntentKind.CloseReader:
                JCatCloseReader();
                break;
            case JCatIntentKind.Colour:
                if (intent.Type > 0)
                {
                    jCatColourFrom = JCatDisplayed(frame, frame.Rows.First(e => e.Number == weaponFocus));
                    catalogueType = 0;
                    jCatColour = intent.Type;
                    jCatColourAt = JUiNow;
                }
                break;
            case JCatIntentKind.Scope:
                weaponScope = intent.Number;
                JCatAfterFilter(soul);
                break;
            case JCatIntentKind.Era:
                weaponEra = intent.Number;
                JCatAfterFilter(soul);
                break;
            case JCatIntentKind.Family:
                catalogueFamily = (SwordFamily)intent.Number;
                JCatAfterFilter(soul);
                break;
            case JCatIntentKind.Region:
                catalogueRegion = (SwordEnvironment)intent.Number;
                JCatAfterFilter(soul);
                break;
            case JCatIntentKind.Reset:
                // 重置全部：旧字段的职责仍归 ResetWeaponCatalogue，本页临时选择一并清掉。
                ResetWeaponCatalogue();
                jCatOpen = jCatReaderOpen = false;
                jCatReaderAt = JUiNow;
                jCatScroll = jCatReaderScroll = 0;
                jCatColour = 0;
                jCatFullKey = "";
                jCatMenu = -1;
                break;
            case JCatIntentKind.Menu:
                jCatMenu = intent.Number;
                jCatMenuAt = JUiNow;
                jCatMenuScroll = 0;
                break;
            case JCatIntentKind.MenuClose:
                jCatMenu = -1;
                break;
            case JCatIntentKind.ClearSearch:
                ChangeJQuery(SoulUIPages.Catalogue, "");
                break;
            case JCatIntentKind.Full:
                jCatFullKey = jCatFullKey == intent.Key ? "" : intent.Key;
                break;
            case JCatIntentKind.LocateStar:
            {
                // 按下时重新查询真实剑位，不按曾经的定位盲跳。
                var hosted = JiansuSlots(soul).FirstOrDefault(s => !s.Item.IsAir && s.Item.type == intent.Type);
                if (hosted == null) break;
                LocateInJiansu();
                jiansuLibraryFilter = 0;
                FocusJiansuStar(soul, hosted.Id);
                break;
            }
            case JCatIntentKind.LocateBag:
            {
                // 重新查背包里确实持有该颜色的槽位。
                int bagSlot = LibraryItems(Main.LocalPlayer).FirstOrDefault(
                    i => Main.LocalPlayer.inventory[i].type == intent.Type, -1);
                if (bagSlot < 0) break;
                LocateInJiansu();
                RevealBackpackSword(soul, bagSlot);
                break;
            }
            case JCatIntentKind.Trait:
                // 唯一逐剑 Key：先清旧搜索快照，防止清空查找时把旧筛选还原回来。
                jTraitSearch = null;
                jTraitFull = false;
                SelectPage(SoulUIPages.Traits);
                RevealTrait(intent.Key);
                break;
            case JCatIntentKind.FamilyTrait:
                // 族入口：清查询并选全部，再按该成员的分类打开。
                jTraitSearch = null;
                jTraitFull = false;
                SelectPage(SoulUIPages.Traits);
                ChangeJQuery(SoulUIPages.Traits, "");
                SelectTraitScope(false);
                SelectTraitCategory(1 + (int)jCatFamilyCategory(intent.Family));
                break;
            case JCatIntentKind.Environment:
                OpenEnvironment(intent.Env);
                break;
        }
    }

    // ---------- 五入口 ----------

    // 每帧输入：快照 → 滚动钳制 → 滚轮与点击 → 意图应用。命中后停止下派；输入期间页面不响应鼠标。
    private static bool InputJCatalogue(SoulItem soul, JPageFrame f)
    {
        if (soul == null) return false;
        JCatSync(soul);
        var frame = JCatSnapshot(soul, f.Content);
        var layout = frame.Layout;
        JCatSettleScroll(frame, layout);
        // 剑籍内产生的跨页意图当帧应用。
        if (jCatQueued.Kind != JCatIntentKind.None)
        {
            var queued = jCatQueued;
            jCatQueued = default;
            JCatApply(queued, soul, frame, layout);
            return true;
        }
        if (JTyping) return true;
        if (f.Left && layout.Search.Contains(f.Pointer))
        {
            jCatMenu = -1;
            StartJSearch();
            return true;
        }

        // 下拉打开时只接管菜单动作；点外部只关菜单，滚轮独立滚菜单。
        if (jCatMenu >= 0)
        {
            if (f.Wheel != 0 && JCatMenuData(frame, layout).Bounds.Contains(f.Pointer))
            {
                var (options, _, bounds) = JCatMenuData(frame, layout);
                int total = options.Length * (int)Jpx(40) + (int)Jpx(16);
                jCatMenuScroll = Math.Clamp(jCatMenuScroll - f.Wheel / 120 * (int)Jpx(60), 0, Math.Max(0, total - bounds.Height));
                return true;
            }
            if (f.Left)
            {
                int picked = JCatMenuHit(frame, layout, f.Pointer, true);
                if (picked >= 0)
                {
                    var intent = jCatMenu switch
                    {
                        0 => new JCatIntent(JCatIntentKind.Scope, Number: picked),
                        1 => new JCatIntent(JCatIntentKind.Era, Number: picked - 1),
                        2 => new JCatIntent(JCatIntentKind.Family, Number: picked == 0 ? 0 : (int)jCatFamilies[picked - 1]),
                        _ => new JCatIntent(JCatIntentKind.Region, Number: picked == 0 ? 0 : (int)jCatRegions[picked - 1]),
                    };
                    JCatApply(intent, soul, frame, layout);
                    return true;
                }
                // 同一按钮收起，另一个按钮直接切换；其他外部点击只收起。
                int hit = JCatFilterHit(layout, f.Pointer, true, false, out _);
                if (hit >= 0)
                {
                    JCatApply(new(JCatIntentKind.Menu, Number: hit == jCatMenu ? -1 : hit), soul, frame, layout);
                    return true;
                }
                if (!JCatMenuData(frame, layout).Bounds.Contains(f.Pointer)) jCatMenu = -1;
            }
            return true;
        }

        // 工具行：左键开下拉、右键逆序切换、重置。
        if (f.Left || f.Right)
        {
            int hit = JCatFilterHit(layout, f.Pointer, f.Left, f.Right, out bool rightCycle);
            if (hit == -2)
            {
                JCatApply(new(JCatIntentKind.Reset), soul, frame, layout);
                return true;
            }
            if (hit >= 0)
            {
                if (f.Left) JCatApply(new(JCatIntentKind.Menu, Number: hit), soul, frame, layout);
                else if (rightCycle)
                {
                    // 右键保留逆序切换。
                    switch (hit)
                    {
                        case 0:
                            weaponScope = (weaponScope + 1) % jCatScopes.Length;
                            JCatAfterFilter(soul);
                            break;
                        case 1:
                            weaponEra = (weaponEra + 2 + 9) % 9 - 1;
                            JCatAfterFilter(soul);
                            break;
                        case 2:
                        {
                            int count = jCatFamilies.Length + 1;
                            int next = (Array.IndexOf(jCatFamilies, catalogueFamily) + 2 + count) % count;
                            catalogueFamily = next == 0 ? SwordFamily.None : jCatFamilies[next - 1];
                            JCatAfterFilter(soul);
                            break;
                        }
                        case 3:
                        {
                            int count = jCatRegions.Length + 1;
                            int next = (Array.IndexOf(jCatRegions, catalogueRegion) + 2 + count) % count;
                            catalogueRegion = next == 0 ? SwordEnvironment.None : jCatRegions[next - 1];
                            JCatAfterFilter(soul);
                            break;
                        }
                    }
                    return true;
                }
                return true;
            }
        }

        // 空结果的两个动作。
        if (frame.Rows.Length == 0 && f.Left)
        {
            int empty = JCatEmptyHit(layout.Shelf, frame, f.Pointer);
            if (empty == 1) { JCatApply(new(JCatIntentKind.ClearSearch), soul, frame, layout); return true; }
            if (empty == 2) { JCatApply(new(JCatIntentKind.Reset), soul, frame, layout); return true; }
            return layout.Content.Contains(f.Pointer);
        }

        // 剑籍优先（开着时它在上层）；点剑次之。点同一图标也收剑籍。
        var focus = JCatFocusEntry(frame);
        if (jCatOpen && focus != null && JCatReaderInput(frame, f, focus)) return true;
        if (f.Wheel != 0 && layout.Shelf.Contains(f.Pointer))
        {
            int delta = (int)MathF.Round(f.Wheel / 120f * Jpx(96));
            jCatScroll = Math.Clamp(jCatScroll - delta, 0, JCatScrollLimit(frame, layout));
            return true;
        }
        if (f.Left)
        {
            var intent = JCatShelfHit(frame, layout, f.Pointer);
            if (intent.Kind == JCatIntentKind.Open)
            {
                jCatPressedNumber = intent.Number;
                jCatPressedAt = JUiNow;
                JCatApply(intent, soul, frame, layout);
                return true;
            }
        }
        // 内容区内点击一律消费，避免落到底层世界。
        return (f.Left || f.Right) && layout.Content.Contains(f.Pointer);
    }

    // 每帧绘制：快照 → 布局动效推进 → 架体与剑籍。共享底图与顶栏由公共层画，不在这里重复。
    private static void DrawJCatalogue(SoulItem soul, JPageFrame f)
    {
        if (soul == null) return;
        JCatSync(soul);
        var frame = JCatSnapshot(soul, f.Content);
        var layout = frame.Layout;
        JCatSettleScroll(frame, layout);
        JCatAdvanceLayout(layout, frame, jCatScroll);
        JCatDrawHeader(frame, layout, f.Pointer);
        JCatDrawTools(frame, layout, f);
        if (frame.Rows.Length == 0) { jCatHint = ""; JCatDrawEmpty(layout.Shelf, frame); }
        else JCatDrawShelf(frame, layout, f, f.Fit);
        // 剑籍最后画（浮于陈列之前）。
        if (jCatOpen && JCatFocusEntry(frame) != null) JCatDrawReader(frame, layout, f, f.Fit);
        JCatDrawMenu(frame, layout, f);
    }

    // Esc 逐层退回：下拉 → 展开的长规则 → 剑籍 → false 交公共层清查询。
    private static bool ExitJCatalogue()
    {
        if (JTyping || Main.blockInput) return false;
        if (jCatMenu >= 0) { jCatMenu = -1; return true; }
        if (jCatFullKey.Length > 0) { jCatFullKey = ""; return true; }
        if (jCatOpen) { JCatCloseReader(); return true; }
        return false;
    }

    // 底栏提示：悬停时给全名与状态，常态给图例；输入中的提示由公共层接管。
    private static string HintJCatalogue()
    {
        if (JTyping) return "";
        if (jCatHint.Length > 0) return jCatHint;
        return "青菱 有效寄宿 · 金点 已持有 · 空圈 尚未持有 · 双竖 暂停 · 左键读剑籍 · 右键筛选逆序 · Ctrl+F 查找";
    }
}
