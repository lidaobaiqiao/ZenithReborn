using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 三页新版宽屏（成长、环境、图鉴）和特性名录的实机探针。
// 在真实客户端里触发原版单人自动暂停，把「画布坐标 × 画布缩放 × UI 缩放」换成真实鼠标坐标后走正式输入入口，
// 每一步都断言页面状态确实变了；截图直接读后备缓冲，就是玩家在屏幕上看到的画面。
// 要点的位置一律取自页面自己的布局函数。走完后还要求整个过程中没有任何一个字退回游戏字体。
public sealed partial class JiansuWorldRenderCheck
{
    private bool TestBooks => Environment.GetEnvironmentVariable("ZENITH_JIANSU_BOOKS") == "1";

    private const BindingFlags BooksStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private int booksStage, booksWait, booksStep;
    private readonly List<object> booksLog = [];
    private readonly List<string> booksFailures = [];
    private readonly Dictionary<string, string> booksShots = [];
    private List<(string Label, int Wait, Action Act)> booksPlan = [];
    private object booksRuntime = null!;
    // 对照那一步之前记下的缺字。之后故意查的冷僻字应当被记进缺字记录，除此之外不允许有任何缺字。
    private string[] booksMissingBaseline = [];

    // 每帧走一步：先触发原版自动暂停，暂停成立后排好步骤，按「执行一步、等若干帧」的节奏走完。
    private void RunBooks()
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var soul = this.soul;
        var device = Main.graphics.GraphicsDevice;
        int w = device.PresentationParameters.BackBufferWidth, h = device.PresentationParameters.BackBufferHeight;
        string Tag() => $"{requestedWidth}x{requestedHeight}";

        // ---- 反射小工具：只调剑宿界面自己的函数、只读它自己的字段 ----
        object Call(string name, params object[] args) => typeof(SoulUI).GetMethod(name, BooksStatic)!.Invoke(null, args);
        object Field(string name) => typeof(SoulUI).GetField(name, BooksStatic)!.GetValue(null)!;
        int Int(string name) => (int)Field(name);
        bool Flag(string name) => (bool)Field(name);
        void Set(string name, object value) => typeof(SoulUI).GetField(name, BooksStatic)!.SetValue(null, value);
        object Member(object target, string name) =>
            target.GetType().GetProperty(name, Instance)?.GetValue(target) ?? target.GetType().GetField(name, Instance)?.GetValue(target)!;
        // 此刻的缺字记录：「图集名:字」。
        string[] SnapshotMissing() => ((HashSet<(string Font, string Glyph)>)Field("jMissingGlyphs"))
            .Select(pair => $"{pair.Font}:{pair.Glyph}").OrderBy(name => name, StringComparer.Ordinal).ToArray();
        object Frame() => Call("JBookFrame", false);
        Rectangle Content() => (Rectangle)Member(Frame(), "Content");
        float Scale() => (float)Member(Field("jView"), "Scale");
        // 后备缓冲是原始像素，鼠标也按原始像素给：画布 × 画布缩放 × UI 缩放。
        float Mouse() => Scale() * Main.UIScale;

