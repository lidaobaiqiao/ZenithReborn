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
        try
        {
            if (!SoulUI.IsEditing(soul)) throw new InvalidOperationException("魂域在截图前已关闭。");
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
