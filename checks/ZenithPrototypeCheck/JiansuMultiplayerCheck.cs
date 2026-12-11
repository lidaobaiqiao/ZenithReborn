using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 拥有端正常操作后，专服和旁观端必须从真正装备同步读到同一枚剑魂及坐标。
public sealed class JiansuMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session = new();
    private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    private bool ready, entering, done, sent, baseline, captured, fired;
    private int ticks;
    private SoulItem ownSoul, observed;
    private Player observedOwner;
    private Layout expected, ring;
    private Attack attack;
    private int ownerAnimation;
    private sealed record Attack(int Owner, int Identity, int Type, int Weapon, int HostSlot, string SoulId);
    private bool Enabled => Environment.GetEnvironmentVariable("ZENITH_JIANSU_MP") == "1" && session.Enabled;
    private string OwnerId => session.SoulId("owner");
    private string PathOf(string filename) => Path.Combine(session.Output, filename);
    private sealed record Layout(string Identity, int Preset, JiansuArrangementProbe.PointState[] Positions,
        JiansuArrangementProbe.PointState[] Rendered, JiansuTrackCheck.State Tracks);

    public override void Load()
    {
        if (!Enabled || Main.dedServ) return;
        Main.OnPreDraw += Connect;
        Main.OnPostDraw += Capture;
    }

    public override void Unload()
    {
        Main.OnPreDraw -= Connect;
        Main.OnPostDraw -= Capture;
    }

    public override void OnWorldLoad()
    {
        if (!Enabled) return;
        ready = true;
        if (Main.dedServ) Netplay.SaveOnServerExit = false;
    }

    private void Connect(GameTime time)
    {
        if (entering || !Main.gameMenu || Main.menuMode != 0) return;
        try
        {
            entering = true;
            session.Connect("JD_");
        }
        catch (Exception error) { Fail(error); }
    }

    public override void PostUpdateEverything()
    {
        if (!Enabled || (Main.dedServ ? !ready : Main.gameMenu || Main.netMode != NetmodeID.MultiplayerClient)) return;
        try
        {
            if (done)
            {
                if (!Main.dedServ && new[] {"owner", "observer", "server"}.All(role => File.Exists(PathOf(role + ".json"))))
                    Main.instance.Exit();
                return;
            }
            if (++ticks < 45) return;
            if (session.Role == "owner") UpdateOwner();
            else Observe();
        }
        catch (Exception error) { Fail(error); }
    }

    private void UpdateOwner()
    {
        if (ownSoul == null)
        {
            Player player = Main.LocalPlayer;
            ownSoul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
            ownSoul.SoulId = OwnerId;
            JiansuArrangementProbe.FillSlots(ownSoul);
            player.inventory[0] = ownSoul.Item;
            player.selectedItem = 0;
            Main.mouseItem = new Item();
            Main.UIScale = 1;
            Main.mapFullscreen = Main.hideUI = false;
            SoulUI.Open(ownSoul);
            if (!(bool)typeof(SoulUI).GetField("jiansuPreview", Hidden).GetValue(null))
                typeof(SoulUI).GetMethod("ToggleJiansuPreview", Hidden).Invoke(null, null);
            SoulUI.Sync(ownSoul);
        }
        if (sent)
        {
            if (!captured || !File.Exists(PathOf("observer-layout.ready")) || !File.Exists(PathOf("server-layout.ready")))
                return;
            if (!fired)
            {
                fired = true;
                Player player = Main.LocalPlayer;
                SoulUI.Toggle(ownSoul);
                Main.playerInventory = false;
                player.altFunctionUse = 0;
                player.controlUseItem = player.releaseUseItem = true;
                try { player.ItemCheck(); }
                finally { player.controlUseItem = false; }
                ownerAnimation = player.itemAnimationMax;
                attack = FindAttack(player);
                if (attack == null || ownerAnimation <= 0)
                    throw new InvalidOperationException("成轨后正式 ItemCheck 未发射主攻弹体。");
                File.WriteAllText(PathOf("attack.tmp"), JsonSerializer.Serialize(attack));
                File.Move(PathOf("attack.tmp"), PathOf("attack.json"));
                Report(State(ownSoul));
            }
            return;
        }
        if (!File.Exists(PathOf("server-ring.ready")) || !File.Exists(PathOf("observer-ring.ready")))
        {
            if (ticks % 60 == 0) SoulUI.Sync(ownSoul);
            return;
        }
        baseline = true;
        ring = State(ownSoul);
        int width = Main.screenWidth, height = Main.screenHeight;
        JiansuArrangementProbe.ClickPreset(1, width, height);
        Vector2 start = JiansuArrangementProbe.Nodes(ownSoul)[0];
        JiansuArrangementProbe.Input(start, width, height, true, true);
        var destination = new Vector2(655, 475);
        JiansuArrangementProbe.Input(destination, width, height, true, false);
        if (JiansuArrangementProbe.ReadPositions(ownSoul).Length != 0)
            throw new InvalidOperationException("拖动途中写入了永久坐标。");
        JiansuArrangementProbe.Input(destination, width, height, false, false);
        expected = State(ownSoul);
        if (expected.Preset != 1 || expected.Positions.Length != 1 || expected.Positions[0].Slot != 0 ||
            expected.Rendered.Length != 26 || expected.Tracks.SpeedPercent <= 0 || ring.Tracks.Same(expected.Tracks))
            throw new InvalidOperationException("拥有端没有经过正式排布输入写入位置。");
        string temp = PathOf("jiansu-layout.tmp");
        File.WriteAllText(temp, JsonSerializer.Serialize(expected));
        File.Move(temp, PathOf("jiansu-layout.json"));
        sent = true;
    }

    private void Observe()
    {
        foreach (Player player in Main.ActivePlayers)
        {
            if (player.inventory[0].ModItem is not SoulItem candidate || candidate.SoulId != OwnerId) continue;
            Layout actual = State(candidate);
            if (!baseline && actual.Preset == 0 && actual.Positions.Length == 0 && actual.Rendered.Length == 26)
            {
                baseline = true;
                ring = actual;
                File.WriteAllText(PathOf(session.Role + "-ring.ready"), OwnerId);
            }
            if (!baseline || !File.Exists(PathOf("jiansu-layout.json"))) return;
            expected ??= JsonSerializer.Deserialize<Layout>(File.ReadAllText(PathOf("jiansu-layout.json")));
            if (!Matches(actual, expected)) return;
            if (Main.dedServ && !captured)
            {
                captured = true;
                File.WriteAllText(PathOf("server-layout.ready"), OwnerId);
            }
            if (!Main.dedServ) { observed = candidate; observedOwner = player; }
            if (captured && File.Exists(PathOf("attack.json")))
            {
                Attack expectedAttack = JsonSerializer.Deserialize<Attack>(File.ReadAllText(PathOf("attack.json")));
                attack = FindAttack(player, expectedAttack);
                if (attack != null) Report(actual);
            }
            return;
        }
    }

    private void Capture(GameTime time)
    {
        if (done || captured || Main.gameMenu || (!sent && observed == null)) return;
        try
        {
            string file = PathOf("F-联机-" + session.Role + ".png");
            if (session.Role == "owner") MultiplayerFixtureSession.CaptureBackBuffer(file);
            else DrawObserved(file);
            captured = true;
            if (session.Role == "observer") File.WriteAllText(PathOf("observer-layout.ready"), OwnerId);
        }
        catch (Exception error) { Fail(error); }
    }

    private void DrawObserved(string path)
    {
        var device = Main.graphics.GraphicsDevice;
        var targets = device.GetRenderTargets();
        var viewport = device.Viewport;
        float uiScale = Main.UIScale;
        using var target = new RenderTarget2D(device, 960, 720);
        try
        {
            Main.UIScale = 1;
            device.SetRenderTarget(target);
            device.Clear(Color.Black);
            Main.spriteBatch.Begin();
            try
            {
                typeof(SoulUI).GetMethod("DrawJiansuPreview", Hidden)
                    .Invoke(null, [observed, observedOwner, new Rectangle(0, 0, 960, 720)]);
            }
            finally { Main.spriteBatch.End(); }
            using var file = File.Create(path);
            target.SaveAsPng(file, 960, 720);
        }
        finally
        {
            Main.UIScale = uiScale;
            device.SetRenderTargets(targets);
            device.Viewport = viewport;
        }
    }

    private static Layout State(SoulItem soul) => new(soul.SoulId, JiansuArrangementProbe.Preset(soul),
        JiansuArrangementProbe.ReadPositions(soul), JiansuArrangementProbe.Nodes(soul).OrderBy(node => node.Key)
            .Select(node => new JiansuArrangementProbe.PointState(node.Key, node.Value.X, node.Value.Y)).ToArray(),
        JiansuTrackCheck.Snapshot(soul));

    private static bool Matches(Layout actual, Layout wanted) => actual.Preset == wanted.Preset &&
        actual.Identity == wanted.Identity && actual.Positions.SequenceEqual(wanted.Positions) &&
        actual.Rendered.SequenceEqual(wanted.Rendered) && actual.Tracks.Same(wanted.Tracks);

    private Attack FindAttack(Player owner, Attack wanted = null)
    {
        foreach (Projectile projectile in Main.ActiveProjectiles)
        {
            if (projectile.owner != owner.whoAmI || projectile.ModProjectile is not (SoulBlade or FlyingBladeShot))
                continue;
            var source = projectile.GetGlobalProjectile<SoulSource>();
            if (source.SoulId != OwnerId || !source.TryResolve(projectile, out _, out _)) continue;
            var observedAttack = new Attack(projectile.owner, projectile.identity, projectile.type,
                source.SourceWeapon, source.HostSlot, source.SoulId);
            if (wanted == null || wanted == observedAttack) return observedAttack;
        }
        return null;
    }

    private void Report(Layout layout)
    {
        done = true;
        var report = new
        {
            state = "completed", passed = baseline && Matches(layout, expected) && attack != null &&
                !ring.Tracks.Same(layout.Tracks),
            role = session.Role, baseline, baselineTracks = ring.Tracks, packageSha256 = session.PackageHash,
            layout, attack, ownerAnimation,
        };
        string final = PathOf(session.Role + ".json"), temp = final + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, final);
    }

    private void Fail(Exception error)
    {
        done = true;
        session.Fail(error);
        if (!Main.dedServ) Main.instance.Exit();
    }
}