        // 送一次真实口径的输入，走正式输入入口，结束后还原。给矩形就是点它的中心；wheel 不为 0 时只滚不点。
        void Input(Rectangle r, int wheel = 0)
        {
            int ow = Main.screenWidth, oh = Main.screenHeight, x = Main.mouseX, y = Main.mouseY, sw = PlayerInput.ScrollWheelDelta;
            bool left = Main.mouseLeft, release = Main.mouseLeftRelease, paused = Main.gamePaused;
            var keys = Main.keyState; var old = Main.oldKeyState;
            try
            {
                float factor = Mouse();
                Main.screenWidth = w; Main.screenHeight = h;
                Main.mouseX = (int)MathF.Round(r.Center.X * factor);
                Main.mouseY = (int)MathF.Round(r.Center.Y * factor);
                Main.mouseLeft = wheel == 0;
                Main.mouseLeftRelease = wheel == 0;
                Main.oldKeyState = new KeyboardState();
                Main.keyState = new KeyboardState();
                PlayerInput.ScrollWheelDelta = wheel;
                Call("UpdateJiansuInput", true);
            }
            finally
            {
                Main.screenWidth = ow; Main.screenHeight = oh; Main.mouseX = x; Main.mouseY = y;
                Main.mouseLeft = left; Main.mouseLeftRelease = release; Main.keyState = keys; Main.oldKeyState = old;
                PlayerInput.ScrollWheelDelta = sw; Main.gamePaused = paused;
            }
        }
        // 此刻的后备缓冲存成图片，并记下摘要。
        void Photo(string name)
        {
            string file = $"P-{name}-{Tag()}.png";
            string path = Path.Combine(output, file);
            var pixels = new Color[w * h];
            device.GetBackBufferData(pixels);
            // 文件写完并关闭以后才算摘要，否则摘要读取会被自己占着的写句柄挡住。
            using (var texture = new Texture2D(device, w, h))
            {
                texture.SetData(pixels);
                using var png = File.Create(path);
                texture.SaveAsPng(png, w, h);
            }
            booksShots[file] = Hash(path);
        }
        void Check(bool ok, string label)
        {
            booksLog.Add(new { label, ok });
            if (!ok) booksFailures.Add(label);
        }
        void Flush(bool passed, string[] missing, string[] control)
        {
            File.WriteAllText(Path.Combine(output, $"P-books-{Tag()}.json"), JsonSerializer.Serialize(new
            {
                passed, offscreen = false, paused = Main.gamePaused, uiScale = Main.UIScale, w, h,
                runtime = booksRuntime,
                view = new { scale = Scale(), canvasWidth = (int)Member(Field("jView"), "CanvasWidth"), canvasHeight = (int)Member(Field("jView"), "CanvasHeight") },
                failedStep = booksStep, steps = booksPlan.Count, failures = booksFailures, missingGlyphs = missing, controlGlyphs = control,
                log = booksLog, shots = booksShots,
                testedPackageSha256 = Hash(Path.Combine(saveRoot, "Mods", "ZenithReborn.tmod"))
            }, new JsonSerializerOptions { WriteIndented = true }));
        }

        // ---- 取位置：全部来自页面自己的布局函数 ----
        Rectangle Tab(int page) => (Rectangle)Call("JTabBounds", SoulUIPages.Index(page));
        object ReadEnv() => Call("JEnvRead", soul);
        object EnvAreas() => Call("JEnvLayout", Frame());
        Rectangle EnvItem(int index) => (Rectangle)Call("JEnvItemRect", Call("JEnvStripLayout", ReadEnv(), EnvAreas()), index, EnvAreas());
        Rectangle EnvButton(string kind)
        {
            foreach (var button in (Array)Call("JEnvButtons", ReadEnv(), Member(EnvAreas(), "Actions"), false))
                if (Member(Member(button, "Intent")!, "Kind")!.ToString() == kind) return (Rectangle)Member(button, "Rect")!;
            throw new InvalidOperationException($"环境页操作行里没有「{kind}」按钮");
        }
        object Layout() => Call("JCatBuildLayout", Content(), Call("JCatSnapshot", soul, Content()), Int("jCatScroll"));
        Rectangle CatPart(string part) => (Rectangle)Member(Layout(), part);
        int Number(int order) => ((IReadOnlyList<WeaponCatalogueEntry>)Member(Layout(), "Entries")!)[order].Number;
        Rectangle Icon(int order)
        {
            var shelf = CatPart("Shelf");
            var at = ((Dictionary<int, Vector2>)Member(Layout(), "Centers")!)[Number(order)];
            return new((int)(shelf.X + at.X) - 2, (int)(shelf.Y + at.Y - Int("jCatScroll")) - 2, 4, 4);
        }
        Rectangle TraitViewport() => (Rectangle)Member(Call("JTraitArea"), "Viewport");

