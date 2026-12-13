using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 用隔离角色和世界进入正常图层，比较旧界面、剑宿和切回结果。
public sealed partial class JiansuWorldRenderCheck : ModSystem
{
    private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    private string output;
    private bool entering, finished;
    private SoulItem soul;
    private byte[] original;
    private int stage = -1, delay, requestedWidth, requestedHeight;
    private bool defaultJiansu, rememberedLegacy, rememberedJiansu;
    private string legacyBefore, preview, legacyAfter, image;
    private bool offscreen;
    private int actualWidth, actualHeight;
    private string saveRoot;
    private object arrangement, firstVisit;
    private string firstPlayerPath;
    private bool Fresh => Environment.GetEnvironmentVariable("ZENITH_JIANSU_FIRST") == "1";
    private bool TestArrangement => Environment.GetEnvironmentVariable("ZENITH_JIANSU_ARRANGEMENT") == "1";
    private object hosting, tracks;
    private readonly Dictionary<string, string> trackScreenshots = [];
    private bool TestTracks => Environment.GetEnvironmentVariable("ZENITH_JIANSU_TRACKS") == "1";
    private bool TestHosting => Environment.GetEnvironmentVariable("ZENITH_JIANSU_HOSTING") == "1";
    private bool TestV21 => Environment.GetEnvironmentVariable("ZENITH_JIANSU_V21") == "1";
    private bool TestSky => Environment.GetEnvironmentVariable("ZENITH_JIANSU_SKY") == "1";
    private long skyStart;
    private int skyFrames;
    private double skySeconds;
    private bool skyTimed;

    public override void Load()
    {
        if (Main.dedServ) return;
        output = Environment.GetEnvironmentVariable("ZENITH_JIANSU_GPU");
        if (string.IsNullOrWhiteSpace(output)) return;
        requestedWidth = int.Parse(Environment.GetEnvironmentVariable("ZENITH_JIANSU_WIDTH"));
        requestedHeight = int.Parse(Environment.GetEnvironmentVariable("ZENITH_JIANSU_HEIGHT"));
        Main.OnPreDraw += BeforeDraw;
        Main.OnPostDraw += AfterDraw;
    }

    public override void Unload()
    {
        Main.OnPreDraw -= BeforeDraw;
        Main.OnPostDraw -= AfterDraw;
    }

    private void BeforeDraw(GameTime time)
    {
        if (finished) return;
        try
        {
            if (Main.gameMenu)
            {
                if (!entering && Main.menuMode == 0) EnterWorld();
                return;
            }
            if (soul == null)
            {
                Prepare(Main.LocalPlayer);
                delay = 8;
            }
            if (TestMotion) DriveInteraction();
        }
        catch (Exception error) { Fail(error); }
    }

    private void EnterWorld()
    {
        entering = true;
        saveRoot = Path.GetFullPath(Main.SavePath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!Path.GetFileName(Path.TrimEndingDirectorySeparator(saveRoot)).StartsWith("jiansu-b1-profile-", StringComparison.Ordinal))
            throw new InvalidOperationException("剑宿夹具需要独立游戏目录。");
        string name = Fresh ? "剑宿初入" : "测试";
        if (Fresh)
        {
            if (Directory.EnumerateFiles(Path.Combine(saveRoot,"Players")).Any() ||
                File.Exists(Path.Combine(saveRoot,"ModConfigs","ZenithReborn.interface")))
                throw new InvalidOperationException("首次进入必须从没有角色和界面偏好的独立目录开始。");
            var created = new Player { name = name };
            CreateLoadout(created, TestHosting, TestTracks, TestArrangement);
            Terraria.IO.PlayerFileData.CreateAndSave(created);
        }
        Main.LoadPlayers();
        Main.LoadWorlds();
        var player = Main.PlayerList.FirstOrDefault(file => file.Name == name && !file.IsCloudSave && InProfile(file.Path));
        var world = Main.WorldList.FirstOrDefault(file => Path.GetFileNameWithoutExtension(file.Path) == "测试" && !file.IsCloudSave && InProfile(file.Path));
        if (player == null || world == null)
            throw new InvalidOperationException("隔离测试角色或世界缺失。");
        firstPlayerPath = player.Path;
        player.SetAsActive();
        world.SetAsActive();
        Main.autoSave = false;
        Main.netMode = NetmodeID.SinglePlayer;
        Main.menuMode = 10;
        WorldGen.playWorld();
    }

    private bool InProfile(string path) => Path.GetFullPath(path).StartsWith(saveRoot, StringComparison.OrdinalIgnoreCase);

