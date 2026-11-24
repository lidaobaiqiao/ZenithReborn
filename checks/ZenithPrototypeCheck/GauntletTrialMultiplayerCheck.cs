using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 专服和双客户端的连战场景。重连后缩减夹具魂影生命，致死仍走实际实体剑与原版受击。
public sealed class GauntletTrialMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session = new();
    private static readonly PropertyInfo TrialAttempt = typeof(SoulGauntletTrial).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly PropertyInfo FoeAttempt = typeof(SoulGauntletFoe).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    private bool Enabled => Environment.GetEnvironmentVariable("ZENITH_GAUNTLET_TRIAL_MP") == "1" && session.Enabled;
    private Vector2 Anchor => new(Main.spawnTileX * 16, Main.spawnTileY * 16 - 290);
    private string ReportName => session.Reconnect ? "owner-reconnect" : session.Role;
    private string ObserverReady => Path.Combine(session.Output, "observer-menu-ready.txt");
    private string Screenshot => Path.Combine(session.Output, "owner-reconnect-gauntlet-hud.png");
    private bool ready, entering, prepared, requested, finished, capture, seenForeignFoes, crossHitBlocked, emptyOnArrival;
    private bool independent, disconnectClean, serverClear;
    private int tick, foreignAt, shots, foreignBaseline, restMask, originalOwner = -1;
    private long firstAttempt, nextAttempt;
    private SoulItem soul;
    private SoulGauntletTrial departed;
    private string phase = "starting";
    private readonly int[] waveSizes = new int[SoulGauntletTrial.Waves];
    private readonly HashSet<SoulGauntletFoe> preparedFoes = [];

    public override void Load()
    {
        if (!Main.dedServ) { Main.OnPreDraw += Connect; Main.OnPostDraw += Capture; }
    }

    public override void Unload() { Main.OnPreDraw -= Connect; Main.OnPostDraw -= Capture; }
    public override void OnWorldLoad()
    {
        if (!Enabled) return;
        ready = true;
        if (Main.dedServ) { Netplay.UseUPNP = false; Netplay.SaveOnServerExit = false; }
    }
    public override void OnWorldUnload() => ready = false;

    private void Connect(GameTime time)
    {
        if (!Enabled || finished || !Main.gameMenu) return;
        try
        {
            if (prepared) throw new Exception("魂域连战进行中返回菜单：" + Main.statusText);
            if (entering || Main.menuMode != 0) return;
            if (session.Role == "observer")
            {
                if (!File.Exists(ObserverReady)) File.WriteAllText(ObserverReady, "旁观客户端已载入菜单");
                if (ServerPhase() != "awaiting-observer") return;
            }
            entering = true;
            session.Connect("GT_");
        }
        catch (Exception e) { Abort(e); }
    }

    private void Capture(GameTime time)
    {
        if (!capture || finished || Main.gameMenu) return;
        capture = false;
        try { session.Capture(Path.GetFileName(Screenshot)); }
        catch (Exception e) { Abort(e); }
    }

    public override void PostUpdateEverything()
    {
        if (!Enabled || finished || (Main.dedServ ? !ready : Main.gameMenu)) return;
        try
        {
            tick++;
            if (tick > 7800) throw new Exception("连战联机验证超时：" + phase);
            if (Main.dedServ) UpdateServer();
            else UpdateClient();
        }
        catch (Exception e) { Abort(e); }
    }

    private static Player PlayerFor(string role) => Main.player.FirstOrDefault(p => p.active && p.name == "GT_" + role);
    private static NPC[] Foes(int owner) => Main.npc.Where(n => n.active && n.ModNPC is SoulGauntletFoe && n.ai[0] == owner).ToArray();
    private static long Attempt(SoulGauntletTrial t) => (long)TrialAttempt.GetValue(t);
    private static long FoeId(NPC n) => (long)FoeAttempt.GetValue(n.ModNPC);

    private void UpdateServer()
    {
        var owner = PlayerFor("owner");
        var observer = PlayerFor("observer");
        var trial = owner?.GetModPlayer<SoulGauntletTrial>();
        var other = observer?.GetModPlayer<SoulGauntletTrial>();
        if (firstAttempt == 0 && trial?.Active == true && Foes(owner.whoAmI).Length == 2)
        {
            originalOwner = owner.whoAmI;
            firstAttempt = Attempt(trial);
            departed = trial;
            foreignBaseline = Foes(originalOwner).Sum(n => n.life);
            phase = "awaiting-observer";
        }
        if (firstAttempt != 0 && !disconnectClean)
        {
            if (trial?.Active == true && other?.Active == true && Foes(observer.whoAmI).Length == 2)
            {
                independent = true;
                crossHitBlocked = Foes(originalOwner).Sum(n => n.life) == foreignBaseline && Attempt(other) != firstAttempt;
            }
            if (owner == null && independent)
            {
                disconnectClean = !departed.Active && Foes(originalOwner).Length == 0 && other?.Active == true && Foes(observer.whoAmI).Length == 2;
                if (!disconnectClean || !crossHitBlocked) throw new Exception("连战离线清理或跨玩家伤害归属错误");
                phase = "awaiting-reconnect";
            }
        }
        if (disconnectClean && trial != null)
        {
            if (trial.Active && nextAttempt == 0)
            {
                nextAttempt = Attempt(trial);
                if (nextAttempt <= firstAttempt) throw new Exception("重连复用了旧连战身份");
                phase = "reconnected";
            }
            if (nextAttempt != 0 && trial.Active)
            {
                if (trial.Resting) restMask |= 1 << trial.Wave;
                var foes = Foes(owner.whoAmI);
                waveSizes[trial.Wave - 1] = Math.Max(waveSizes[trial.Wave - 1], foes.Length);
                foreach (var npc in foes)
                {
                    if (FoeId(npc) != nextAttempt) throw new Exception("重连后活动魂影仍属于旧场次");
                    if (!preparedFoes.Add((SoulGauntletFoe)npc.ModNPC)) continue;
                    npc.life = 30;
                    npc.netUpdate = true;
                }
            }
            if (nextAttempt != 0 && !trial.Active && trial.LastOutcome.Length > 0)
            {
                serverClear = trial.LastOutcome.Contains("通过") && trial.Clears == 0 && waveSizes.SequenceEqual(new[]{ 2, 3, 4 }) && restMask == 6 && Foes(owner.whoAmI).Length == 0;
                if (!serverClear) throw new Exception("重连后的服务器连战失败：" + trial.LastOutcome);
                phase = "completed";
                finished = true;
            }
        }
        if (finished || tick % 12 == 0) Write(finished && serverClear, phase, trial);
    }

    private void UpdateClient()
    {
        Player player = Main.LocalPlayer;
        player.Center = Anchor;
        player.velocity = Vector2.Zero;
        player.immune = true;
        player.immuneTime = 30;
        Main.playerInventory = false;
        if (!prepared) Prepare(player);
        if (tick % 6 == 0) NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
        var trial = player.GetModPlayer<SoulGauntletTrial>();
        if (session.Role == "observer") { Observe(player, trial); return; }
        if (!requested && tick > 45 && (session.Reconnect || File.Exists(ObserverReady))) Start(trial);
        if (!trial.Active)
        {
            if (session.Reconnect && trial.Clears == 1)
            {
                finished = true;
                Write(emptyOnArrival && trial.BestFrames > 0 && File.Exists(Screenshot), "completed", trial);
                Main.instance.Exit();
            }
            else if (requested && trial.LastOutcome.Length > 0) throw new Exception("拥有端连战结束：" + trial.LastOutcome);
            return;
        }
        if (!session.Reconnect && File.Exists(Path.Combine(session.Output, "disconnect.request")))
        {
            finished = true;
            Write(trial.Active && Foes(player.whoAmI).Length == 2 && trial.Clears == 0, "disconnected", trial);
            Main.instance.Exit();
            return;
        }
        var target = Foes(player.whoAmI).FirstOrDefault(n => n.life <= 30 && FoeId(n) == Attempt(trial));
        if (session.Reconnect && !trial.Resting && target != null)
        {
            if (trial.Wave == 2 && !File.Exists(Screenshot)) capture = true;
            if (tick % 18 == 0) { Launch(player, target); shots++; }
        }
        if (tick % 20 == 0) Write(false, "active", trial);
    }

    private void Observe(Player player, SoulGauntletTrial trial)
    {
        var owner = PlayerFor("owner");
        if (!requested && owner != null && tick > 45)
        {
            var target = Foes(owner.whoAmI).FirstOrDefault(n => FoeId(n) > 0);
            if (target != null && foreignAt == 0)
            {
                seenForeignFoes = !trial.Active && Foes(owner.whoAmI).Length == 2;
                int index = Launch(player, target);
                if (index >= Main.maxProjectiles) return;
                var shot = Main.projectile[index];
                shot.ModProjectile.AI();
                shot.Center = target.Center;
                int life = target.life;
                bool contact = shot.ModProjectile.Colliding(shot.Hitbox, target.Hitbox) == true;
                shot.Damage();
                crossHitBlocked = contact && target.life == life;
                if (!seenForeignFoes || !crossHitBlocked) throw new Exception("旁观端未能验证明确接触下的攻击隔离");
                foreignAt = tick;
            }
            if (foreignAt > 0 && tick - foreignAt >= 45) Start(trial);
        }
        if (trial.Active && ServerPhase() == "awaiting-reconnect")
        {
            trial.Cancel();
            phase = "observer-cancelling";
        }
        else if (phase == "observer-cancelling" && !trial.Active && trial.LastOutcome.Contains("退出") && Foes(player.whoAmI).Length == 0)
        {
            finished = true;
            Write(emptyOnArrival && seenForeignFoes && crossHitBlocked && trial.Clears == 0, "completed", trial);
        }
        else if (trial.Active && phase != "observer-cancelling" && Foes(player.whoAmI).Length == 2)
        {
            phase = "ready-disconnect";
            Write(true, phase, trial);
        }
    }

    private void Start(SoulGauntletTrial trial)
    {
        emptyOnArrival = !trial.Active && trial.Clears == 0;
        if (!emptyOnArrival || !trial.Begin(soul)) throw new Exception("连战客户端无法申请独立场次");
        requested = true;
    }

    private void Prepare(Player player)
    {
        soul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId = session.SoulId(session.Role);
        soul.Attached = soul.AwakeningMemory = true;
        soul.Cores = 63;
        soul.Kills = SoulProgress.All;
        soul.Seals = SoulCurses.All;
        soul.Hosts[0] = new Item(ItemID.IronBroadsword);
        soul.RefreshStats();
        player.inventory[0] = soul.Item;
        player.selectedItem = 0;
        NetMessage.SendData(MessageID.SyncEquipment, number: player.whoAmI, number2: 0);
        NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
        prepared = true;
    }

    private int Launch(Player player, NPC target)
    {
        Vector2 adjustment = target.Center - Main.MouseWorld;
        Main.mouseX += (int)MathF.Round(adjustment.X);
        Main.mouseY += (int)MathF.Round(adjustment.Y);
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

    private void Write(bool passed, string state, SoulGauntletTrial trial)
    {
        var report = new { passed, state, role = ReportName, packageSha256 = session.PackageHash, tick, phase, firstAttempt, nextAttempt,
            independent, crossHitBlocked, disconnectClean, serverClear, seenForeignFoes, emptyOnArrival, waveSizes, restMask, shots,
            wave = trial?.Wave, remaining = trial?.Remaining, active = trial?.Active, clears = trial?.Clears, bestFrames = trial?.BestFrames,
            outcome = trial?.LastOutcome, hudShot = File.Exists(Screenshot), reducedFixtureLife = 30 };
        using var file = new FileStream(Path.Combine(session.Output, ReportName + ".json"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        JsonSerializer.Serialize(file, report, new JsonSerializerOptions { WriteIndented = true });
    }

    private void Abort(Exception e)
    {
        finished = true;
        session.Fail(e);
        if (!Main.dedServ) Main.instance.Exit();
    }
}
