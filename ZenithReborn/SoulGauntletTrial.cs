using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 波次成员按实际出生对象登记，NPC 槽号复用、非死亡消失和清场均不计为击败。
public sealed class SoulGauntletTrial : ModPlayer
{
    public const int Waves = 3;
    public const int WaveFrames = 25 * 60;
    public const int RestFrames = 2 * 60;
    public const int Radius = 48 * 16;
    internal const int MaxScoreFrames = Waves * WaveFrames + (Waves - 1) * RestFrames;

    private string soulId;
    private string requestedSoulId;
    private uint started;
    private uint phaseStarted;
    private Vector2 origin;
    private readonly List<SoulGauntletFoe> foes = [];
    private readonly List<Vector2> spawnPoints = [];

    private bool resting;
    private int wave;
    private int sentRemaining;
    private static long nextAttempt;
    private long attempt, latestFinished;
    private uint lastRequest, remoteReceived;
    private bool requested;
    private SoulGauntletSnapshot remote;

    private bool Client => Main.netMode == NetmodeID.MultiplayerClient;
    public bool Active => Client ? remote.Active : soulId != null;
    internal long Attempt => Client ? remote.Attempt : attempt;
    public bool Resting => Client ? remote.Resting : resting;
    public int Wave => Client ? remote.Wave : wave;
    public int Remaining => Client ? remote.Remaining : foes.Count(foe => !foe.Defeated);
    public int Clears { get; private set; }
    public int BestFrames { get; private set; }
    public string LastOutcome { get; private set; } = "";
    public float DistanceFromCenter => Vector2.Distance(Player.Center, Client ? remote.Origin : origin);
    private uint PhaseElapsed => Main.GameUpdateCount - phaseStarted;
    private int FramesLeft => Client ? remote.Frames - (int)Math.Min((uint)remote.Frames, Main.GameUpdateCount - remoteReceived) :
        (int)Math.Max(0, (Resting ? RestFrames : WaveFrames) - (double)PhaseElapsed);
    public int SecondsLeft => Active ? (FramesLeft + 59) / 60 : 0;

    public bool CanBegin(SoulItem soul) => SoulTrialAccess.CanStart(Player, soul, multiplayer: true);

    public bool Begin(SoulItem soul)
    {
        if (!CanBegin(soul)) return false;
        if (Client)
        {
            if (!SoulTrialNetwork.RequestStart(soul, SoulTrialMode.Gauntlet)) return false;
            requestedSoulId = soul.SoulId;
            return true;
        }
        origin = Player.Center;
        if (!SoulTrialArena.FindGauntletSpawns(origin, Waves + 1, spawnPoints))
        {
            Notify(SoulGauntletOutcome.ArenaBlocked, 1, 0, 0);
            if (Main.netMode == NetmodeID.Server) SendDenial(SoulGauntletOutcome.ArenaBlocked);
            return false;
        }

        soulId = soul.SoulId;
        attempt = System.Threading.Interlocked.Increment(ref nextAttempt);
        started = Main.GameUpdateCount;
        wave = 1;
        LastOutcome = "";
        return SpawnWave();
    }

    public void Cancel()
    {
        if (!Active) return;
        if (Client) SoulTrialNetwork.RequestCancel(Attempt, SoulTrialMode.Gauntlet);
        else End(SoulGauntletOutcome.Cancelled);
    }

    internal void RequestBegin(Guid id)
    {
        uint now = Main.GameUpdateCount;
        if (requested && now - lastRequest < 20) return;
        requested = true;
        lastRequest = now;
        if (Active) { Broadcast(); return; }
        if (Player.HeldItem.ModItem is SoulItem soul && Guid.TryParseExact(soul.SoulId, "N", out var held) && held == id && CanBegin(soul)) Begin(soul);
        else SendDenial(SoulGauntletOutcome.Unavailable);
    }

    internal bool Owns(SoulGauntletFoe foe) => !Client && Active && !Resting && foe.Attempt == Attempt &&
        !Player.dead && Player.active && foes.Contains(foe);

