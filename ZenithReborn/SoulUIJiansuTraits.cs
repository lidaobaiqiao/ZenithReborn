using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.ModLoader;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;

namespace ZenithReborn;

// 剑宿「特性」页（宽屏新版）：左边是分类和命中数，右边是一列名字，点开一行在下面读。
// 这里放页面骨架：状态、每帧快照、玩家短文案、附加内容、意图的应用，以及输入和绘制的入口。
// 索引列与空结果在 SoulUIJiansuTraitIndex.cs，名录的排布与绘制在 SoulUIJiansuTraitReader.cs。
// 整页只读，不改战斗、存档、网络和星轨；紧凑档和旧界面仍走 SoulUIArchive.DrawTraits。
public partial class SoulUI
{
    // 页面状态沿用既有字段：activeTraitsOnly 是范围，catalogFilter 是分类（0 是全目，1～7 对应 TraitCategory 加一），
    // traitSelection 是展开条目的 Key（空串表示没有展开），traitListScroll 是名录整列的滚动量（画布单位）。
    private const string JTraitArt = "ZenithReborn/Assets/UI/Jiansu/Traits/";
    private static Texture2D jTraitOpenWash;

    // 只取此页的承载纹理，缺图时保留原静态星空，不影响共用背景。
    private static Texture2D JTraitArtTexture(string name, ref Texture2D texture)
    {
        if (texture != null && !texture.IsDisposed) return texture;
        string path = JTraitArt + name;
        return texture = ModContent.HasAsset(path)
            ? ModContent.Request<Texture2D>(path, AssetRequestMode.ImmediateLoad).Value : null;
    }

    private static bool jTraitFull;                 // 展开条目的完整规则是否打开
    private static JTraitSearch jTraitSearch;       // 查找开始前的分类、展开与阅读位置，清空查找时原样还原
    private static string jTraitReveal = "";        // 定向进入时要滚到视口顶部的条目 Key
    private static bool jSearchDismiss;             // 刚有一次按下只是结束了查找输入，新特性页把它消费掉
    private sealed record JTraitSearch(int Category, bool Live, string Key, bool Full, int Scroll);

    // 名录里的一条。Brief 是玩家短文案的首句，State 是当前值，Condition 是条件与补充，Rule 是规则源的完整原文。
    // 没有可靠摘要时 Brief 与 Rule 相同。Item 只用于示意图标和图鉴入口，不用来推导贡献来源。
    private sealed record JTraitEntry(string Key, string Title, string Brief, string State, string Condition, string Rule,
        string Requirement, TraitCategory Category, bool Active, int Item, SoulCurse? Seal);

    // 本帧快照。All 是 SoulTraits.All 的原顺序；Hits 是查找命中的条目（不随分类缩小）；Pool 再按范围过滤；
    // Rows 是当前分类下画出来的行。展开的条目不在 Rows 里时 Open 为空。
    private sealed class JTraitFrame
    {
        public SoulItem Soul;
        public uint Tick;
        public string Query = "";
        public bool Live;
        public int Category;
        public string Key = "";
        public JTraitEntry[] All = [], Hits = [], Pool = [], Rows = [];
        public int[] Counts = new int[8];
        public JTraitEntry Open;
    }
    private static JTraitFrame jTraitFrame;
    private static JTraitEntry[] jTraitAll;
    private static SoulItem jTraitAllSoul;
    private static uint jTraitAllTick = uint.MaxValue;

    // 索引列和名录交回的操作意图，统一由 ApplyJTraitIntent 应用。
    private enum JTraitIntentKind { None, Category, Scope, Search, ClearSearch, Toggle, Full, Catalogue, Seals, Memory }
    private readonly record struct JTraitIntent(JTraitIntentKind Kind, int Value = 0, string Key = null);
    // 名录的一次命中：意图，加上被点那一行标题顶边相对视口顶的距离（滚动锚点用）。
    private readonly record struct JTraitHit(JTraitIntent Intent, float HeldTop);

    // 宽屏新版特性页是否正在使用。紧凑档和旧界面保留 SoulUIArchive.DrawTraits。
    private static bool JTraitPage => JNavigation && page == SoulUIPages.Traits && !JCompact;