        if (booksStage == 0)
        {
            // 使用原版的背包自动暂停，不走替换时间的测试分支。
            typeof(Main).GetField("autoPause", BooksStatic)!.SetValue(null, true);
            Main.playerInventory = true;
            booksStage = 1; delay = 5; return;
        }
        if (booksStage == 1)
        {
            if (!Main.gamePaused)
            {
                if (++booksWait > 240) throw new InvalidOperationException("未触发原版单人自动暂停");
                delay = 1; return;
            }
            Check(Main.instance.IsActive, "真实单人自动暂停，窗口仍前台活跃");
            Check(Int("page") == SoulUIPages.Weapons, "原生入口打开剑阵");
            booksRuntime = new
            {
                screenWidth = Main.screenWidth, screenHeight = Main.screenHeight, uiScale = Main.UIScale,
                backBufferWidth = w, backBufferHeight = h, scale = Scale(), mouseFactor = Mouse(),
                pixelScale = (float)typeof(SoulUI).GetProperty("JPixelScale", BooksStatic)!.GetValue(null)!
            };
            booksPlan = Build();
            booksStage = 2; delay = 30; return;
        }
        if (booksStep < booksPlan.Count)
        {
            var step = booksPlan[booksStep++];
            // 一步一包：失败只记下完整堆栈，后面的步骤照常跑，回执每步都落盘。
            try { step.Act(); }
            catch (Exception error)
            {
                // 反射调用里抛出的异常要剥掉外层包装，留游戏代码自己的堆栈。
                Exception real = error; while (real is TargetInvocationException && real.InnerException != null) real = real.InnerException;
                booksFailures.Add($"{step.Label}：{real.Message}");
                booksLog.Add(new { step.Label, error = real.ToString() });
            }
            Flush(false, Array.Empty<string>(), Array.Empty<string>());
            delay = step.Wait; return;
        }
        // 收尾：对照那一步故意查的冷僻字必须被缺字记录记下（证明记录没有漏报）；除此之外不允许有任何字退回游戏字体。
        var control = SnapshotMissing().Except(booksMissingBaseline).ToArray();
        Check(control.Contains("InkBody:龘"), control.Length == 0 ? "缺字记录能记下图集里没有的字（对照）" : "缺字记录能记下图集里没有的字（对照，实际记下：" + string.Join(" ", control) + "）");
        var missing = booksMissingBaseline;
        Check(missing.Length == 0, missing.Length == 0 ? "走完四页没有缺字" : "走完四页没有缺字（缺：" + string.Join(" ", missing) + "）");
        bool passed = booksFailures.Count == 0;
        Flush(passed, missing, control);
        finished = true;
        Environment.ExitCode = passed ? 0 : 1;
        Main.instance.Exit();
        return;