    internal bool CanFight(SoulGauntletFoe foe) => !Player.dead && Player.active && CurrentSoul != null &&
        (Client ? Player.whoAmI == Main.myPlayer && Active && !Resting && foe.Attempt == Attempt && foe.Wave == Wave :
            Owns(foe) && PhaseElapsed < WaveFrames);

    private SoulItem CurrentSoul => Player.HeldItem.ModItem is SoulItem soul && SoulTrialAccess.IsHolding(Player, soul) &&
        soul.SoulId == (Client ? requestedSoulId : soulId) ? soul : null;

    internal bool Accepts(Projectile projectile) => projectile.owner == Player.whoAmI &&
        projectile.GetGlobalProjectile<SoulSource>() is { } source &&
        !SoulPrimaryCombat.IsThinbladeDisabled(projectile) && !SoulPrimaryCombat.IsRetired(projectile) &&
        source.TryResolve(projectile, out _, out var soul) && ReferenceEquals(soul, CurrentSoul);

    public override void PostUpdate()
    {
        if (Client || !Active) return;
        if (Player.dead || !Player.active)
        {
            End(SoulGauntletOutcome.Dead);
            return;
        }
        if (CurrentSoul?.Active.Any() != true)
        {
            End(SoulGauntletOutcome.HeldChanged);
            return;
        }
        if (Vector2.DistanceSquared(Player.Center, origin) > Radius * Radius)
        {
            End(SoulGauntletOutcome.Away);
            return;
        }
        if (Resting)
        {
            if (PhaseElapsed >= RestFrames)
            {
                wave++;
                SpawnWave();
            }
            else if (Main.GameUpdateCount % 60 == 0) Broadcast();
            return;
        }
        if (foes.Any(foe => !foe.Defeated && !foe.IsPresent))
        {
            End(SoulGauntletOutcome.MissingFoe);
            return;
        }
        if (Remaining == 0)
        {
            if (Wave == Waves)
            {
                int elapsed = (int)Math.Clamp(Main.GameUpdateCount - started, 1U, (uint)MaxScoreFrames);
                if (Main.netMode == NetmodeID.SinglePlayer) RecordClear(elapsed);
                End(SoulGauntletOutcome.Cleared, elapsed);
                return;
            }
            foes.Clear();
            resting = true;
            phaseStarted = Main.GameUpdateCount;
            Broadcast();
            return;
        }
        if (PhaseElapsed >= WaveFrames) End(SoulGauntletOutcome.TimedOut);
        else if (sentRemaining != Remaining || Main.GameUpdateCount % 60 == 0) Broadcast();
    }

    public override void UpdateDead()
    {
        if (!Client && Active) End(SoulGauntletOutcome.Dead);
    }