    private void Prepare(Player player)
    {
        soul = Fresh ? player.inventory[0].ModItem as SoulItem : CreateLoadout(player, TestHosting || TestMotion, TestTracks, TestArrangement);
        if (soul == null) throw new InvalidOperationException("新角色读回后没有起始剑魂。");
        Main.mouseItem = new Item();
        // tML 首次启动可能按显示器 DPI 覆盖隔离配置，进入世界后使用本次指定的缩放。
        if (Environment.GetEnvironmentVariable("ZENITH_JIANSU_SCALE") is { } scale)
            Main.UIScale = float.Parse(scale, System.Globalization.CultureInfo.InvariantCulture);
        Main.mapFullscreen = Main.hideUI = false;
        SoulUI.Open(soul);
        original = Snapshot();
    }

    internal static SoulItem CreateLoadout(Player player, bool hosting, bool tracks, bool arrangement)
    {
        var soul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached = true;
        soul.Kills = SoulProgress.Eye | SoulProgress.Evil;
        soul.Cores = 1;
        soul.OreCollectionMask = OreFamily.AllMaterials;
        int[] mains = [ItemID.CopperShortsword, ItemID.Starfury, ItemID.SilverShortsword];
        int[] supports = [ItemID.IronBroadsword, ItemID.GoldBroadsword, ItemID.PlatinumBroadsword, ItemID.CopperBroadsword];
        int[] bag = [ItemID.WoodenSword, ItemID.BoneSword, ItemID.BladeofGrass, ItemID.Frostbrand, ItemID.IceSickle,
            ItemID.IceBlade, ItemID.FalconBlade, ItemID.Cutlass, ItemID.Keybrand, ItemID.Katana, ItemID.BloodButcherer];
        for (int i = 0; i < mains.Length; i++) soul.Hosts[i] = new Item(mains[i]);
        for (int i = 0; i < supports.Length; i++) soul.SupportHosts[i] = new Item(supports[i]);
        soul.ForestHosts[0] = new Item(ItemID.Muramasa);
        soul.ForestHosts[1] = new Item(ItemID.EnchantedSword);
        soul.LegendaryHost = new Item(ItemID.TerraBlade);
        if (arrangement) JiansuArrangementProbe.FillSlots(soul);
        if (tracks)
        {
            for (int i = 0; i < supports.Length; i++) soul.SupportHosts[i] = new Item(WoodTypes.Types[i]);
        }
        if (hosting) soul.SupportHosts[2] = new Item();
        soul.RefreshStats();
        for (int i = 0; i < 50; i++) player.inventory[i] = new Item();
        player.inventory[0] = soul.Item;
        for (int i = 0; i < bag.Length; i++) player.inventory[i + 1] = new Item(bag[i]);
        if (hosting)
        {
            player.inventory[4].Prefix(PrefixID.Legendary);
            player.inventory[4].favorited = true;
        }
        player.selectedItem = 0;
        return soul;
    }