        // 一次完整的走查：成长 → 环境 → 图鉴 → 特性 → 回剑阵。每一步自带「做什么」和「之后等多少帧」。
        List<(string Label, int Wait, Action Act)> Build()
        {
            var plan = new List<(string, int, Action)>();
            void Step(string label, int wait, Action act) => plan.Add((label, wait, act));
            int groups = (bool)Member(Call("JGrowthData", soul), "TrialsAllowed")! ? 4 : 3;

            // ---------- 剑阵：页面画的是 Item.Name，先核对图鉴登记的每一把剑与寄宿的剑，名字三套图集都整段收齐 ----------
            // 剑名印章整名收齐才用标题字，缺一个字整名落到正文字，正文也缺才逐字退回游戏字体。
            // 这里直接问图集，不靠后面某一步恰好把它画出来。Item.Name 不带词缀，所以不用管词缀。
            // 背包里的其它物品（例如剑魂本身）不会进剑名印章，只可能出现在用正文、楷体画的名单里，按这两套核对。
            Step("剑阵-剑名整段对照", 1, () =>
            {
                var fonts = new[] { "jTitle", "jBody", "jKai" }.Select(name => (SoulInkFont)Field(name)).ToArray();
                var swords = WeaponCatalogue.All.SelectMany(entry => entry.Types)
                    .Concat(soul.Stored.Where(item => !item.IsAir).Select(item => item.type)).Distinct().ToArray();
                var others = Main.LocalPlayer.inventory.Where(item => !item.IsAir).Select(item => item.type).Distinct().Except(swords).ToArray();
                var missing = new List<string>();
                foreach (int type in swords)
                    foreach (var font in fonts)
                        if (!font.Covers(new Item(type).Name)) missing.Add($"{font.Name}:{new Item(type).Name}");
                foreach (int type in others)
                    foreach (var font in fonts.Skip(1))
                        if (!font.Covers(new Item(type).Name)) missing.Add($"{font.Name}:{new Item(type).Name}");
                Check(missing.Count == 0, missing.Count == 0
                    ? $"{swords.Length} 种剑名三套图集都整段收齐，背包里另外 {others.Length} 种物品的名字正文与楷体收齐"
                    : "名字有缺字：" + string.Join(" ", missing.Take(12)));
            });
            Step("剑阵-起手截图", 30, () => Photo("00-剑阵-起手"));

            // ---------- 成长：页签进页，六枚封印逐个点开读面，换二级导航，开剑位与魂芯读面，开旅程读面 ----------
            Step("成长-进页", 50, () => Input(Tab(SoulUIPages.Memories)));
            Step("成长-落定", 1, () => { Check(Int("page") == SoulUIPages.Memories, "页签点得进成长页"); Photo("10-成长-落定"); });
            for (int seal = 0; seal < 6; seal++)
            {
                int index = seal;
                Step($"成长-点封印{index}", 45, () => Input((Rectangle)Call("JGrowthSealRect", Call("JGrowthStage", Content()), index)));
                Step($"成长-封印{index}读面", 1, () =>
                {
                    Check(Int("jGrowthSeal") == index, $"封印 {index} 的读面点得开");
                    Photo($"11-{index}-成长-封印读面");
                });
                if (seal != 0) continue;
                Step("成长-封印读面往下翻", 14, () => Input((Rectangle)Call("JGrowthReaderBounds", Frame()), -360));
                Step("成长-封印读面下半", 1, () => Photo("12-成长-封印读面下半"));
            }
            for (int section = 1; section < groups; section++)
            {
                int s = section;
                Step($"成长-二级导航{s}", 45, () => Input((Rectangle)Call("JGrowthNavItem", Call("JGrowthNav", Content()), s, groups)));
                Step($"成长-二级导航{s}落定", 1, () =>
                {
                    Check(Int("jGrowthSection") == s, $"二级导航第 {s} 项点得中");
                    Photo($"13-{s}-成长-二级导航");
                });
                // 试炼节点点了会切去试炼页，这里不点；剑位（五列）与魂芯（三列）各点前三格。
                if (s == 3) continue;
                for (int node = 0; node < 3; node++)
                {
                    int n = node;
                    Step($"成长-导航{s}-点节点{n}", 35, () => Input((Rectangle)Call("JGrowthGridNode", Call("JGrowthStage", Content()), s == 1 ? 5 : 3, n)));
                    Step($"成长-导航{s}-节点{n}读面", 1, () =>
                    {
                        Check(Flag(s == 1 ? "jGrowthSlotOpen" : "jGrowthCoreOpen"), $"第 {s} 项的第 {n} 个节点点得开");
                        Photo($"14-{s}-{n}-成长-节点读面");
                    });
                }
            }
            Step("成长-回六封印", 40, () => Input((Rectangle)Call("JGrowthNavItem", Call("JGrowthNav", Content()), 0, groups)));
            Step("成长-回六封印落定", 1, () => Check(Int("jGrowthSection") == 0, "二级导航点得回六封印"));
            Step("成长-旅程详情", 45, () => Input((Rectangle)Call("JGrowthJourneyButton", Call("JGrowthJourneyRow", Content()))));
            Step("成长-旅程读面", 1, () => { Check(Flag("jGrowthJourneyOpen"), "旅程详情点得开"); Photo("15-成长-旅程读面"); });

            // ---------- 环境：二十一境全部标成已收集后逐境查阅，点长卷、开详解、翻下半、开规则、收规则、收详解 ----------
            Step("环境-全部收集并进页", 50, () =>
            {
                // 二十一境都标成已收集，每一境的摘要与详解才会画全文。
                soul.EnvironmentCollection = EnvironmentRules.All;
                Set("jEnvFrame", null);
                Input(Tab(SoulUIPages.Environments));
            });
            Step("环境-落定", 1, () => { Check(Int("page") == SoulUIPages.Environments, "页签点得进环境页"); Photo("20-环境-落定"); });
            for (int env = 1; env <= 21; env++)
            {
                int id = env;
                Step($"环境-查阅{id}", 10, () => { Set("environmentFocus", id); Set("jEnvFocusInit", true); Set("jEnvFrame", null); });
                if (id is 1 or 2 or 5 or 7 or 10 or 13 or 15 or 18 or 21)
                    Step($"环境-查阅{id}截图", 1, () => Photo($"21-{id:D2}-环境-查阅"));
            }
            Step("环境-长卷回到开头", 20, () => { Set("jEnvStripScroll", 0); Set("jEnvScrollAt", -10f); });
            Step("环境-点长卷第三项", 30, () => Input(EnvItem(2)));
            Step("环境-点长卷落定", 1, () =>
            {
                var hits = (EnvironmentAttributeDefinition[])Member(ReadEnv(), "Hits")!;
                Check(hits.Length > 2 && Int("environmentFocus") == (int)hits[2].Id, "长卷条目点得中");
                Photo("22-环境-点选长卷");
            });
            Step("环境-点详解", 45, () => Input(EnvButton("Reader")));
            Step("环境-详解落定", 1, () => { Check(Flag("jEnvReaderOpen"), "详解点得开"); Photo("23-环境-详解"); });
            Step("环境-详解往下翻", 14, () => Input((Rectangle)Member(EnvAreas(), "Reader"), -360));
            Step("环境-详解下半", 1, () => Photo("24-环境-详解下半"));
            // 长卷标题行右端的第三个控件是「收集与常驻规则」。
            Step("环境-点收集与常驻规则", 45, () => Input((Rectangle)((ITuple)Call("JEnvStripControls", EnvAreas()))[2]!));
            Step("环境-规则落定", 1, () => { Check(Flag("jEnvHelpOpen"), "收集与常驻规则点得开"); Photo("25-环境-收集与常驻"); });
            Step("环境-收起规则", 30, () => Input((Rectangle)Call("JEnvCloseRect", (Rectangle)Member(EnvAreas(), "Reader"))));
            Step("环境-规则收起", 1, () =>
            {
                Check(!Flag("jEnvHelpOpen") && Flag("jEnvReaderOpen"), "收起说明后详解还在");
                Photo("26-环境-收起说明");
            });
            Step("环境-收起详解", 30, () => Input((Rectangle)Call("JEnvCloseRect", (Rectangle)Member(EnvAreas(), "Reader"))));
            Step("环境-详解收起", 1, () => Check(!Flag("jEnvReaderOpen"), "详解点得收"));

            // ---------- 图鉴：进页，范围下拉选「当前持有」再重置，逐把开剑籍，翻下半，展开完整规则，收剑籍，架子往下翻 ----------
            Step("图鉴-进页", 50, () => Input(Tab(SoulUIPages.Catalogue)));
            Step("图鉴-落定", 1, () => { Check(Int("page") == SoulUIPages.Catalogue, "页签点得进图鉴"); Photo("30-图鉴-落定"); });
            Step("图鉴-点范围", 30, () => Input((Rectangle)Call("JCatFilterBounds", Layout(), 0)));
            Step("图鉴-下拉落定", 1, () => { Check(Int("jCatMenu") == 0, "范围下拉点得开"); Photo("31-图鉴-下拉"); });
            Step("图鉴-选当前持有", 45, () =>
            {
                var menu = (ITuple)Call("JCatMenuData", Call("JCatSnapshot", soul, Content()), Layout());
                var bounds = (Rectangle)menu[2]!;
                float y = bounds.Y + (float)Call("Jpx", 8f) + (float)Call("Jpx", 40f) * 1.5f;
                Input(new Rectangle(bounds.Center.X - 2, (int)y - 2, 4, 4));
            });
            Step("图鉴-当前持有落定", 1, () => { Check(Int("weaponScope") == 1, "下拉里选得到「当前持有」"); Photo("32-图鉴-当前持有"); });
            Step("图鉴-重置筛选", 45, () => Input((Rectangle)Call("JCatFilterBounds", Layout(), 4)));
            Step("图鉴-重置落定", 1, () => Check(Int("weaponScope") == 0, "重置筛选点得动"));
            for (int weapon = 0; weapon < 6; weapon++)
            {
                int index = weapon;
                Step($"图鉴-开第{index}把剑的剑籍", 45, () => Input(Icon(index)));
                Step($"图鉴-第{index}把剑籍落定", 1, () =>
                {
                    Check(Flag("jCatOpen") && Int("weaponFocus") == Number(index), $"第 {index} 把剑的剑籍点得开");
                    if (index is 0 or 2 or 5) Photo($"33-{index}-图鉴-剑籍");
                });
            }
            Step("图鉴-剑籍往下翻", 14, () => Input((Rectangle)Call("JCatReaderBounds", Content()), -480));
            Step("图鉴-剑籍下半", 1, () => Photo("34-图鉴-剑籍下半"));
            Step("图鉴-展开完整规则", 30, () => { Set("jCatFullKey", "攻击与能力"); Set("jCatReaderScroll", 0); });
            Step("图鉴-完整规则", 1, () => Photo("35-图鉴-完整规则"));
            Step("图鉴-收起剑籍", 45, () => Input((Rectangle)Call("JCatReaderClose", Call("JCatReaderInner", Call("JCatReaderBounds", Content())))));
            Step("图鉴-剑籍收起", 1, () => Check(!Flag("jCatOpen"), "剑籍点得收"));
            Step("图鉴-架子往下翻", 20, () => Input(CatPart("Shelf"), -360));
            Step("图鉴-架子下半", 1, () => { Check(Int("jCatScroll") > 0, "架子的滚轮滚得动"); Photo("36-图鉴-架子下半"); });

            // ---------- 特性名录：进页，逐类切换，展开第一条，展开完整规则 ----------
            Step("特性-进页", 50, () => Input(Tab(SoulUIPages.Traits)));
            Step("特性-落定", 1, () => { Check(Int("page") == SoulUIPages.Traits, "页签点得进特性名录"); Photo("40-特性-落定"); });
            for (int category = 1; category <= 7; category++)
            {
                int c = category;
                Step($"特性-分类{c}", 30, () => Input(((Rectangle[])Member(Call("BuildJTraitIndex", Call("JTraitArea")), "Categories")!)[c]));
                Step($"特性-分类{c}落定", 1, () =>
                {
                    Check((int)Member(Call("JTraitSnapshot"), "Category")! == c, $"特性分类第 {c} 类点得中");
                    if (c is 1 or 4 or 7) Photo($"41-{c}-特性-分类");
                });
            }
            Step("特性-展开第一条", 45, () =>
            {
                var viewport = TraitViewport();
                Input(new Rectangle(viewport.X + 6, viewport.Y + 6, 4, 4));
            });
            Step("特性-第一条展开", 1, () =>
            {
                Check(((string)Field("traitSelection")).Length > 0, "特性条目点得开");
                Photo("42-特性-条目展开");
            });
            // 暂停时游戏时钟不走，正文淡入必须按翻阅时钟计时，否则展开后整片空白。
            Step("特性-正文淡入", 30, () => Check((float)Field("jTraitBodyAlpha") > .99f, "暂停时特性正文淡入到位"));
            Step("特性-展开完整规则", 30, () => Set("jTraitFull", true));
            Step("特性-完整规则", 1, () => Photo("43-特性-完整规则"));

            // ---------- 图鉴查找：正常的词要有结果；再故意查一个图集里没有的冷僻字，给收尾的缺字对照用 ----------
            Step("查找-进图鉴", 50, () => Input(Tab(SoulUIPages.Catalogue)));
            Step("查找-铜", 40, () => Call("ChangeJQuery", SoulUIPages.Catalogue, "铜"));
            Step("查找-铜落定", 1, () => Photo("44-图鉴-查找铜"));
            Step("查找-记下缺字基线", 1, () => booksMissingBaseline = SnapshotMissing());
            Step("查找-冷僻字", 40, () => Call("ChangeJQuery", SoulUIPages.Catalogue, "龘"));
            Step("查找-冷僻字落定", 1, () => Photo("45-图鉴-查找冷僻字"));
            Step("查找-清空", 20, () => Call("ChangeJQuery", SoulUIPages.Catalogue, ""));

            // ---------- 回剑阵 ----------
            Step("回剑阵", 50, () => Input(Tab(SoulUIPages.Weapons)));
            Step("剑阵-返回落定", 1, () => { Check(Int("page") == SoulUIPages.Weapons, "页签点得回剑阵"); Photo("50-剑阵-返回"); });
            return plan;
        }
    }
}
