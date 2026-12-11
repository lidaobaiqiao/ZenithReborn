using System.Collections;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 在已加载世界用真实输入钩子投递点击，使用正式绘制的节点和命中框核对结果。
internal static class JiansuArrangementProbe
{
    private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly MethodInfo ReadNodes = typeof(SoulUI).GetMethod("JiansuSlots", Hidden);
    private static readonly PropertyInfo Buttons = typeof(SoulUI).GetProperty("JiansuPresetButtons", Hidden);
    private static readonly Type Placement = typeof(SoulUI).Assembly.GetType("ZenithReborn.SoulJiansuPlacement");
    private static readonly MethodInfo HitBox = Placement.GetMethod("HitBox", Hidden);
    private static readonly MethodInfo Fit = Placement.GetMethod("Fit", Hidden);

    internal sealed record PointState(int Slot, float X, float Y);
    internal static PointState[] ReadPositions(SoulItem soul)
    {
        var tag = new TagCompound();
        soul.SaveData(tag);
        return tag.GetList<TagCompound>("jiansuPositions")
            .Select(point => new PointState(point.GetInt("slot"), point.GetFloat("x"), point.GetFloat("y"))).ToArray();
    }

    internal static int Preset(SoulItem soul)
    {
        var tag = new TagCompound();
        soul.SaveData(tag);
        return tag.GetByte("jiansuPreset");
    }

    internal static Dictionary<int, Vector2> Nodes(SoulItem soul, bool dragging = false)
    {
        return ((IEnumerable)ReadNodes.Invoke(null, [soul, dragging])).Cast<object>()
            .ToDictionary(node => (int)node.GetType().GetProperty("Id").GetValue(node),
                node => (Vector2)node.GetType().GetProperty("Position").GetValue(node));
    }

    internal static void FillSlots(SoulItem soul)
    {
        soul.Attached = true;
        soul.Kills = SoulProgress.All;
        soul.Cores = 63;
        soul.Seals = SoulCurses.All;
        soul.OreCollectionMask = OreFamily.AllMaterials;
        for (int i = 0; i < 5; i++)
        {
            soul.Hosts[i] = new Item(WoodTypes.Types[i]);
            soul.Hosts[i + 5] = new Item(OreFamily.DefaultType[i]);
        }
        int[] supports = [.. WoodTypes.Types.Skip(5), .. OreFamily.DefaultType.Skip(5).Take(5),
            ItemID.EnchantedSword, ItemID.Starfury, ItemID.BeamSword];
        for (int i = 0; i < supports.Length; i++)
        {
            if (i < 5) soul.SupportHosts[i] = new Item(supports[i]);
            else soul.AdditionalSupports.Add(new Item(supports[i]));
        }
        soul.ForestHosts[0] = new Item(ItemID.TerraBlade);
        soul.ForestHosts[1] = new Item(ItemID.Meowmere);
        soul.CrownHosts[0] = new Item(ItemID.Muramasa);
        soul.CrownHosts[1] = new Item(ItemID.Seedler);
        soul.LegendaryHost = new Item(ItemID.StarWrath);
        soul.RefreshStats();
    }

    internal static void ClickPreset(int index, int width, int height)
    {
        Vector2 position = ((Rectangle[])Buttons.GetValue(null))[index].Center.ToVector2();
        Input(position, width, height, true, true, sky: false);
        Input(position, width, height, false, false, sky: false);
    }

    internal static void Input(Vector2 canvas, int width, int height, bool down, bool press, bool sky = true)
    {
        int oldWidth = Main.screenWidth, oldHeight = Main.screenHeight, oldX = Main.mouseX, oldY = Main.mouseY;
        try
        {
            Main.screenWidth = width;
            Main.screenHeight = height;
            Vector2 screen = ToScreen(canvas, width, height, sky);
            Main.mouseX = (int)MathF.Round(screen.X);
            Main.mouseY = (int)MathF.Round(screen.Y);
            Main.mouseLeft = down;
            Main.mouseLeftRelease = press;
            if (Main.dedServ)
                typeof(SoulUI).GetMethod("UpdateJiansuInput", Hidden).Invoke(null, [true]);
            else
                ModContent.GetInstance<SoulUI>().PostUpdateInput();
        }
        finally
        {
            Main.screenWidth = oldWidth;
            Main.screenHeight = oldHeight;
            Main.mouseX = oldX;
            Main.mouseY = oldY;
            Main.mouseLeft = Main.mouseLeftRelease = false;
        }
    }