    private void AfterDraw(GameTime time)
    {
        if (finished || Main.gameMenu || soul == null || --delay > 0) return;
        if (TestSky && stage == 1 && !skyTimed)
        {
            if (skyStart == 0) skyStart = Environment.TickCount64;
            skyFrames++;
            if (Environment.TickCount64 - skyStart < 3000) return;
            skySeconds = (Environment.TickCount64 - skyStart) / 1000d;
            skyTimed = true;
        }
        try
        {
            if (!SoulUI.IsEditing(soul)) throw new InvalidOperationException("魂域在截图前已关闭。");
            // 三页新版宽屏的实机探针走自己的步骤，不进旧界面往返。入口放在阶段开关之前：开关每来一帧就把阶段号加一。
            if (TestBooks) { RunBooks(); return; }
            if (TestMotion) { MeasureAndCaptureMotion(); return; }
            switch (stage++)
            {
                case -1:
                    defaultJiansu = (bool)typeof(SoulUI).GetField("jiansuPreview", Hidden).GetValue(null);
                    if (!defaultJiansu) throw new InvalidOperationException("全新客户端没有默认进入剑宿。");
                    string first = $"B-首次进入剑宿-{requestedWidth}x{requestedHeight}.png";
                    string firstHash = Capture(first);
                    if (Fresh)
                    {
                        var data = new Terraria.ModLoader.IO.TagCompound();
                        soul.SaveData(data);
                        if (data.ContainsKey("jiansuPositions") || data.ContainsKey("jiansuPreset") ||
                            (int)typeof(SoulUI).GetField("jTrackFocus", Hidden).GetValue(null) != -1)
                            throw new InvalidOperationException("首帧含预设、手动坐标或已点选状态。");
                        var points = JiansuArrangementProbe.Nodes(soul);
                        firstVisit = new
                        {
                            image = first, sha256 = firstHash, preset = JiansuArrangementProbe.Preset(soul),
                            customPositions = JiansuArrangementProbe.ReadPositions(soul).Length,
                            newPlayer = true, plr = Hash(firstPlayerPath), tplr = Hash(Path.ChangeExtension(firstPlayerPath,".tplr")),
                            slots = points.Select(pair => new { id = pair.Key, x = pair.Value.X, y = pair.Value.Y }).ToArray(),
                            paused = points.Keys.Where(id => !soul.Active.Concat(soul.Supports).Contains(soul.ItemAt(id))).ToArray()
                        };
                    }
                    Switch();
                    rememberedLegacy = ReloadPreference(false);
                    delay = 4;
                    break;
                case 0:
                    legacyBefore = Capture($"B-旧界面-切换前-{requestedWidth}x{requestedHeight}.png");
                    Switch();
                    rememberedJiansu = ReloadPreference(true);
                    delay = 4;
                    break;
                case 1:
                    image = $"B1-同心环-{requestedWidth}x{requestedHeight}.png";
                    preview = Capture(image);
                    if (TestArrangement && Environment.GetEnvironmentVariable("ZENITH_JIANSU_SKY") == "1")
                        CaptureStarmaps();
                    if (TestArrangement)
                        arrangement = JiansuArrangementProbe.Run(soul, requestedWidth, requestedHeight, state =>
                            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, $"D-{state}-{requestedWidth}x{requestedHeight}.png")));
                    if (TestHosting)
                        hosting = JiansuHostingProbe.Run(soul, Main.LocalPlayer, requestedWidth, requestedHeight, state =>
                            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, $"E-{state}-{requestedWidth}x{requestedHeight}.png")),
                            pageInput: (state, pointer, press) => CaptureAtRequestedSize(Main.graphics.GraphicsDevice,
                                state == null ? null : Path.Combine(output, $"UI-{state}-{requestedWidth}x{requestedHeight}.png"), pointer, press));
                    if (TestV21) CaptureV21();
                    if (TestSky) CaptureSkyV3();
                    if (TestTracks)
                        tracks = JiansuTrackCheck.RunUi(soul, requestedWidth, requestedHeight, state =>
                        {
                            string filename = $"F-{state}-{requestedWidth}x{requestedHeight}.png";
                            string path = Path.Combine(output, filename);
                            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, path);
                            trackScreenshots.Add(filename, Hash(path));
                        });
                    Switch();
                    delay = 4;
                    break;
                default:
                    legacyAfter = Capture($"B-旧界面-切换回-{requestedWidth}x{requestedHeight}.png");
                    Report();
                    break;
            }
        }
        catch (Exception error) { Fail(error); }
    }

    private static bool ReloadPreference(bool expected)
    {
        var field = typeof(SoulUI).GetField("jiansuPreview", Hidden);
        field.SetValue(null, !expected);
        typeof(SoulUI).GetMethod("RestoreJiansuPreference", Hidden).Invoke(null,null);
        return (bool)field.GetValue(null) == expected &&
            File.ReadAllText(Path.Combine(Main.SavePath,"ModConfigs","ZenithReborn.interface")).Trim() == (expected ? "jiansu" : "legacy");
    }

    private static void Switch()
    {
        const string key = "ZenithReborn/ToggleJiansu";
        var triggers = PlayerInput.Triggers.JustPressed.KeyStatus;
        // 隐藏的客户端某一帧可能尚未填充按键字典，模拟输入前补上默认的未按状态。
        triggers.TryAdd("ZenithReborn/OpenSoul", false);
        triggers.TryGetValue(key, out bool previous);
        var previewState = typeof(SoulUI).GetField("jiansuPreview", Hidden);
        bool wasPreview = (bool)previewState.GetValue(null);
        try
        {
            triggers[key] = true;
            ModContent.GetInstance<SoulUI>().PostUpdateInput();
        }
        finally { triggers[key] = previous; }
        if ((bool)previewState.GetValue(null) == wasPreview)
            throw new InvalidOperationException("正式输入入口没有响应切换键。");
    }

    private string Capture(string name)
    {
        var device = Main.graphics.GraphicsDevice;
        actualWidth = device.PresentationParameters.BackBufferWidth;
        actualHeight = device.PresentationParameters.BackBufferHeight;
        string path = Path.Combine(output, name);
        offscreen = actualWidth != requestedWidth || actualHeight != requestedHeight;
        if (!offscreen)
            MultiplayerFixtureSession.CaptureBackBuffer(path);
        else
            // 系统限制窗口大小时，在同一个已加载世界中以目标尺寸重放正式界面。
            CaptureAtRequestedSize(device, path);
        return Hash(path);
    }

    // 在同一隔离世界抽取不同密度的视觉样本，结束后恢复物品引用和输入。
    private void CaptureStarmaps()
    {
        var keys = Main.keyState;
        var clock = typeof(SoulUI).GetField("jClock",Hidden);
        var clear = typeof(SoulUI).GetMethod("ClearJMotion",Hidden);
        object now = clock.GetValue(null);
        var slots = (soul.Hosts,soul.SupportHosts,soul.AdditionalSupports,soul.ForestHosts,soul.CrownHosts,soul.LegendaryHost);
        void CaptureSky(string name) => CaptureAtRequestedSize(Main.graphics.GraphicsDevice,
            Path.Combine(output,$"Sky-{name}-{requestedWidth}x{requestedHeight}.png"));
        try
        {
            Main.keyState = new KeyboardState(Keys.O);
            CaptureSky("观星");
            Main.keyState = new KeyboardState(Keys.LeftAlt);
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice,null);
            clock.SetValue(null,(double)now+.3);
            CaptureSky("全部剑名");
            Main.keyState = default;
            soul.LegendaryHost = new Item();
            soul.AdditionalSupports = [];
            soul.ForestHosts = [new Item(),new Item()];
            soul.CrownHosts = [new Item(),new Item()];
            foreach (int count in new[]{15,7,2})
            {
                soul.Hosts = slots.Hosts.Select((item,i)=>i<Math.Min(10,count) ? item : new Item()).ToArray();
                soul.SupportHosts = slots.SupportHosts.Select((item,i)=>i<count-10 ? item : new Item()).ToArray();
                soul.RefreshStats();
                clear.Invoke(null,null);
                CaptureSky($"{count}剑");
            }
        }
        finally
        {
            (soul.Hosts,soul.SupportHosts,soul.AdditionalSupports,soul.ForestHosts,soul.CrownHosts,soul.LegendaryHost)=slots;
            soul.RefreshStats();
            Main.keyState = keys;
            clock.SetValue(null,now);
            clear.Invoke(null,null);
        }
    }

    private void CaptureAtRequestedSize(GraphicsDevice device, string path, Point? pointer = null, bool press = false)
    {
        var saved = device.GetRenderTargets();
        var viewport = device.Viewport;
        int oldWidth = Main.screenWidth, oldHeight = Main.screenHeight;
        var mouse = new Point(Main.mouseX, Main.mouseY);
        bool left = Main.mouseLeft, edge = Main.mouseLeftRelease;
        using var target = new RenderTarget2D(device, requestedWidth, requestedHeight);
        try
        {
            Main.screenWidth = (int)(requestedWidth / Main.UIScale);
            Main.screenHeight = (int)(requestedHeight / Main.UIScale);
            Main.mouseX = pointer?.X ?? -100;
            Main.mouseY = pointer?.Y ?? -100;
            Main.mouseLeft = pointer.HasValue;
            Main.mouseLeftRelease = press;
            device.SetRenderTarget(target);
            device.Clear(Color.Black);
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, RasterizerState.CullNone, null, Main.UIScaleMatrix);
            try { typeof(SoulUI).GetMethod("Draw", Hidden).Invoke(null, null); }
            finally { Main.spriteBatch.End(); }
            if (path == null) return;
            using var png = File.Create(path);
            target.SaveAsPng(png, requestedWidth, requestedHeight);
        }
        finally
        {
            Main.screenWidth = oldWidth;
            Main.screenHeight = oldHeight;
            Main.mouseLeft = left;
            Main.mouseLeftRelease = edge;
            Main.mouseX = mouse.X;
            Main.mouseY = mouse.Y;
            device.SetRenderTargets(saved);
            device.Viewport = viewport;
        }
    }

    private byte[] Snapshot()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        soul.NetSend(writer);
        foreach (Item item in Main.LocalPlayer.inventory)
        {
            writer.Write(item.type);
            writer.Write(item.stack);
            writer.Write(item.prefix);
        }
        return stream.ToArray();
    }

    private void Report()
    {
        bool readOnly = original.SequenceEqual(Snapshot());
        bool switched = legacyBefore != preview && legacyAfter != preview &&
            HasCinnabarSeal(image) &&
            !HasCinnabarSeal($"B-旧界面-切换前-{requestedWidth}x{requestedHeight}.png") &&
            !HasCinnabarSeal($"B-旧界面-切换回-{requestedWidth}x{requestedHeight}.png") &&
            !(bool)typeof(SoulUI).GetField("jiansuPreview", Hidden).GetValue(null);
        bool passed = readOnly && switched && defaultJiansu && rememberedLegacy && rememberedJiansu &&
            HasCinnabarSeal($"B-首次进入剑宿-{requestedWidth}x{requestedHeight}.png");
        File.WriteAllText(Path.Combine(output, $"B1-{requestedWidth}x{requestedHeight}.json"), JsonSerializer.Serialize(new
        {
            passed, firstVisit, defaultJiansu, rememberedLegacy, rememberedJiansu, actualGpu = true, actualWorld = true, actualProductionUi = true, switched, readOnly,
            image, requestedWidth, requestedHeight, actualWidth, actualHeight, uiScale = Main.UIScale, offscreen, arrangement, hosting, tracks, trackScreenshots,
            swordSlots = soul.Active.Count(), supportSlots = soul.Supports.Count(), displayedDamage = soul.BladeDamage(Main.LocalPlayer, soul.Hosts[0]),
            simulatedKeyTested = true, physicalKeyTested = false, multiplayerTested = false, screenshotSha256 = preview,
            testedPackageSha256 = Hash(Path.Combine(saveRoot, "Mods", "ZenithReborn.tmod"))
        }, new JsonSerializerOptions { WriteIndented = true }));
        finished = true;
        Environment.ExitCode = passed ? 0 : 1;
        Main.instance.Exit();
    }

    private void CaptureSkyV3()
    {
        double start = MotionClock;
        void At(double t, Vector2 point, string name, bool settle = false)
        {
            int steps = settle ? 12 : 1;
            for (int i = 0; i < steps; i++)
            {
                MotionClock = start + t + (settle ? (i + 1) * .05 : 0);
                JiansuArrangementProbe.Input(point, requestedWidth, requestedHeight, false, false, sky: false);
                bool last = i == steps - 1;
                CaptureAtRequestedSize(Main.graphics.GraphicsDevice, last && name != null ? Path.Combine(output, name) : null);
            }
        }
        double[] MeteorSample() =>
            (double[])typeof(SoulUI).GetMethod("JSkyMeteorSample", Hidden).Invoke(null, null);
        var center = new Vector2(900, 500);
        At(0, center, "01-静置-0.png");
        At(2, center, "01-静置-2.png");
        At(6, center, "01-静置-6.png");
        At(6, new Vector2(180, 500), "01-视差-左.png", settle: true);
        Vector2 parallaxLeft = (Vector2)typeof(SoulUI).GetMethod("JSkyParallax", Hidden).Invoke(null, null);
        At(6.6, new Vector2(1400, 500), "01-视差-右.png", settle: true);
        Vector2 parallaxRight = (Vector2)typeof(SoulUI).GetMethod("JSkyParallax", Hidden).Invoke(null, null);
        var player = Main.LocalPlayer;
        int frostBag = -1;
        for (int i = 0; i < 50; i++)
            if (player.inventory[i]?.Name?.Contains("霜印") == true) { frostBag = i; break; }
        if (frostBag >= 0)
        {
            JiansuArrangementProbe.Input(new Vector2(670, 2), requestedWidth, requestedHeight, false, false, sky: false);
            Vector2 frost = RevealBead(player, bead => bead.Bag == frostBag);
            MotionClock = start + 6;
            JiansuArrangementProbe.Input(frost, requestedWidth, requestedHeight, false, false, sky: false);
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, "02-悬停剑珠.png"));
            JiansuArrangementProbe.Input(frost, requestedWidth, requestedHeight, true, true, sky: false);
            JiansuArrangementProbe.Input(frost, requestedWidth, requestedHeight, false, false, sky: false);
            MotionClock = start + 7;
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, "02-打开剑籍.png"));
            JiansuArrangementProbe.Input(frost, requestedWidth, requestedHeight, true, true, sky: false);
            JiansuArrangementProbe.Input(new Vector2(1150, 780), requestedWidth, requestedHeight, true, false);
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, "02-拖动退让.png"));
            bool right = Main.mouseRight, edge = Main.mouseRightRelease;
            Main.mouseRight = Main.mouseRightRelease = true;
            try { JiansuArrangementProbe.Input(new Vector2(1150, 780), requestedWidth, requestedHeight, true, false); }
            finally { Main.mouseRight = right; Main.mouseRightRelease = edge; }
            MotionClock = start + 7.4;
            JiansuArrangementProbe.Input(center, requestedWidth, requestedHeight, false, false, sky: false);
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, "02-取消恢复.png"));
            var close = (Rectangle)typeof(SoulUI).GetProperty("JCodexClose", Hidden).GetValue(null);
            var at = close.Center.ToVector2();
            JiansuArrangementProbe.Input(at, requestedWidth, requestedHeight, true, true, sky: false);
            JiansuArrangementProbe.Input(at, requestedWidth, requestedHeight, false, false, sky: false);
        }
        var keys = Main.keyState;
        Main.keyState = new KeyboardState(Keys.O);
        At(8, center, "03-观星.png");
        Main.keyState = keys;
        double[] sample = { 0, -1, 0, 0 };
        foreach (string stale in new[] { "03-流星-头.png", "03-流星-中.png", "03-流星-尾.png" })
        {
            string stalePath = Path.Combine(output, stale);
            if (File.Exists(stalePath)) File.Delete(stalePath);
        }
        for (int n = 0; n < 4 && sample[0] < 1; n++)
        {
            typeof(SoulUI).GetMethod("JSkyCueMeteor", Hidden)?.Invoke(null, [0]);
            At(9 + n * .05, center, null);
            sample = MeteorSample();
        }
        if (sample[0] >= 1)
        {
            double born = sample[1] - start;
            At(born + .08, center, "03-流星-头.png");
            At(born + sample[2] * .5, center, "03-流星-中.png");
            At(born + sample[2] + sample[3] * .4, center, "03-流星-尾.png");
        }
        var animate = typeof(SoulUI).GetField("jAnimate", Hidden);
        bool was = (bool)animate.GetValue(null);
        typeof(SoulUI).GetField("jFrozenRing", Hidden).SetValue(null, (float)MotionClock);
        animate.SetValue(null, false);
        At(sample[0] >= 1 ? sample[1] - start + sample[2] + sample[3] * .4 : 10.1, center, "05-动效关闭.png");
        At(16, center, "05-时间停住.png");
        animate.SetValue(null, was);
        double[] frozen = MeteorSample();
        float awakeProgress = 0;
        using (var memory = new MemoryStream())
        {
            using (var writer = new BinaryWriter(memory, new System.Text.UTF8Encoding(false), leaveOpen: true))
                soul.NetSend(writer);
            memory.Position = 0;
            JiansuArrangementProbe.FillSlots(soul);
            double cursor = MotionClock - start;
            for (int i = 0; i < 24; i++)
            {
                cursor += .05;
                At(cursor, center, null);
            }
            At(cursor, center, "04-满编.png");
            bool memoryBit = soul.AwakeningMemory;
            soul.AwakeningMemory = true;
            for (int i = 0; i < 48 && awakeProgress < .97f; i++)
            {
                cursor += .05;
                At(cursor, center, null);
                awakeProgress = (float)typeof(SoulUI).GetMethod("JSkyAwakeProgress", Hidden).Invoke(null, null);
            }
            At(cursor, center, "04-觉醒分支.png");
            awakeProgress = (float)typeof(SoulUI).GetMethod("JSkyAwakeProgress", Hidden).Invoke(null, null);
            soul.AwakeningMemory = memoryBit;
            memory.Position = 0;
            using var reader = new BinaryReader(memory);
            soul.NetReceive(reader);
            soul.RefreshStats();
        }
        double seconds = Math.Max(.001, skySeconds);
        File.WriteAllText(Path.Combine(output, "sky.json"), JsonSerializer.Serialize(new
        {
            branch = "ui-rework-20261210",
            route = (string)typeof(SoulUI).GetMethod("JSkyRoute", Hidden).Invoke(null, null),
            width = requestedWidth,
            height = requestedHeight,
            uiScale = Main.UIScale,
            idleSeconds = seconds,
            idleFrames = skyFrames,
            idleFps = Math.Round(skyFrames / seconds, 1),
            meteor = sample[0] >= 1 ? "示例，检查工具注入，不代表自然频率" : "示例注入后没有生成，画面里没有流星",
            parallaxLeft = new { parallaxLeft.X, parallaxLeft.Y },
            parallaxRight = new { parallaxRight.X, parallaxRight.Y },
            parallax = "左右两帧各用 0.6 秒时钟跟上指针，右帧比左帧晚 0.6 秒",
            motionOff = frozen[0] < 1 ? "关闭动效后流星和尾迹已清掉，时钟拨到 16 秒星云仍停住" : "关闭动效后仍有流星",
            lineup = "04-满编与觉醒分支是检查工具临时换上的阵容，截完已按网络包还原",
            awake = Math.Round(awakeProgress, 3),
            unverified = "拖动帧率、P95、设备丢失后的重建、窄屏静态路径"
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    // 只走剑珠、剑籍和一次取消拖动，不改坐标、不寄宿。
    private void CaptureV21()
    {
        var player = Main.LocalPlayer;
        int frostBag = -1;
        for (int i = 0; i < 50; i++)
            if (player.inventory[i]?.Name?.Contains("霜印") == true) { frostBag = i; break; }
        if (frostBag < 0) throw new InvalidOperationException("背包里没有霜印剑。");
        JiansuArrangementProbe.Input(new Vector2(670, 2), requestedWidth, requestedHeight, false, false, sky: false);
        Vector2 frost = RevealBead(player, bead => bead.Bag == frostBag);
        string hostedName = null;
        Vector2 hosted = RevealBead(player, bead =>
        {
            if (bead.Slot < 0 || bead.Item?.Name?.Contains("霜印") == true) return false;
            hostedName = bead.Item.Name;
            return true;
        });
        frost = RevealBead(player, bead => bead.Bag == frostBag);
        foreach (string field in new[] { "jMarkPhase", "jCodexGlow" })
            typeof(SoulUI).GetField(field, Hidden).SetValue(null, 0);
        typeof(SoulUI).GetField("jBookmarkT", Hidden).SetValue(null, 0f);
        typeof(SoulUI).GetField("jMarkFrom", Hidden).SetValue(null, 0f);
        typeof(SoulUI).GetField("jBookmarkItem", Hidden).SetValue(null, null);
        typeof(SoulUI).GetField("jBookmarkBlock", Hidden).SetValue(null, null);
        typeof(SoulUI).GetField("jCodex", Hidden).SetValue(null, null);
        var away = new Vector2(420, 24);
        double start = MotionClock;
        void Frame(double t, Vector2 point, string name)
        {
            MotionClock = start + t;
            JiansuArrangementProbe.Input(point, requestedWidth, requestedHeight, false, false, sky: false);
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, name == null ? null : Path.Combine(output, name));
        }
        Frame(0, frost, "01-书签到达.png");
        Frame(.08, frost, null);
        Frame(.16, frost, "02-书签展开中.png");
        Frame(.32, frost, "03-书签名称与身份.png");
        Frame(.48, frost, "04-书签展开.png");
        Frame(.48, away, null);
        Frame(.54, away, "05-书签离开.png");
        Frame(.58, away, null);
        Frame(.66, away, "06-书签收起中.png");
        Frame(.76, away, "07-书签收起.png");
        void Click(Vector2 point)
        {
            JiansuArrangementProbe.Input(point, requestedWidth, requestedHeight, true, true, sky: false);
            JiansuArrangementProbe.Input(point, requestedWidth, requestedHeight, false, false, sky: false);
        }
        void Settle(string name)
        {
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, null);
            MotionClock += .8;
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, name));
        }
        void Shot(string name, double advance = 0)
        {
            if (advance > 0) MotionClock += advance;
            CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, name));
        }
        Click(frost);
        Shot("12-打开-0.png");
        Shot("13-打开-100.png", .10);
        Shot("13b-打开-180.png", .08);
        Shot("14-打开-280.png", .10);
        Settle("08-霜印剑详情.png");
        string opened = CodexName();
        if (opened == null || !opened.Contains("霜印"))
            throw new InvalidOperationException("剑籍没有打开霜印剑，实际是：" + opened);
        hosted = RevealBead(player, bead => bead.Slot >= 0 && bead.Item?.Name == hostedName);
        Click(hosted);
        Shot("15-切换-0.png");
        Shot("15b-切换-65.png", .065);
        Shot("16-切换-130.png", .065);
        Settle("09-已寄宿详情.png");
        string second = CodexName();
        if (second != hostedName)
            throw new InvalidOperationException($"剑籍显示 {second}，左侧选的是 {hostedName}。");
        frost = RevealBead(player, bead => bead.Bag == frostBag);
        JiansuArrangementProbe.Input(frost, requestedWidth, requestedHeight, true, true, sky: false);
        JiansuArrangementProbe.Input(new Vector2(1150, 780), requestedWidth, requestedHeight, true, false);
        if (typeof(SoulUI).GetField("jiansuHostDrag", Hidden).GetValue(null) == null)
            throw new InvalidOperationException("拖出剑珠后没有进入拖动。");
        CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, "10-拖动中.png"));
        bool right = Main.mouseRight, rightEdge = Main.mouseRightRelease;
        Main.mouseRight = Main.mouseRightRelease = true;
        try { JiansuArrangementProbe.Input(new Vector2(1150, 780), requestedWidth, requestedHeight, true, false); }
        finally { Main.mouseRight = right; Main.mouseRightRelease = rightEdge; }
        JiansuArrangementProbe.Input(away, requestedWidth, requestedHeight, false, false, sky: false);
        if (typeof(SoulUI).GetField("jiansuHostDrag", Hidden).GetValue(null) != null)
            throw new InvalidOperationException("右键没有取消拖动。");
        CaptureAtRequestedSize(Main.graphics.GraphicsDevice, null);
        MotionClock += .3;
        CaptureAtRequestedSize(Main.graphics.GraphicsDevice, Path.Combine(output, "11-取消恢复.png"));
        string restored = CodexName();
        if (restored != hostedName)
            throw new InvalidOperationException("取消拖动后剑籍变成了 " + restored + "，应仍是 " + hostedName);
        hosted = RevealBead(player, bead => bead.Slot >= 0 && bead.Item?.Name == hostedName);
        Click(hosted);
        Shot("17-关闭-0.png");
        Shot("18-关闭-160.png", .16);
        if (CodexName() != null)
            throw new InvalidOperationException("再次单击后剑籍没有收起，仍是 " + CodexName());
        File.WriteAllText(Path.Combine(output, "v21.json"), JsonSerializer.Serialize(new
        {
            frost = opened, hosted = hostedName, restored, closed = CodexName() == null, dragCancelled = true
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private Vector2 RevealBead(Player player, Func<(Item Item, int Bag, int Slot, Rectangle Bounds), bool> match)
    {
        var visible = typeof(SoulUI).GetMethod("VisibleJiansuRow", Hidden);
        var list = (Rectangle)typeof(SoulUI).GetProperty("JiansuLibraryList", Hidden).GetValue(null);
        for (int i = 0; i < 58; i++)
        {
            foreach (var bead in Beads(player))
            {
                if (!match(bead)) continue;
                if (visible.Invoke(null, [bead.Bounds]) is true) return bead.Bounds.Center.ToVector2();
                int wheel = PlayerInput.ScrollWheelDelta;
                try
                {
                    PlayerInput.ScrollWheelDelta = bead.Bounds.Center.Y < list.Center.Y ? 120 : -120;
                    JiansuArrangementProbe.Input(new Vector2(40, 550), requestedWidth, requestedHeight, false, false, sky: false);
                }
                finally { PlayerInput.ScrollWheelDelta = wheel; }
                break;
            }
        }
        throw new InvalidOperationException("剑珠没有滚进可视范围。");
    }

    private IEnumerable<(Item Item, int Bag, int Slot, Rectangle Bounds)> Beads(Player player)
    {
        object stars = typeof(SoulUI).GetMethod("JiansuSlots", Hidden).Invoke(null, [soul, false]);
        object library = typeof(SoulUI).GetMethod("ReadJiansuLibrary", Hidden).Invoke(null, [stars, player]);
        foreach (object row in (System.Collections.IEnumerable)library.GetType().GetProperty("Rows").GetValue(library))
        {
            object entry = row.GetType().GetProperty("Entry").GetValue(row);
            var item = (Item)entry.GetType().GetProperty("Item").GetValue(entry);
            int bag = (int)entry.GetType().GetProperty("BackpackSlot").GetValue(entry);
            object slot = entry.GetType().GetProperty("Slot").GetValue(entry);
            int id = slot == null ? -1 : (int)slot.GetType().GetProperty("Id").GetValue(slot);
            var bounds = (Rectangle)row.GetType().GetProperty("Bounds").GetValue(row);
            yield return (item, bag, id, bounds);
        }
    }

    private static string CodexName()
    {
        object pick = typeof(SoulUI).GetField("jCodex", Hidden).GetValue(null);
        if (pick == null) return null;
        var item = (Item)pick.GetType().GetProperty("Item").GetValue(pick);
        return item?.Name;
    }

    private void Fail(Exception error)
    {
        finished = true;
        File.WriteAllText(Path.Combine(output, $"B1-{requestedWidth}x{requestedHeight}-failure.txt"), error.ToString());
        Environment.ExitCode = 1;
        Main.instance.Exit();
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private bool HasCinnabarSeal(string name)
    {
        using var file = File.OpenRead(Path.Combine(output, name));
        using var texture = Texture2D.FromStream(Main.graphics.GraphicsDevice, file);
        float scale = Math.Clamp(Main.UIScale, Math.Min(texture.Width / 1920f, texture.Height / 1080f),
            Math.Min(texture.Width / 1640f, texture.Height / 960f));
        int x = (int)(29 * scale), y = (int)(21 * scale);
        var pixels = new Color[1];
        texture.GetData(0, new Rectangle(x, y, 1, 1), pixels, 0, 1);
        return pixels[0] == new Color(193, 67, 44);
    }
}