    // 内容区与两列，全部是画布单位。内容区宽约屏宽 66%（不窄于 880 显示像素），上缘 17%、下缘 88%；
    // 左索引占内容宽 20%，间隔 8%，其余给名录。工具行在名录列顶上，名录视口在它下面。
    private readonly record struct JTraitAreas(Rectangle Content, Rectangle Index, Rectangle List, Rectangle Bar, Rectangle Viewport);
    private static JTraitAreas JTraitArea()
    {
        int width = Math.Min((int)(JWidth * .88f), Math.Max((int)Jpx(880), (int)(JWidth * .66f)));
        int x = (JWidth - width) / 2, top = (int)(JHeight * .17f), height = (int)(JHeight * .71f);
        int indexWidth = (int)(width * .20f), listX = x + indexWidth + (int)(width * .08f), listWidth = width - indexWidth - (int)(width * .08f);
        int barHeight = (int)(JHeight * .07f), gap = (int)(JHeight * .01f);
        return new(new(x, top, width, height), new(x, top, indexWidth, height), new(listX, top, listWidth, height),
            new(listX, top, listWidth, barHeight), new(listX, top + barHeight + gap, listWidth, Math.Max(1, height - barHeight - gap)));
    }

    // 量宽。字体还没加载（无界面的检查）时按每字一个字号估宽，布局照样算得出来。
    private static float JTMeasure(string text, float size) => text.Length == 0 ? 0 :
        jBody == null ? size * text.Length : JMeasure(jBody, text, size);