    internal static object Run(SoulItem soul, int width, int height, Action<string> capture)
    {
        var ring = Nodes(soul);
        int clickable = 0;
        Input(ring[0], width, height, true, true);
        Input(ring[0], width, height, false, false);
        Input(new Vector2(800, 68), width, height, false, false, sky: false);
        capture("满编选中命星");
        Input(ring[2], width, height, false, false);
        capture("满编悬停杀星");
        Input(new Vector2(800, 68), width, height, false, false, sky: false);
        capture("移开恢复选中");
        foreach (var node in ring)
        {
            Input(node.Value, width, height, true, true);
            if (SoulUI.SelectedSlot == node.Key) clickable++;
            Input(node.Value, width, height, false, false);
        }
        bool distinct = ring.Count == 26 && clickable == 26 && ValidHits(ring, width, height);
        capture("同心环");
        ClickPreset(1, width, height);
        var dipper = Nodes(soul);
        bool presets = Preset(soul) == 1 && !SameNodes(ring, dipper) && ValidHits(dipper, width, height);
        capture("北斗");
        ClickPreset(2, width, height);
        var edge = Nodes(soul);
        presets &= Preset(soul) == 2 && !SameNodes(edge, dipper) && !SameNodes(edge, ring) && ValidHits(edge, width, height);
        capture("剑锋");
        ClickPreset(1, width, height);
        Input(dipper[0], width, height, true, true);
        Input(new Vector2(145, 450), width, height, true, false, sky:false);
        Input(new Vector2(145, 450), width, height, false, false, sky:false);
        bool outsideCancelled = SameNodes(dipper, Nodes(soul)) && ReadPositions(soul).Length == 0;
        Vector2 destination = dipper[1] + new Vector2(9, 0);
        Input(dipper[0], width, height, true, true);
        Input(destination, width, height, true, false);
        var temporary = Nodes(soul, dragging: true);
        bool yielded = ReadPositions(soul).Length == 0 && Vector2.Distance(temporary[1], dipper[1]) > 5 &&
            ValidHits(temporary, width, height);
        capture("拖动让位");
        Input(destination, width, height, false, false);
        var released = Nodes(soul);
        bool accuratePreview = Near(temporary[0], released[0]);
        PointState[] placed = ReadPositions(soul);
        bool returned = released.Where(node => node.Key != 0).All(node => Near(node.Value, dipper[node.Key])) &&
            !Near(released[0], dipper[0]) && placed.Length == 1 && placed[0].Slot == 0 && ValidHits(released, width, height);
        capture("松手");

        // 在这份隔离人物上执行实际角色文件写入，并从磁盘重新加载。
        var file = Main.ActivePlayerFileData;
        typeof(Player).GetMethod("InternalSavePlayerFile", Hidden).Invoke(null, [file]);
        Main.LoadPlayers();
        var reopened = (SoulItem)Main.PlayerList.Single(candidate => candidate.Path == file.Path).Player.inventory[0].ModItem;
        bool saveReloaded = Preset(reopened) == 1 && ReadPositions(reopened).SequenceEqual(placed) &&
            SameNodes(released, Nodes(reopened));
        ClickPreset(3, width, height);
        bool restoredPreset = Preset(soul) == 1 && ReadPositions(soul).Length == 0 && SameNodes(dipper, Nodes(soul));
        capture("归位");
        var oldKeys = Main.oldKeyState;
        var keys = Main.keyState;
        try
        {
            Main.oldKeyState = default;
            Main.keyState = new KeyboardState(Keys.LeftControl, Keys.Z);
            Input(Vector2.Zero, width, height, false, false, sky:false);
        }
        finally { Main.oldKeyState = oldKeys; Main.keyState = keys; }
        bool undo = SameNodes(released, Nodes(soul)) && ReadPositions(soul).SequenceEqual(placed);
        ClickPreset(0, width, height);
        presets &= Preset(soul) == 0 && SameNodes(ring, Nodes(soul));

        bool passed = outsideCancelled && accuratePreview && undo && distinct && presets && yielded && returned && saveReloaded && restoredPreset;
        if (!passed)
            throw new InvalidOperationException($"排布检查未通过：越界取消 {outsideCancelled}，预览 {accuratePreview}，撤销 {undo}，可点 {clickable}，命中框 {distinct}，预设 {presets}，让位 {yielded}，返回 {returned}，读回 {saveReloaded}，归位 {restoredPreset}");
        return new { passed, outsideCancelled, accuratePreview, undo, starCount = ring.Count, clickable, distinct, presets, yielded, returned, saveReloaded, restoredPreset, placed };
    }

    internal static bool SameNodes(Dictionary<int, Vector2> left, Dictionary<int, Vector2> right) =>
        left.Count == right.Count && left.All(node => right.TryGetValue(node.Key, out Vector2 point) && Near(node.Value, point));

    private static bool Near(Vector2 a, Vector2 b) => Vector2.DistanceSquared(a, b) < .02f;

    private static Vector2 ToScreen(Vector2 canvas, int width, int height, bool sky = true)
    {
        float ui = Main.UIScale;
        object view = Fit.Invoke(null, [(int)(width / ui), (int)(height / ui)]);
        if (sky) canvas = (Vector2)view.GetType().GetMethod("Project", Instance).Invoke(view, [canvas]);
        return canvas * (float)view.GetType().GetProperty("Scale").GetValue(view) * ui;
    }

    private static bool ValidHits(Dictionary<int, Vector2> nodes, int width, int height)
    {
        Vector2 skyA = ToScreen(new(300, 64), width, height), skyB = ToScreen(new(1540, 1040), width, height);
        var boxes = new List<Rectangle>();
        foreach (var node in nodes)
        {
            Rectangle area = (Rectangle)HitBox.Invoke(null, [node.Value]);
            Vector2 a = ToScreen(area.Location.ToVector2(), width, height), b = ToScreen(new(area.Right, area.Bottom), width, height);
            if (a.X < skyA.X || a.Y < skyA.Y || b.X > skyB.X || b.Y > skyB.Y) return false;
            var box = new Rectangle((int)MathF.Floor(a.X), (int)MathF.Floor(a.Y),
                (int)MathF.Ceiling(b.X) - (int)MathF.Floor(a.X), (int)MathF.Ceiling(b.Y) - (int)MathF.Floor(a.Y));
            if (boxes.Any(other => other.Intersects(box))) return false;
            boxes.Add(box);
        }
        return true;
    }
}
