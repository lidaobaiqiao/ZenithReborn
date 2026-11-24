using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 三进程与真实连接，摆放靶和选择弹体为固定输入，伤害、命中与成绩走生产路径。
public sealed class SurvivalTrialMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session = new();
    private static readonly PropertyInfo AttemptProperty = typeof(SoulSurvivalTrial).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly PropertyInfo AcceptedProperty = typeof(SoulSource).GetProperty("ServerAcceptedPrimary", BindingFlags.Instance | BindingFlags.NonPublic);
    private static int traced;
    private MonoMod.RuntimeDetour.Hook packetHook;
    private delegate void PacketOriginal(global::ZenithReborn.ZenithReborn mod, BinaryReader reader, int who);
    private bool Enabled => Environment.GetEnvironmentVariable("ZENITH_SURVIVAL_TRIAL_MP") == "1" && session.Enabled;
    private bool worldReady, entering, finished, prepared, requested, hurt, observedEmpty, captureHud;
    private int tick, shots, furthestRound, peakHits;
    private string state = "starting";
    private SoulItem soul;
    private SoulSurvivalTrial firstTrial;
    private long firstAttempt, reconnectAttempt;
    private bool independentObserver, disconnectClean, serverClear;
    private Vector2 Anchor => new(Main.spawnTileX * 16, Main.spawnTileY * 16 - 176);
    private string ReportName => session.Reconnect ? "owner-reconnect" : session.Role;
    private string ServerReport => Path.Combine(session.Output, "server.json");
    private string ObserverMenuReady => Path.Combine(session.Output, "observer-menu-ready.txt");
    private string Screenshot => Path.Combine(session.Output, "owner-reconnect-survival-hud.png");

    public override void Load()
    {
        if (Main.dedServ)
        {
            if (Enabled) packetHook = new(typeof(global::ZenithReborn.ZenithReborn).GetMethod("HandlePacket"),
                typeof(SurvivalTrialMultiplayerCheck).GetMethod(nameof(TracePacket), BindingFlags.Static | BindingFlags.NonPublic));
            return;
        }
        Main.OnPreDraw += Connect;
        Main.OnPostDraw += Capture;
    }

    public override void Unload()
    {
        packetHook?.Dispose();
        Main.OnPreDraw -= Connect;
        Main.OnPostDraw -= Capture;
    }

    private static void TracePacket(PacketOriginal original, global::ZenithReborn.ZenithReborn mod, BinaryReader reader, int who)
    {
        long position = reader.BaseStream.Position;
        if (traced >= 80 || reader.ReadByte() != 17 || reader.ReadByte() != 2)
        {
            reader.BaseStream.Position = position;
            original(mod, reader, who);
            return;
        }
        long attempt = reader.ReadInt64();
        byte round = reader.ReadByte();
        int identity = reader.ReadInt32();
        short slot = reader.ReadInt16();
        long token = reader.ReadInt64();
        reader.BaseStream.Position = position;
        NPC target = Main.npc[slot];
        Projectile p = Main.projectile.FirstOrDefault(p => p.active && p.owner == who && p.identity == identity);
        var trial = Main.player[who].GetModPlayer<SoulSurvivalTrial>();
        int before = trial.Hits;
        var bounds = target.Hitbox;
        bounds.Inflate(64, 64);
        var source = p?.GetGlobalProjectile<SoulSource>();
        bool accepted = source != null && (bool)AcceptedProperty.GetValue(source);
        bool contact = p?.ModProjectile?.Colliding(p.Hitbox, bounds) == true;
        var registry = typeof(SoulSurvivalTrial).GetField("strikes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(trial);
        var strikes = (Dictionary<long, uint>)registry.GetType().GetField("strikes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(registry);
        uint age = strikes.TryGetValue(token, out uint seen) ? Main.GameUpdateCount - seen : uint.MaxValue;
        original(mod, reader, who);
        traced++;
        Console.WriteLine($"生存命中诊断 场{attempt}段{round} 目标{slot} 令牌{token}/{target.GetGlobalNPC<CavernSwordTarget>().Token} " +
            $"弹体{identity}/{p?.ModProjectile?.GetType().Name} 来源{accepted} 接触{contact} 受击{age} " +
            $"位置{p?.Center}/{target.Center} 玩家{Main.player[who].Center} 选点{(p?.ModProjectile as SoulBlade)?.TargetOffset} 计分{before}->{trial.Hits}");
    }

    public override void OnWorldLoad()
    {
        if (!Enabled) return;
        worldReady = true;
        if (Main.dedServ) { Netplay.UseUPNP = false; Netplay.SaveOnServerExit = false; }
    }

    public override void OnWorldUnload() => worldReady = false;

    private void Connect(GameTime time)
    {
        if (!Enabled || Main.dedServ || finished || !Main.gameMenu) return;
        try
        {
            if (prepared) throw new Exception("生存试炼未完成就回到菜单：" + Main.statusText);
            if (entering || Main.menuMode != 0) return;
            if (session.Role == "observer")
            {
                if (!File.Exists(ObserverMenuReady)) File.WriteAllText(ObserverMenuReady, "旁观客户端已载入至菜单");
                if (ReadServerState() != "awaiting-observer") return;
            }
            entering = true;
            session.Connect("SV_");
        }
        catch (Exception failure) { Abort(failure); }
    }

    private void Capture(GameTime time)
    {
        if (!captureHud || Main.gameMenu || finished) return;
        captureHud = false;
        try { session.Capture(Path.GetFileName(Screenshot)); }
        catch (Exception failure) { Abort(failure); }
    }

    public override void PostUpdateEverything()
    {
        if (!Enabled || finished || (Main.dedServ ? !worldReady : Main.gameMenu)) return;
        try
        {
            tick++;
            if (tick > 8400) throw new Exception("生存联机夹具超时：" + state);
            if (Main.dedServ) UpdateServer();
            else UpdateClient();
        }
        catch (Exception failure) { Abort(failure); }
    }

    private static Player Find(string role) => Main.player.FirstOrDefault(player => player.active && player.name == "SV_" + role);
    private static long Attempt(SoulSurvivalTrial trial) => (long)AttemptProperty.GetValue(trial);
    private static NPC[] Targets() => Main.npc.Where(npc => npc.active && npc.ModNPC is SurvivalTrialFixtureTarget).OrderBy(npc => npc.ai[0]).ToArray();

    private void UpdateServer()
    {
        var owner = Find("owner");
        var observer = Find("observer");
        if (Targets().Length == 0 && owner != null)
            for (int i = 0; i < 2; i++) NPC.NewNPC(owner.GetSource_Misc("SurvivalFixture"), (int)Anchor.X + (i == 0 ? -185 : 240),
                (int)Anchor.Y + 50, ModContent.NPCType<SurvivalTrialFixtureTarget>(), ai0: i + 1);
        var trial = owner?.GetModPlayer<SoulSurvivalTrial>();
        var otherTrial = observer?.GetModPlayer<SoulSurvivalTrial>();
        if (firstTrial == null && trial is { Active: true, Hits: > 0 })
        {
            firstTrial = trial;
            firstAttempt = Attempt(trial);
            state = "awaiting-observer";
        }
        if (firstTrial != null && !disconnectClean)
        {
            if (trial?.Active == true && otherTrial?.Active == true && Attempt(otherTrial) != firstAttempt)
                independentObserver = true;
            if (owner == null && independentObserver)
            {
                disconnectClean = !firstTrial.Active && Attempt(firstTrial) == 0 && otherTrial?.Active == true;
                if (!disconnectClean) throw new Exception("活动中断线没有只清理离开者的场次");
                state = "awaiting-reconnect";
            }
        }
        if (disconnectClean && owner != null && trial != null)
        {
            if (trial.Active && reconnectAttempt == 0)
            {
                reconnectAttempt = Attempt(trial);
                if (reconnectAttempt <= firstAttempt) throw new Exception("重连复用了旧场次");
                state = "reconnected";
            }
            if (reconnectAttempt != 0)
            {
                furthestRound = Math.Max(furthestRound, Math.Min(trial.Round, SoulSurvivalTrial.Rounds));
                peakHits = Math.Max(peakHits, trial.Hits);
                if (!trial.Active && trial.LastOutcome.Length > 0)
                {
                    serverClear = trial.LastOutcome.Contains("通过") && trial.HurtCount == 1 && trial.Clears == 0;
                    if (!serverClear) throw new Exception("重连后服务器通关失败：" + trial.LastOutcome);
                    state = "completed";
                    finished = true;
                }
            }
        }
        if (finished || tick % 12 == 0) Write(finished && serverClear, state, trial);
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
        // 固定输入使角色悬停；显式走原版位置同步，防止客户端保持测试位置时专服继续按重力下落。
        if (tick % 6 == 0) NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
        var trial = player.GetModPlayer<SoulSurvivalTrial>();
        NPC[] targets = Targets();
        if (targets.Length < 2 || targets.Any(npc => npc.GetGlobalNPC<CavernSwordTarget>().Token == 0)) return;
        if (!requested && tick > 45 && (session.Reconnect || session.Role == "observer" || File.Exists(ObserverMenuReady)))
        {
            observedEmpty = !trial.Active && trial.Clears == 0;
            if (!observedEmpty || !trial.Begin(soul)) throw new Exception("客户端进世界后没有独立申请条件");
            requested = true;
        }
        if (session.Role == "observer")
        {
            if (trial.Active && ReadServerState() == "awaiting-reconnect")
            {
                trial.Cancel();
                state = "observer-cancelling";
            }
            else if (state == "observer-cancelling" && !trial.Active && trial.LastOutcome.Contains("退出"))
            {
                finished = true;
                Write(observedEmpty && trial.Clears == 0, "completed", trial);
            }
            else if (observedEmpty && trial.Active && state != "observer-cancelling")
            {
                state = "ready-disconnect";
                Write(true, state, trial);
            }
            return;
        }

        if (!trial.Active)
        {
            if (session.Reconnect && trial.Clears == 1)
            {
                finished = true;
                Write(observedEmpty && trial.BestHurtCount == 1 && File.Exists(Screenshot), "completed", trial);
                Main.instance.Exit();
            }
            else if (requested && trial.LastOutcome.Length > 0) throw new Exception("生存试炼已结束：" + trial.LastOutcome);
            return;
        }
        furthestRound = Math.Max(furthestRound, trial.Round);
        peakHits = Math.Max(peakHits, trial.Hits);
        if (!session.Reconnect && File.Exists(Path.Combine(session.Output, "disconnect.request")))
        {
            finished = true;
            Write(trial.Active && peakHits > 0 && trial.Clears == 0, "disconnected", trial);
            Main.instance.Exit();
            return;
        }
        if (session.Reconnect && !hurt && trial.Round == 2)
        {
            player.immune = false;
            player.immuneTime = 0;
            hurt = player.Hurt(PlayerDeathReason.ByNPC(targets[0].whoAmI), 30, 0, dodgeable: false, knockback: 0) > 0;
        }
        if (session.Reconnect && trial.Round == 3 && trial.Hits > 0 && !File.Exists(Screenshot)) captureHud = true;
        if (trial.Hits < 2 && tick % 32 == 0) Launch(player, targets[shots++ % 2], trial.Round);
        if (tick % 20 == 0) Write(false, "active", trial);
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
        soul.Hosts[1] = new Item(ItemID.Katana);
        soul.RefreshStats();
        player.inventory[0] = soul.Item;
        player.selectedItem = 0;
        NetMessage.SendData(MessageID.SyncEquipment, number: player.whoAmI, number2: 0);
        NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
        prepared = true;
    }

    private void Launch(Player player, NPC target, int round)
    {
        if (round == 2)
        {
            var hand = player.GetModPlayer<FlyingBladeHand>();
            hand.Loaded = 1;
            hand.AimOverride = target.Center;
            hand.Launch(soul);
            return;
        }
        Vector2 adjustment = target.Center - Main.MouseWorld;
        Main.mouseX += (int)MathF.Round(adjustment.X);
        Main.mouseY += (int)MathF.Round(adjustment.Y);
        soul.EmitBlade(player, soul.Hosts[0], 0, 1);
    }

    private string ReadServerState()
    {
        if (!File.Exists(ServerReport)) return "";
        try { using var data = JsonDocument.Parse(File.ReadAllText(ServerReport)); return data.RootElement.GetProperty("state").GetString(); }
        catch (IOException) { return ""; }
        catch (JsonException) { return ""; }
    }

    private void Write(bool passed, string phase, SoulSurvivalTrial trial)
    {
        var report = new { passed, state = phase, role = ReportName, packageSha256 = session.PackageHash, tick, independentObserver,
            firstAttempt, reconnectAttempt, disconnectClean, serverClear, observedEmpty, shots, furthestRound, peakHits,
            active = trial?.Active, round = trial?.Round, hits = trial?.Hits, hurts = trial?.HurtCount, clears = trial?.Clears,
            bestHurtCount = trial?.BestHurtCount, outcome = trial?.LastOutcome, hudShot = File.Exists(Screenshot),
            targets = Targets().Select(npc => new { slot = npc.whoAmI, npc.life, npc.lastInteraction }).ToArray() };
        string path = Path.Combine(session.Output, ReportName + ".json");
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        JsonSerializer.Serialize(stream, report, new JsonSerializerOptions { WriteIndented = true });
    }

    private void Abort(Exception failure)
    {
        finished = true;
        session.Fail(failure);
        if (!Main.dedServ) Main.instance.Exit();
    }
}

public sealed class SurvivalTrialFixtureTarget : ModNPC
{
    public override string Texture => "Terraria/Images/NPC_" + NPCID.Zombie;
    public override void SetDefaults()
    {
        NPC.width = 72;
        NPC.height = 96;
        NPC.lifeMax = 1000000;
        NPC.damage = NPC.defense = 0;
        NPC.knockBackResist = 0;
        NPC.aiStyle = -1;
        NPC.noGravity = NPC.noTileCollide = true;
    }
    public override bool CheckActive() => false;
    public override bool CanHitPlayer(Player target, ref int cooldownSlot) => false;
}