    // 按可用宽度把一段文字折成行。中文没有空格，逐字累加，放不下就换行；换行符也认。空文本给一行空串。
    private static List<string> JTWrap(string text, float size, float width)
    {
        var lines = new List<string>();
        if (text.Length == 0) { lines.Add(""); return lines; }
        width = Math.Max(size, width);
        var line = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value == '\n') { lines.Add(line.ToString()); line.Clear(); continue; }
            if (line.Length > 0 && JTMeasure(line.ToString() + rune, size) > width) { lines.Add(line.ToString()); line.Clear(); }
            line.Append(rune);
        }
        lines.Add(line.ToString());
        return lines;
    }

    // 画一段折行文字，返回下一行的纵坐标。
    private static float JTText(string text, float x, float y, float width, float size, float step, Color color)
    {
        foreach (string line in JTWrap(text, size, width)) { JText(jBody, line, x, y, size, color); y += step; }
        return y;
    }

    // 在一个画布矩形里裁剪着画。裁剪矩形按当前批次的矩阵换算到屏幕，结束时恢复进入前的裁剪和光栅状态。
    private static void JTraitClip(Rectangle bounds, Matrix fit, Action draw)
    {
        var batch = Main.spriteBatch;
        var device = Main.graphics.GraphicsDevice;
        batch.End();
        Rectangle oldScissor = device.ScissorRectangle;
        var oldRasterizer = device.RasterizerState;
        clipState ??= new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
        Vector2 tl = Vector2.Transform(bounds.Location.ToVector2(), fit), br = Vector2.Transform(new Vector2(bounds.Right, bounds.Bottom), fit);
        device.ScissorRectangle = Rectangle.Intersect(device.Viewport.Bounds,
            new Rectangle((int)tl.X, (int)tl.Y, (int)MathF.Ceiling(br.X - tl.X), (int)MathF.Ceiling(br.Y - tl.Y)));
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, clipState, null, fit);
        try { draw(); }
        finally
        {
            batch.End();
            device.ScissorRectangle = oldScissor;
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, oldRasterizer, null, fit);
        }
    }

    // 玩家短文案：按 Key 取首句、当前值和条件（设计负责人 2026-12-13 定稿）。
    // 花括号位置换成本帧的真实值；其余数值是照规则源原文抄写的，规则源没有可引用的常量，以后改规则要同步这里。
    // 没有列出的 Key 首句就用规则原文，不截断、不解析倍率，也不在这里推断激活状态。
    private static (string Brief, string State, string Condition) JTraitBrief(SoulItem soul, SoulTrait trait)
    {
        string need = trait.Requirement;
        switch (trait.Key)
        {
            case "wood-set":
                var wood = soul.HostedWood;
                return trait.Active
                    ? ($"环境效果提高至 {wood.Strength.ToString("0.##", CultureInfo.InvariantCulture)} 倍，最大生命增加 {wood.Life}。", "", need)
                    : ("寄宿木剑可增强环境效果并提高最大生命。", "", need);
            case "forest":
                // 归冠后成长上限从 6 层变成 12 层，每层收益也换一档。
                bool crown = WoodCrown.Active(soul);
                return ($"持续战斗会逐层强化剑魂，最多 {(crown ? 12 : 6)} 层。",
                    crown ? "当前上限 12 层 · 每层 伤害+3%、速度+2%、防御+3、回复+0.5/秒、持续伤害+5%、减伤1个百分点" : "",
                    "同时有效寄宿八种木剑。");
            case "wood-bond-forge":
                return ("铜、铁阔剑的主剑影命中盐蚀目标时积攒锻芽，满 3 层追加一斩。", "",
                    "至少四种有效木剑，含棕榈木剑，同时有效寄宿铜阔剑和铁阔剑。");
            case "shared-support":
                return trait.Active
                    ? ($"已开放 {soul.SupportCapacity} 格支援位。支援剑提供特性并计入羁绊，不出主剑。", SoulSupport.Breakdown(soul), need)
                    : ("寄宿木剑或矿石武器可开放支援位。支援剑提供特性并计入羁绊，不出主剑。", "", need);
            case "ore-wave":
                return ("参与百炼的主剑首次有效命中时积攒飞剑，成阵后蓄力齐射。",
                    $"有效矿材 {OreFamily.Count(soul)}/14 · 累计登记 {soul.OreCollected}/14", need);
            case "ore-tier-2":
                return ("矿石主剑自身伤害提高 5%。", "", "两种有效矿材。增加材质不会叠乘此项。");
            case "heaven-star":
                return ("主剑命中后召唤落星，撞击时波及附近敌人。每枚剑魂间隔 5 秒。", $"已寄宿 {HolyHeavenFamily.Count(soul)}/8 种",
                    "至少一名成员处于有效普通或支援槽，且有有效主攻剑。");
            case "living-armament":
                return ("每个有效主攻位召唤对应剑灵，自动索敌并使用原武器攻击。", $"当前成员 {LivingArmamentProgression.For(soul).Count}/8", need);
            case "flying-sigil":
                // 裂印（250% / 120 像素）生效时写当前值；未生效不写假当前值，200% / 96 像素留给展开的基础值。
                return ("飞刃在 3 秒内叠满 5 层印记，触发一次范围爆发。",
                    FlyingBladeFamily.Crescendo(soul) ? "当前 250% / 120 像素" : "",
                    "六把有效飞刃族武器。");
            case "flying-rapid":
                return ("每秒可蓄 5 把飞刃，容量仍由独行阶段决定。", "", "八把有效飞刃族武器。");
            case "flying-crescendo":
                return ("印记爆发伤害提高至触发直击的 250%，半径扩大至 120 像素。", "", "十把有效飞刃族武器。");
            case "reborn":
                return ("复生后效能达到 110%，可自由更换寄宿武器。", "", "完成全部主线铭刻，六枚魂芯归位，基础普通槽同时寄宿十把天顶材料武器。");
            case "copper-close":
                return ("距敌人 180 像素以内时，主攻伤害提高 20%。", "", need);
        }
        if (trait.Key == "ore-pre-" + ItemID.CopperShortsword) return ("距敌人 180 像素以内时，主攻伤害提高 20%。", "", need);
        return (trait.Description, "", need);
    }

    // 剑籍里主屏能力用的短首句。目前只有设计负责人点名的铜短剑，其余武器仍显示规则原文。
    private static string JTraitHandwritten(int type) => type == ItemID.CopperShortsword ? "距敌人 180 像素以内时，主攻伤害提高 20%。" : "";

    // 一把剑的专属能力对应的特性条目 Key，没有对应条目时返回空串。剑籍的「完整规则」入口靠它定向。
    private static string JTraitKeyOf(int type)
    {
        if (PrehardOreTypes.Index(type) >= 0) return "ore-pre-" + type;
        int hard = HardOreTypes.Index(type);
        if (hard >= 0) return "ore-trait-" + hard;
        if (EarlySwordRules.WeaponRules.Any(rule => rule.Type == type)) return "early-sword-" + type;
        if (CavernSwordRules.All.Any(rule => rule.Type == type)) return "cavern-sword-" + type;
        if (MainlineSwordRules.All.Any(rule => rule.Type == type)) return "mainline-sword-" + type;
        return WeaponFamilyTags.Membership(type) != SwordFamily.None ? "family-" + WeaponFamilies.Of(type) : "";
    }

    // 条目 Key 里写明的来源物品。只认 Key 里有确定编号的几类，示意图标不在这里。
    private static IEnumerable<int> JTraitSources(string key)
    {
        if (key.StartsWith("ore-pre-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(8), out int pre)) yield return pre;
        else if (key.StartsWith("ore-trait-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(10), out int ore) && ore >= 0 && ore < HardOreTypes.Types.Length) yield return HardOreTypes.Types[ore];
        else if (key.StartsWith("wood-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(5), out int wood) && wood >= 0 && wood < WoodTypes.Types.Length) yield return WoodTypes.Types[wood];
        else if (key.StartsWith("special-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(8), out int special)) yield return special;
        else if (key.StartsWith("early-sword-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(12), out int early)) yield return early;
        else if (key.StartsWith("phase-sword-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(12), out int phase)) yield return phase;
        else if (key.StartsWith("cavern-sword-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(13), out int cavern)) yield return cavern;
        else if (key.StartsWith("mainline-sword-", StringComparison.Ordinal) && int.TryParse(key.AsSpan(15), out int mainline)) yield return mainline;
    }

    // 查找匹配的字段：标题、原文、条件、首句、分类名，再加上来源物品的真实名、族名和图鉴里的历史名称（见 JMatchesWeapon）。
    private static bool JTraitMatches(JTraitEntry entry, string query)
    {
        if (HasText(entry.Title, query) || HasText(entry.Rule, query) || HasText(entry.Requirement, query) ||
            HasText(entry.Brief, query) || HasText(SoulTraits.CategoryName(entry.Category), query)) return true;
        foreach (int type in JTraitSources(entry.Key))
            if (JMatchesWeapon(type, query)) return true;
        return false;
    }

    // 本帧快照。SoulTraits.All 每个更新帧只读一次（jTraitAll 按魂和帧缓存）；查找、范围、分类、展开和计数都从它推出来。
    // 派生结果按魂、帧、查找词、范围、分类和展开 Key 一起比对：点开一条后同一帧再读，拿到的是新展开下的 Rows 和 Open，
    // 不会出现「新选中配旧列表」。
    private static JTraitFrame JTraitSnapshot()
    {
        var soul = editing;
        string query = JQuery(SoulUIPages.Traits).Trim();
        if (jTraitFrame != null && ReferenceEquals(jTraitFrame.Soul, soul) && jTraitFrame.Tick == Main.GameUpdateCount &&
            jTraitFrame.Query == query && jTraitFrame.Live == activeTraitsOnly && jTraitFrame.Category == catalogFilter &&
            jTraitFrame.Key == traitSelection)
            return jTraitFrame;
        if (!ReferenceEquals(jTraitAllSoul, soul) || jTraitAllTick != Main.GameUpdateCount)
        {
            jTraitAll = soul == null ? [] : SoulTraits.All(soul).Select(trait =>
            {
                var (brief, state, condition) = JTraitBrief(soul, trait);
                return new JTraitEntry(trait.Key, trait.Title, brief, state, condition, trait.Description, trait.Requirement,
                    trait.Category, trait.Active, TraitItem(trait), SoulBossUnlocks.TryCurse(trait.Key, out var curse) ? curse : null);
            }).ToArray();
            jTraitAllSoul = soul;
            jTraitAllTick = Main.GameUpdateCount;
        }
        var frame = jTraitFrame ??= new();
        frame.Soul = soul;
        frame.Tick = Main.GameUpdateCount;
        frame.Query = query;
        frame.Live = activeTraitsOnly;
        frame.Category = catalogFilter;
        frame.Key = traitSelection;
        frame.Hits = query.Length == 0 ? jTraitAll : jTraitAll.Where(entry => JTraitMatches(entry, query)).ToArray();
        frame.Pool = frame.Hits.Where(entry => !activeTraitsOnly || entry.Active).ToArray();
        frame.Rows = frame.Pool.Where(entry => catalogFilter == 0 || (int)entry.Category == catalogFilter - 1).ToArray();
        for (int i = 0; i < frame.Counts.Length; i++)
            frame.Counts[i] = frame.Pool.Count(entry => i == 0 || (int)entry.Category == i - 1);
        frame.Open = frame.Rows.FirstOrDefault(entry => entry.Key == traitSelection);
        if (frame.Open == null && traitSelection.Length > 0)
        {
            traitSelection = frame.Key = "";
            jTraitFull = false;
        }
        return frame;
    }

    // 查找与页面状态的同步，每帧一次。第一个非空词出现时记住原分类、展开、完整规则和阅读位置并回到全目；
    // 之后每改一个词（换词而非清空）都把结果滚到顶部。清空查找时原样还原，原位置还原优先。
    // 展开的条目已经不在本魂的条目里（数据变了）就同时收起展开和完整规则，不碰 jTraitSearch 存下的原阅读位置；
    // 条目的身份只认 Key。
    private static void SyncJTraitSearch()
    {
        string query = JQuery(SoulUIPages.Traits).Trim();
        if (query.Length > 0 && jTraitSearch == null)
        {
            jTraitSearch = new(catalogFilter, activeTraitsOnly, traitSelection, jTraitFull, traitListScroll);
            catalogFilter = 0;
            traitSelection = "";
            jTraitFull = false;
            traitListScroll = 0;
            jTraitWord = query;
        }
        else if (query.Length == 0 && jTraitSearch != null)
        {
            var save = jTraitSearch;
            jTraitSearch = null;
            catalogFilter = save.Category;
            activeTraitsOnly = save.Live;
            traitSelection = save.Key;
            jTraitFull = save.Full;
            traitListScroll = save.Scroll;
            jTraitWord = "";
        }
        else if (query.Length > 0 && query != jTraitWord)
        {
            // 查找中换了一个词：结果列从头看。
            jTraitWord = query;
            traitListScroll = 0;
        }
        if (traitSelection.Length > 0 && jTraitAll != null && ReferenceEquals(jTraitAllSoul, editing) &&
            !jTraitAll.Any(entry => entry.Key == traitSelection))
        {
            traitSelection = "";
            jTraitFull = false;
        }
        if (traitSelection.Length == 0) jTraitFull = false;
    }
    // 查找生效中上一次的词，用来识别「换了一个词」。
    private static string jTraitWord = "";

    // 定向打开一条特性：清掉会挡住它的查找，必要时切到「全部」，回到全目，按 Key 展开并滚到视口顶部。
    // 切换时显式清掉旧查找快照，避免清空查询时把旧筛选还原回来盖住目的地；
    // 未生效条目用当前魂的真实条目判断（不依赖上次 jTraitAll 恰好存在）。
    public static void RevealTrait(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        ChangeJQuery(SoulUIPages.Traits, "");
        jTraitSearch = null;
        jTraitWord = "";
        SelectTraitCategory(0);
        bool inactive = editing != null && SoulTraits.All(editing).Any(trait => trait.Key == key && !trait.Active);
        if (inactive) SelectTraitScope(false);
        traitSelection = key;
        jTraitFull = false;
        jTraitReveal = key;
        // 从别的页定向进来：正文同样从 25% 淡入，和在本页换条目的手感一致。
        NotifyJTraitOpened();
    }

    // 图鉴里这把剑能不能唯一确定一条逐剑特性：能则返回它的 Key，否则返回空串。
    // 只认 SoulTraits.All 的真实 Key 前缀：木剑索引、肉前矿石、肉后矿石、early、phase、cavern、mainline、special。
    // 同类多条（相位剑同档七色共用一个 Key 的除外，那类按 TryGet 已经唯一）或只确定所属族时返回空串，保留原分类入口；
    // family-* 不做通用兜底。
    private static string JTraitKeyFor(int type)
    {
        if (type <= 0) return "";
        int wood = WoodTypes.Index(type);
        if (wood >= 0) return "wood-" + wood;
        if (PrehardOreTypes.Index(type) >= 0) return "ore-pre-" + type;
        int hard = HardOreTypes.Index(type);
        if (hard >= 0) return "ore-trait-" + hard;
        if (EarlySwordRules.WeaponRules.Any(rule => rule.Type == type)) return "early-sword-" + type;
        if (PhaseSwordRules.TryGet(type, out var phase)) return "phase-sword-" + phase.Rule.Type;
        if (CavernSwordRules.All.Any(rule => rule.Type == type)) return "cavern-sword-" + type;
        if (MainlineSwordRules.All.Any(rule => rule.Type == type)) return "mainline-sword-" + type;
        return "";
    }

    // 展开条目在完整规则后面追加的附加内容：诅咒类条目是个人铭刻面板，剑灵类条目是名册与成长。
    // 两块都沿用信息页现有的绘制，只读。draw 为 false 时只量高度；返回内容底部的纵坐标（画布单位）。
    private static int DrawJTraitExtra(JTraitEntry entry, int x, int y, int width, bool draw = true)
    {
        // 两块面板沿用信息页的绘制，按「画面内才画」跳过看不见的卡片。它们拿到的是画布单位，
        // 所以绘制期间把可见范围换成名录视口，和这里的坐标是同一个单位。
        Rectangle? previous = infoVisibleBounds;
        infoVisibleBounds = draw ? JTraitArea().Viewport : previous;
        try { return DrawJTraitExtraCore(entry, x, y, width, draw); }
        finally { infoVisibleBounds = previous; }
    }

    private static int DrawJTraitExtraCore(JTraitEntry entry, int x, int y, int width, bool draw)
    {
        int gap = (int)Jpx(18);
        if (entry.Seal is { } curse) return DrawBossUnlocks(SoulBossUnlocks.Read(jTraitFrame.Soul, curse), x, y + gap, width, draw);
        if (entry.Category == TraitCategory.Living) return y + gap + DrawLivingPanel(jTraitFrame.Soul, x, y + gap, width, draw);
        return y;
    }

    // 附加内容占用的高度；没有附加内容返回 0。
    private static int JTraitExtraHeight(JTraitEntry entry, int width) =>
        entry.Seal == null && entry.Category != TraitCategory.Living ? 0 : DrawJTraitExtra(entry, 0, 0, width, false);

    // 展开正文后面的来源动作：封印铭刻、成长记忆、图鉴。
    // 图鉴入口只认 Key 里写明的真实来源物品（JTraitSources）：聚合条目没有唯一来源就隐藏，保留其余入口。
    // 标签用当前语言的真实物品名；确认图鉴里有这把剑才显示。
    private static (JTraitIntentKind Kind, string Label)[] JTraitActions(JTraitEntry entry)
    {
        var actions = new List<(JTraitIntentKind, string)>();
        if (entry.Seal != null) actions.Add((JTraitIntentKind.Seals, "查看个人封印铭刻"));
        if (entry.Category == TraitCategory.Living) actions.Add((JTraitIntentKind.Memory, "查看成长记忆"));
        int source = JTraitSources(entry.Key).FirstOrDefault(0);
        if (source > 0 && WeaponCatalogue.TryGet(source, out _))
            actions.Add((JTraitIntentKind.Catalogue, "查看图鉴 · " + CatalogueName(source)));
        return actions.ToArray();
    }

    // 统一应用索引与名录交回的操作意图。切换和展开只改页面状态；图鉴、封印铭刻、成长记忆在这里切页，
    // 返回路径由 jHistory 记。heldTop 是被点那一行标题原来相对视口顶的距离，换行后用它修正滚动。
    private static void ApplyJTraitIntent(JTraitIntent intent, float heldTop, JTraitFrame frame, JTraitAreas areas)
    {
        switch (intent.Kind)
        {
            case JTraitIntentKind.Category:
                SelectTraitCategory(intent.Value);
                jTraitFull = false;
                break;
            case JTraitIntentKind.Scope:
                SelectTraitScope(intent.Value == 0);
                jTraitFull = false;
                break;
            case JTraitIntentKind.Search:
                StartJSearch();
                break;
            case JTraitIntentKind.ClearSearch:
                ChangeJQuery(SoulUIPages.Traits, "");
                break;
            case JTraitIntentKind.Toggle:
                bool opening = traitSelection != intent.Key;
                traitSelection = opening ? intent.Key : "";
                jTraitFull = false;
                if (opening) NotifyJTraitOpened();
                // 换行后让被点那一行的标题留在屏幕原处；展开的正文尽量完整露出，滚动量以有效范围为准。
                traitListScroll = JTraitAnchoredScroll(BuildJTraitLayout(frame.Rows, areas.Viewport.Width, traitSelection, jTraitFull),
                    areas, heldTop, intent.Key);
                break;
            case JTraitIntentKind.Full:
                jTraitFull = !jTraitFull;
                if (jTraitFull)
                    traitListScroll = JTraitRevealRule(BuildJTraitLayout(frame.Rows, areas.Viewport.Width, traitSelection, true), areas);
                break;
            case JTraitIntentKind.Catalogue:
                // 图鉴入口的来源就是 JTraitSources 的第一个真实物品，点击时按同一映射取，不认示意图标。
                int source = frame.Open == null ? 0 : JTraitSources(frame.Open.Key).FirstOrDefault(0);
                if (source > 0 && WeaponCatalogue.TryGet(source, out _)) OpenWeaponCatalogue(source);
                break;
            case JTraitIntentKind.Seals:
                if (frame.Open?.Seal is { } curse) { SelectPage(SoulUIPages.Memories); FocusSealMemory((int)curse); }
                break;
            case JTraitIntentKind.Memory:
                SelectPage(SoulUIPages.Memories);
                break;
        }
    }

    // 输入和绘制共享定向滚动，打开图鉴指向的特性时首帧就定位。
    private static void SyncJTraitScroll(JTraitLayout layout, JTraitAreas areas)
    {
        int limit = Math.Max(0, (int)MathF.Ceiling(layout.Height) - areas.Viewport.Height);
        if (jTraitReveal.Length > 0)
        {
            var row = layout.Rows.FirstOrDefault(item => item.Entry.Key == jTraitReveal);
            if (row != null) traitListScroll = (int)(row.Top - Jpx(12));
            jTraitReveal = "";
        }
        traitListScroll = Math.Clamp(traitListScroll, 0, limit);
    }

    // 宽屏特性页的输入。滚轮滚整列；左键按名录、空结果、索引、顶栏的顺序找命中，页面里的点击一律消费。
    // 右键在内容区里清空查找。输入期间页面不响应鼠标，按键交给输入法。
    private static bool UpdateJTraitsInput()
    {
        SyncJTraitSearch();
        var frame = JTraitSnapshot();
        var areas = JTraitArea();
        var layout = BuildJTraitLayout(frame.Rows, areas.Viewport.Width, traitSelection, jTraitFull);
        int limit = Math.Max(0, (int)MathF.Ceiling(layout.Height) - areas.Viewport.Height);
        SyncJTraitScroll(layout, areas);
        if (JTyping || Main.blockInput) { PlayerInput.ScrollWheelDelta = 0; return true; }
        if (jSearchDismiss) { jSearchDismiss = false; PlayerInput.ScrollWheelDelta = 0; return true; }
        int wheel = PlayerInput.ScrollWheelDelta;
        if (wheel != 0 && areas.Viewport.Contains(jPointer))
        {
            traitListScroll = Math.Clamp(traitListScroll - (int)MathF.Round(wheel / 120f * Jpx(88)), 0, limit);
            PlayerInput.ScrollWheelDelta = 0;
            return true;
        }
        bool press = Main.mouseLeft && Main.mouseLeftRelease, inspect = Main.mouseRight && Main.mouseRightRelease;
        if (!press && !inspect) return false;
        if (inspect)
        {
            Main.mouseRightRelease = false;
            if (areas.Content.Contains(jPointer)) ChangeJQuery(SoulUIPages.Traits, "");
            return true;
        }
        bool hit;
        if (frame.Rows.Length == 0)
        {
            var intent = JTraitEmptyHit(areas.Viewport, frame, jPointer);
            hit = intent.Kind != JTraitIntentKind.None;
            if (hit) ApplyJTraitIntent(intent, 0, frame, areas);
        }
        else
        {
            var found = JTraitReaderHit(layout, areas, jPointer);
            hit = found.Intent.Kind != JTraitIntentKind.None;
            if (hit) ApplyJTraitIntent(found.Intent, found.HeldTop, frame, areas);
        }
        if (!hit)
        {
            var intent = JTraitIndexHit(BuildJTraitIndex(areas), jPointer);
            hit = intent.Kind != JTraitIntentKind.None;
            if (hit) ApplyJTraitIntent(intent, 0, frame, areas);
        }
        // 页面内容没命中再看顶栏（页签、返回、更多、设置、关闭）。切页的同一次按下不能再触发目标页的按钮。
        if (!hit) hit = HandleJiansuHeader(jPointer);
        Main.mouseLeftRelease = false;
        return true;
    }

    // 宽屏特性页 Esc 逐层退回：完整规则 → 展开条目 → 查找 → 已有的返回路径。
    // 退掉一层就返回 true，由调用方拦下这次 Esc；没有可退的一层返回 false，仍由原版关闭界面。
    // 输入焦点那一层交给查找自己处理（ReadJSearch 读原版的退出键），这里不重复退一层。
    private static bool JTraitExitLayer()
    {
        if (JTyping || Main.blockInput) return false;
        if (jTraitFull) { jTraitFull = false; return true; }
        if (traitSelection.Length > 0) { traitSelection = ""; return true; }
        if (jTraitSearch != null) { ChangeJQuery(SoulUIPages.Traits, ""); return true; }
        if (JParent != SoulUIPages.Traits) { SelectPage(JParent); return true; }
        return false;
    }

    // 底部此刻可用的操作：常态只放计数和查找入口；展开时只提示下一步 Esc 的结果；空态不重复正文里已写的内容。
    private static string JTraitHint(JTraitFrame frame)
    {
        if (JTyping) return JFindHelp;
        if (Main.GameUpdateCount < feedbackUntil && feedback.Length > 0) return feedback;
        if (frame.Rows.Length == 0) return frame.Query.Length > 0 ? "可清空查找" : "可切到全部特性";
        int live = frame.Rows.Count(entry => entry.Active);
        string hint = $"生效 {live} · 未生效 {frame.Rows.Length - live} · Ctrl+F 查找";
        if (traitSelection.Length > 0)
            hint += jTraitFull ? " · Esc 收起完整规则" : " · Esc 收起条目";
        else if (frame.Query.Length > 0) hint += " · Esc 清空查找";
        return hint;
    }

    // 宽屏特性页的绘制入口，参照 DrawJiansuPreview：整屏打底，按剑宿画布投影，结束时恢复原批次。
    // 字体没加载或处于紧凑档时返回 false，交给 SoulUIArchive.DrawTraits。
    private static bool DrawJiansuTraits(SoulItem soul, Player player, Rectangle panel)
    {
        var before = jView;
        // UI 绘制层的 panel 已是 UI 逻辑像素。
        jView = SoulJiansuPlacement.Fit(panel.Width, panel.Height);
        if (JCompact || !LoadJiansuFonts()) { jView = before; return false; }
        SyncJTraitSearch();
        var frame = JTraitSnapshot();
        var areas = JTraitArea();
        var layout = BuildJTraitLayout(frame.Rows, areas.Viewport.Width, traitSelection, jTraitFull);
        SyncJTraitScroll(layout, areas);
        Matrix old = Main.UIScaleMatrix;
        Matrix fit = Matrix.CreateScale(jView.Scale) * old;
        SpriteBatch batch = Main.spriteBatch;
        // 游戏按整数截断逻辑宽高，覆盖缩放后屏幕末端的不足一个逻辑像素。
        batch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 0, panel.Width + 1, panel.Height + 1),
            new Rectangle(0, 0, 1, 1), JNight);
        batch.End();
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, fit);
        try
        {
            DrawJiansuBookSky(soul);
            DrawJiansuHeader(soul);
            var index = BuildJTraitIndex(areas);
            DrawJTraitIndex(index, areas, frame, frame.Query);
            if (frame.Rows.Length > 0)
                JTraitClip(areas.Viewport, fit, () => DrawJTraitReader(layout, areas));
            else DrawJTraitEmpty(BuildJTraitEmpty(areas.Viewport, frame));
            // 输入法候选框跟着工具行右端的查找框。
            if (JTyping) Main.instance.DrawWindowsIMEPanel(new Vector2(index.Find.Left, index.Find.Bottom), .8f);
            JLine(0, JBottom, JWidth, JBottom, JGold * .12f);
            DrawJHint(JTraitHint(frame));
        }
        finally
        {
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, RasterizerState.CullNone, null, old);
        }
        return true;
    }
}
