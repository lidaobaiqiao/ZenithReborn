using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 三个真实进程，按固定时机移动准星并发射生产弹体，服务器仍要验证实际命中。
public sealed class PrecisionTrialMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session = new();
    private static readonly PropertyInfo TrialId = typeof(SoulPrecisionTrial).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly PropertyInfo TargetId = typeof(SoulPrecisionTarget).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    private static PrecisionTrialMultiplayerCheck live;
    private MonoMod.RuntimeDetour.Hook packetHook;
    private delegate void PacketOriginal(global::ZenithReborn.ZenithReborn mod, BinaryReader reader, int who);
    private bool Enabled => Environment.GetEnvironmentVariable("ZENITH_PRECISION_TRIAL_MP") == "1" && session.Enabled;
    private Vector2 Anchor => new(Main.spawnTileX * 16, Main.spawnTileY * 16 - 315);
    private string Role => session.Reconnect ? "owner-reconnect" : session.Role;
    private string ObserverReady => Path.Combine(session.Output, "observer-menu-ready.txt");
    private string Screenshot => Path.Combine(session.Output, "owner-reconnect-precision-hud.png");
    private bool ready, entering, prepared, requested, ended, capture, crossContactBlocked, sawForeignTargets, emptyOnArrival;
    private bool independent, disconnectClean, serverClear;
    private int tick, foreignAt, wrongShotAt, shots, stepMax, firstOwner = -1, nativeSteps, flyingSteps;
    private long firstId, nextId;
    private SoulItem soul;
    private SoulPrecisionTrial departed;
    private string phase = "starting";

    public override void Load()
    {
        if (!Main.dedServ) { Main.OnPreDraw += Connect; Main.OnPostDraw += Capture; }
        else if (Enabled)
        {
            live = this;
            packetHook = new(typeof(global::ZenithReborn.ZenithReborn).GetMethod("HandlePacket"),
                typeof(PrecisionTrialMultiplayerCheck).GetMethod(nameof(ObservePacket), BindingFlags.Static | BindingFlags.NonPublic));
        }
    }

    public override void Unload()
    {
        Main.OnPreDraw -= Connect; Main.OnPostDraw -= Capture;
        packetHook?.Dispose();
        if (live == this) live = null;
    }

    public override void OnWorldLoad()
    {
        if (!Enabled) return;
        ready = true;
        if (Main.dedServ) { Netplay.UseUPNP = false; Netplay.SaveOnServerExit = false; }
    }
    public override void OnWorldUnload() => ready = false;

    private static void ObservePacket(PacketOriginal original, global::ZenithReborn.ZenithReborn mod, BinaryReader reader, int who)
    {
        long position = reader.BaseStream.Position;
        bool precision = reader.ReadByte() == 17 && reader.ReadByte() == 9;
        var fixture = live;
        if (!precision || fixture == null || fixture.nextId == 0 || who < 0 || who >= Main.maxPlayers)
        {
            reader.BaseStream.Position = position;
            original(mod, reader, who);
            return;
        }
        long id = reader.ReadInt64();
        reader.ReadByte();
        int identity = reader.ReadInt32();
        reader.BaseStream.Position = position;
        var trial = Main.player[who].GetModPlayer<SoulPrecisionTrial>();
        int before = trial.Step;
        bool wasActive = trial.Active;
        var projectile = Main.projectile.FirstOrDefault(p => p.active && p.owner == who && p.identity == identity)?.ModProjectile;
        original(mod, reader, who);
        if (!wasActive || id != fixture.nextId || trial.Step == before && (trial.Active || !trial.LastOutcome.Contains("通过"))) return;
        if (projectile is SoulBlade) fixture.nativeSteps++;
        else if (projectile is FlyingBladeShot) fixture.flyingSteps++;
    }

    private void Connect(GameTime time)
    {
        if (!Enabled || ended || !Main.gameMenu) return;
        try
        {
            if (prepared) throw new Exception("精确御剑进行中返回菜单：" + Main.statusText);
            if (entering || Main.menuMode != 0) return;
            if (session.Role == "observer")
            {
                if (!File.Exists(ObserverReady)) File.WriteAllText(ObserverReady, "旁观客户端已载入菜单");
                if (ServerPhase() != "awaiting-observer") return;
            }
            entering = true;
            session.Connect("PR_");
        }
        catch (Exception e) { Abort(e); }
    }

    private void Capture(GameTime time)
    {
        if (!capture || ended || Main.gameMenu) return;
        capture = false;
        try { session.Capture(Path.GetFileName(Screenshot)); }
        catch (Exception e) { Abort(e); }
    }

    public override void PostUpdateEverything()
    {
        if (!Enabled || ended || (Main.dedServ ? !ready : Main.gameMenu)) return;
        try
        {
            if (++tick > 7800) throw new Exception("精确御剑联机超时：" + phase);
            if (Main.dedServ) UpdateServer();
            else UpdateClient();
        }
        catch (Exception e) { Abort(e); }
    }

    private static Player Find(string role) => Main.player.FirstOrDefault(p => p.active && p.name == "PR_" + role);
    private static NPC[] Targets(int owner) => Main.npc.Where(n => n.active && n.ModNPC is SoulPrecisionTarget && n.ai[0] == owner).ToArray();
    private static long Id(SoulPrecisionTrial t) => (long)TrialId.GetValue(t);
    private static long Id(NPC target) => (long)TargetId.GetValue(target.ModNPC);

    private void UpdateServer()
    {
        var owner = Find("owner");
        var observer = Find("observer");
        var trial = owner?.GetModPlayer<SoulPrecisionTrial>();
        var other = observer?.GetModPlayer<SoulPrecisionTrial>();
        if (firstId == 0 && trial?.Active == true && Targets(owner.whoAmI).Length == 3)
        {
            firstOwner = owner.whoAmI;
            firstId = Id(trial);
            departed = trial;
            phase = "awaiting-observer";
        }
        if (firstId != 0 && !disconnectClean)
        {
            if (trial?.Active == true && other?.Active == true && Targets(observer.whoAmI).Length == 3)
                independent = Id(other) != firstId && trial.Step == 1 && trial.Misses == 0;
            if (owner == null && independent)
            {
                disconnectClean = !departed.Active && Targets(firstOwner).Length == 0 && other?.Active == true && Targets(observer.whoAmI).Length == 3;
                if (!disconnectClean) throw new Exception("离线没有按场次隔离清靶");
                phase = "awaiting-reconnect";
            }
        }
        if (disconnectClean && trial != null)
        {
            if (trial.Active && nextId == 0)
            {
                nextId = Id(trial);
                if (nextId <= firstId || Targets(owner.whoAmI).Any(n => Id(n) != nextId)) throw new Exception("重连复用了旧靶或场次");
                phase = "reconnected";
            }
            if (nextId != 0)
            {
                stepMax = Math.Max(stepMax, trial.Step);
                if (!trial.Active && trial.LastOutcome.Length > 0)
                {
                    serverClear = trial.LastOutcome.Contains("通过") && trial.Misses == 1 && trial.Clears == 0 &&
                        nativeSteps == 5 && flyingSteps == 1 && Targets(owner.whoAmI).Length == 0;
                    if (!serverClear) throw new Exception($"服务器重连验收失败：{trial.LastOutcome}，实体剑{nativeSteps}步、飞刃{flyingSteps}步");
                    phase = "completed";
                    ended = true;
                }
            }
        }
        if (ended || tick % 8 == 0) Write(ended && serverClear, phase, trial);
    }

    private void UpdateClient()
    {
        Player player = Main.LocalPlayer;
        player.Center = Anchor; player.velocity = Vector2.Zero;
        player.immune = true; player.immuneTime = 30;
        Main.playerInventory = false;
        if (!prepared) Prepare(player);
        if (tick % 6 == 0) NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
        var trial = player.GetModPlayer<SoulPrecisionTrial>();
        if (session.Role == "observer") { Observe(player, trial); return; }
        if (!requested && tick > 35 && (session.Reconnect || File.Exists(ObserverReady))) Start(trial);
        if (!trial.Active)
        {
            if (session.Reconnect && trial.Clears == 1)
            {
                ended = true;
                Write(emptyOnArrival && trial.BestMisses == 1 && File.Exists(Screenshot), "completed", trial);
                Main.instance.Exit();
            }
            else if (requested && trial.LastOutcome.Length > 0) throw new Exception("拥有端试炼结束：" + trial.LastOutcome);
            return;
        }
        if (!session.Reconnect && File.Exists(Path.Combine(session.Output, "disconnect.request")))
        {
            ended = true;
            Write(Targets(player.whoAmI).Length == 3 && trial.Clears == 0, "disconnected", trial);
            Main.instance.Exit();
            return;
        }
        if (session.Reconnect) PlayStep(player, trial);
        if (tick % 12 == 0) Write(false, "active", trial);
    }

    private void PlayStep(Player player, SoulPrecisionTrial trial)
    {
        var targets = Targets(player.whoAmI);
        if (targets.Length < 3 || targets.Any(n => Id(n) != Id(trial) || n.GetGlobalNPC<CavernSwordTarget>().Token == 0)) return;
        if (trial.Step >= 4 && !File.Exists(Screenshot)) capture = true;
        if (trial.Step == 1 && trial.Misses == 0)
        {
            if (wrongShotAt == 0 || tick - wrongShotAt >= 70)
            {
                NPC wrong = targets.First(n => n.ai[1] + 1 != trial.TargetNumber);
                Launch(player, wrong);
                wrongShotAt = tick;
                shots++;
            }
            return;
        }
        if (tick % 25 != 0) return;
        NPC correct = targets.Single(n => n.ai[1] + 1 == trial.TargetNumber);
        if (trial.Step == 2)
        {
            Aim(correct);
            var hand = player.GetModPlayer<FlyingBladeHand>();
            hand.Loaded = 1;
            hand.Launch(soul);
        }
        else Launch(player, correct);
        shots++;
    }

    private void Observe(Player player, SoulPrecisionTrial trial)
    {
        var owner = Find("owner");
        if (!requested && owner != null && tick > 30)
        {
            var targets = Targets(owner.whoAmI);
            if (targets.Length == 3 && targets.All(n => Id(n) > 0) && foreignAt == 0)
            {
                sawForeignTargets = !trial.Active;
                var target = targets[0];
                int index = Launch(player, target);
                if (index >= Main.maxProjectiles) return;
                var shot = Main.projectile[index];
                shot.ModProjectile.AI(); shot.Center = target.Center;
                crossContactBlocked = shot.ModProjectile.Colliding(shot.Hitbox, target.Hitbox) == true &&
                    target.ModNPC.CanBeHitByProjectile(shot) == false;
                shot.Damage();
                if (!sawForeignTargets || !crossContactBlocked) throw new Exception("旁观者实际接触没有正确隔离");
                foreignAt = tick;
            }
            if (foreignAt > 0 && tick - foreignAt >= 16) Start(trial);
        }
        if (trial.Active && ServerPhase() == "awaiting-reconnect")
        {
            trial.Cancel();
            phase = "observer-cancelling";
        }
        else if (phase == "observer-cancelling" && !trial.Active && trial.LastOutcome.Contains("退出") && Targets(player.whoAmI).Length == 0)
        {
            ended = true;
            Write(emptyOnArrival && sawForeignTargets && crossContactBlocked && trial.Clears == 0, "completed", trial);
        }
        else if (trial.Active && phase != "observer-cancelling" && Targets(player.whoAmI).Length == 3)
        {
            phase = "ready-disconnect";
            Write(true, phase, trial);
        }
    }

    private void Start(SoulPrecisionTrial trial)
    {
        emptyOnArrival = !trial.Active && trial.Clears == 0;
        if (!emptyOnArrival || !trial.Begin(soul)) throw new Exception("精确御剑客户端无法开独立场次");
        requested = true;
    }

    private void Prepare(Player player)
    {
        soul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId = session.SoulId(session.Role);
        soul.Attached = soul.AwakeningMemory = true;
        soul.Cores = 63; soul.Kills = SoulProgress.All; soul.Seals = SoulCurses.All;
        soul.Hosts[0] = new Item(ItemID.IronBroadsword); soul.Hosts[1] = new Item(ItemID.Katana);
        soul.RefreshStats();
        player.inventory[0] = soul.Item; player.selectedItem = 0;
        NetMessage.SendData(MessageID.SyncEquipment, number: player.whoAmI, number2: 0);
        NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
        prepared = true;
    }

    private static void Aim(NPC target)
    {
        Vector2 adjustment = target.Center - Main.MouseWorld;
        Main.mouseX += (int)MathF.Round(adjustment.X); Main.mouseY += (int)MathF.Round(adjustment.Y);
    }

    private int Launch(Player player, NPC target)
    {
        Aim(target);
        return soul.EmitBlade(player, soul.Hosts[0], 0, 1);
    }

    private string ServerPhase()
    {
        string file = Path.Combine(session.Output, "server.json");
        try
        {
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var report = JsonDocument.Parse(input);
            return report.RootElement.GetProperty("state").GetString();
        }
        catch (IOException) { return ""; }
        catch (JsonException) { return ""; }
    }

    private void Write(bool passed, string state, SoulPrecisionTrial trial)
    {
        var report = new { passed, state, role = Role, packageSha256 = session.PackageHash, tick, phase, firstId, nextId, independent,
            disconnectClean, serverClear, crossContactBlocked, sawForeignTargets, emptyOnArrival, shots, nativeSteps, flyingSteps, stepMax,
            step = trial?.Step, misses = trial?.Misses, active = trial?.Active, clears = trial?.Clears, bestMisses = trial?.BestMisses,
            bestFrames = trial?.BestFrames, outcome = trial?.LastOutcome, hudShot = File.Exists(Screenshot) };
        using var file = new FileStream(Path.Combine(session.Output, Role + ".json"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        JsonSerializer.Serialize(file, report, new JsonSerializerOptions { WriteIndented = true });
    }

    private void Abort(Exception e)
    {
        ended = true;
        session.Fail(e);
        if (!Main.dedServ) Main.instance.Exit();
    }
}