    private bool SpawnWave()
    {
        resting = false;
        phaseStarted = Main.GameUpdateCount;
        int count = Wave + 1;
        if (Main.npc.Take(Main.maxNPCs).Count(npc => !npc.active) < count ||
            !SoulTrialArena.FindGauntletSpawns(origin, count, spawnPoints))
        {
            End(SoulGauntletOutcome.ArenaBlocked);
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            Vector2 point = spawnPoints[i];
            bool charger = (i + Wave) % 2 == 0;
            int index = NPC.NewNPC(Player.GetSource_Misc("ZenithGauntletTrial"), (int)point.X, (int)point.Y,
                ModContent.NPCType<SoulGauntletFoe>(), ai0: Player.whoAmI, ai1: charger ? 1 : 0, ai2: Wave, ai3: i);
            if (index >= Main.maxNPCs || Main.npc[index].ModNPC is not SoulGauntletFoe foe)
            {
                End(SoulGauntletOutcome.ArenaBlocked);
                return false;
            }
            foe.Configure(Attempt, Wave, charger);
            foes.Add(foe);
            if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.SyncNPC, number: index);
        }
        Broadcast();
        return true;
    }

    private void RecordClear(int elapsed)
    {
        if (Clears < int.MaxValue) Clears++;
        if (BestFrames == 0 || elapsed < BestFrames) BestFrames = elapsed;
    }

    private void SendDenial(SoulGauntletOutcome outcome) => SoulTrialNetwork.SendGauntletSnapshot(Player.whoAmI, new(0, 1, 0, false, 0, 0, origin, outcome));

    private void Broadcast(SoulGauntletOutcome outcome = SoulGauntletOutcome.None, int score = 0)
    {
        sentRemaining = Remaining;
        if (Main.netMode == NetmodeID.Server)
            SoulTrialNetwork.SendGauntletSnapshot(Player.whoAmI, new(attempt, Wave, sentRemaining, Resting,
                outcome == SoulGauntletOutcome.None ? FramesLeft : 0, score, origin, outcome));
    }

    internal void ReceiveSnapshot(SoulGauntletSnapshot snapshot)
    {
        if (!Client || Player.whoAmI != Main.myPlayer) return;
        if (snapshot.IsDenial)
        {
            if (!Active) Notify(snapshot.Outcome, 1, 0, 0);
            return;
        }
        if (snapshot.Attempt < remote.Attempt || snapshot.Attempt <= latestFinished) return;
        remote = snapshot;
        remoteReceived = Main.GameUpdateCount;
        if (snapshot.Active) { LastOutcome = ""; return; }
        latestFinished = snapshot.Attempt;
        if (snapshot.Outcome == SoulGauntletOutcome.Cleared) RecordClear(snapshot.Score);
        Notify(snapshot.Outcome, snapshot.Wave, snapshot.Remaining, snapshot.Score);
    }

    private void End(SoulGauntletOutcome outcome, int score = 0)
    {
        Broadcast(outcome, score);
        Notify(outcome, Wave, Remaining, score);
        ClearAttempt();
    }

    private void Notify(SoulGauntletOutcome outcome, int wave, int remaining, int score)
    {
        LastOutcome = outcome switch
        {
            SoulGauntletOutcome.ArenaBlocked => "没有足够的空间布置连战，请到地表或开阔平台重试。",
            SoulGauntletOutcome.Cancelled => "已退出魂域连战。",
            SoulGauntletOutcome.Dead => "角色死亡或已离开，魂域连战结束。",
            SoulGauntletOutcome.HeldChanged => "需继续持用同一枚有效剑魂，魂域连战结束。",
            SoulGauntletOutcome.Away => "已离开试炼范围，魂域连战结束。",
            SoulGauntletOutcome.MissingFoe => "有魂影脱离了本场连战，请重试。",
            SoulGauntletOutcome.TimedOut => $"第{wave}波超时，还有{remaining}个魂影未击败。",
            SoulGauntletOutcome.Cleared => $"通过魂域连战，用时{Seconds(score)}秒。称号「破阵者」已可查阅。",
            _ => "服务器尚不能开启魂域连战，请继续持用同一枚已复生剑魂后重试。"
        };
        if (!Main.dedServ && Player.whoAmI == Main.myPlayer) Main.NewText(LastOutcome, new Color(242, 214, 149));
    }

    private void ClearAttempt()
    {
        soulId = null;
        resting = false;
        foreach (var foe in foes)
            if (foe.IsPresent) foe.Despawn();
        foes.Clear();
    }

    public override void OnEnterWorld()
    {
        ClearAttempt();
        attempt = latestFinished = 0;
        remote = default;
        requested = false;
        requestedSoulId = null;
        LastOutcome = "";
    }

    public override void PlayerDisconnect() => OnEnterWorld();

    public static string Seconds(int frames) => (frames / 60d).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    public override void SaveData(TagCompound tag)
    {
        if (Clears <= 0) return;
        tag["gauntletClears"] = Clears;
        tag["gauntletBestFrames"] = BestFrames;
    }

    public override void LoadData(TagCompound tag)
    {
        Clears = Math.Max(0, tag.GetInt("gauntletClears"));
        BestFrames = Clears > 0 ? Math.Clamp(tag.GetInt("gauntletBestFrames"), 0, MaxScoreFrames) : 0;
    }
}
