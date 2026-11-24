using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 生存试炼使用玩家所在世界的敌人与实伤。进行中的挑战仅存内存，个人成绩随角色保存。
public sealed class SoulSurvivalTrial : ModPlayer
{
    public const int RoundFrames = 10 * 60;
    public const int Rounds = 3;
    public const int TargetsRequired = 2;
    public const int HurtLimit = 3;
    public const int Radius = 640;

    private string soulId;
    private ulong started;
    private Vector2 origin;
    private int round;
    private int hurts;
    private readonly HashSet<long> targets = [];
    private readonly SoulTrialStrikeLedger strikes = new();
    private static long nextAttempt;
    private long attempt;
    private long latestFinished;
    private uint lastRequest;
    private bool requested;
    private SoulSurvivalSnapshot remote;
    private uint remoteReceived;

    private bool Client => Main.netMode == NetmodeID.MultiplayerClient;
    public bool Active => Client ? remote.Active : soulId != null;
    internal long Attempt => Client ? remote.Attempt : attempt;
    public int Round => Client ? remote.Round : round + 1;
    public int Hits => Client ? remote.Hits : targets.Count;
    public int HurtCount => Client ? remote.Hurts : hurts;
    public int Clears { get; private set; }
    public int BestHurtCount { get; private set; } = -1;
    public string LastOutcome { get; private set; } = "";
    public bool HasTitle => Clears > 0;
    public float DistanceFromCenter => Vector2.Distance(Player.Center, Client ? remote.Origin : origin);
    private int FramesLeft => Client ? Math.Max(0, remote.Frames - (int)Math.Min((uint)remote.Frames, Main.GameUpdateCount - remoteReceived)) :
        (int)Math.Max(0, RoundFrames * Round - (double)((uint)(Main.GameUpdateCount - started)));
    public int SecondsLeft => Active ? (FramesLeft + 59) / 60 : 0;

    public bool CanBegin(SoulItem soul) => SoulTrialAccess.CanStart(Player, soul, multiplayer: true);

    public bool Begin(SoulItem soul)
    {
        if (!CanBegin(soul)) return false;
        if (Client) return SoulTrialNetwork.RequestStart(soul);
        soulId = soul.SoulId;
        attempt = System.Threading.Interlocked.Increment(ref nextAttempt);
        started = Main.GameUpdateCount;
        origin = Player.Center;
        round = hurts = 0;
        targets.Clear();
        strikes.Clear();
        LastOutcome = "";
        Broadcast();
        return true;
    }

    internal void RequestBegin(Guid id)
    {
        uint now = Main.GameUpdateCount;
        if (requested && now - lastRequest < 20) return;
        lastRequest = now;
        requested = true;
        if (Active) { Broadcast(); return; }
        if (Player.HeldItem.ModItem is SoulItem soul && Guid.TryParseExact(soul.SoulId,"N",out var held) && held == id && Begin(soul)) return;
        Broadcast(SoulSurvivalOutcome.Unavailable);
    }

    public void Cancel()
    {
        if (!Active) return;
        if (Client) SoulTrialNetwork.RequestCancel(Attempt);
        else End(SoulSurvivalOutcome.Cancelled);
    }

    public override void PostUpdate()
    {
        if (!Client && Active)
        {
            int previous = round;
            if (Advance() && (round != previous || Main.GameUpdateCount % 60 == 0)) Broadcast();
        }
    }

    internal void RecordPrimary(Projectile projectile, SoulSource source, NPC target)
    {
        if (Client || !Active || source.SoulId != soulId || !SoulPrimaryCombat.IsPrimary(projectile) ||
            SoulPrimaryCombat.IsThinbladeDisabled(projectile) || SoulPrimaryCombat.IsRetired(projectile) ||
            !HardOrePlayer.ValidTarget(target,false) || target.SpawnedFromStatue)
            return;
        if (!Advance() || targets.Count >= TargetsRequired || !source.TryResolve(projectile,out _,out _)) return;
        var root = WoodCombat.Root(target);
        if (root.SpawnedFromStatue || Vector2.DistanceSquared(root.Center, origin) > Radius * Radius) return;
        if (targets.Add(root.GetGlobalNPC<HardOreTarget>().Id)) Broadcast();
    }

    internal void ObserveStrike(NPC target)
    {
        if (Main.netMode != NetmodeID.Server || !Active || !HardOrePlayer.ValidTarget(target, false) || target.SpawnedFromStatue ||
            Vector2.DistanceSquared(target.Center, origin) > (Radius + 96) * (Radius + 96)) return;
        strikes.Observe(target);
    }

    internal void ReceiveHit(long id, int expectedRound, int identity, int index, long token)
    {
        if (Main.netMode != NetmodeID.Server || id != attempt || !Active || !Advance() || expectedRound != Round || Hits >= TargetsRequired ||
            !strikes.TryMatch(Player, soulId, identity, index, token, out var projectile, out var source, out var target)) return;
        int before = Hits;
        RecordPrimary(projectile, source, target);
        if (Hits > before) strikes.Consume(token);
    }

    public override void OnHurt(Player.HurtInfo info)
    {
        if (Client || info.Damage <= 0 || !Active || !Advance()) return;
        if (++hurts > HurtLimit) End(SoulSurvivalOutcome.HurtLimit);
        else Broadcast();
    }

    public override void UpdateDead()
    {
        if (!Client && Active) End(SoulSurvivalOutcome.Dead);
    }

    private bool Advance()
    {
        if (Player.dead || !Player.active)
        {
            End(SoulSurvivalOutcome.Dead);
            return false;
        }
        if (Player.HeldItem.ModItem is not SoulItem { Attached: true, Awakened: true } soul || soul.SoulId != soulId)
        {
            End(SoulSurvivalOutcome.HeldChanged);
            return false;
        }
        if (Vector2.DistanceSquared(Player.Center, origin) > Radius * Radius)
        {
            End(SoulSurvivalOutcome.Away);
            return false;
        }

        uint elapsed = Main.GameUpdateCount - (uint)started;
        while (elapsed >= (ulong)((round + 1) * RoundFrames))
        {
            if (targets.Count < TargetsRequired)
            {
                End(SoulSurvivalOutcome.MissedTargets);
                return false;
            }
            if (++round >= Rounds)
            {
                if (Main.netMode == NetmodeID.SinglePlayer) RecordClear(hurts);
                End(SoulSurvivalOutcome.Cleared);
                return false;
            }
            targets.Clear();
            strikes.Clear();
        }
        return true;
    }

    private void RecordClear(int count)
    {
        if (Clears < int.MaxValue) Clears++;
        if (BestHurtCount < 0 || count < BestHurtCount) BestHurtCount = count;
    }

    private void Broadcast(SoulSurvivalOutcome outcome = SoulSurvivalOutcome.None)
    {
        if (Main.netMode == NetmodeID.Server)
            SoulTrialNetwork.SendSnapshot(Player.whoAmI, new(attempt, Math.Min(Round, Rounds), Hits, HurtCount,
                outcome == SoulSurvivalOutcome.None ? FramesLeft : 0, origin, outcome));
    }

    internal void ReceiveSnapshot(SoulSurvivalSnapshot snapshot)
    {
        if (!Client || Player.whoAmI != Main.myPlayer || snapshot.Attempt < remote.Attempt) return;
        if (snapshot.Outcome != SoulSurvivalOutcome.Unavailable && snapshot.Attempt <= latestFinished) return;
        if (snapshot.Outcome == SoulSurvivalOutcome.Unavailable && remote.Active) return;
        remote = snapshot;
        remoteReceived = Main.GameUpdateCount;
        if (snapshot.Active) { LastOutcome = ""; return; }
        if (snapshot.Outcome != SoulSurvivalOutcome.Unavailable) latestFinished = snapshot.Attempt;
        if (snapshot.Outcome == SoulSurvivalOutcome.Cleared) RecordClear(snapshot.Hurts);
        ShowOutcome(snapshot.Outcome, snapshot.Round, snapshot.Hits, snapshot.Hurts);
    }

    private void End(SoulSurvivalOutcome outcome)
    {
        Broadcast(outcome);
        ShowOutcome(outcome, Round, Hits, HurtCount);
        ClearRuntime();
    }

    private void ShowOutcome(SoulSurvivalOutcome outcome, int completedRound, int hitCount, int hurtCount)
    {
        string message = outcome switch
        {
            SoulSurvivalOutcome.Cancelled => "已退出生存试炼。",
            SoulSurvivalOutcome.Dead => "角色死亡，生存试炼失败。",
            SoulSurvivalOutcome.HurtLimit => "受伤次数超出上限。可调整配阵后重试。",
            SoulSurvivalOutcome.HeldChanged => "已切换持用物，生存试炼失败。",
            SoulSurvivalOutcome.Away => "已离开试炼范围，生存试炼失败。",
            SoulSurvivalOutcome.MissedTargets => $"第{completedRound}段只命中{hitCount}/{TargetsRequired}个目标。可在敌人较集中的地点重试。",
            SoulSurvivalOutcome.Cleared => $"通过生存试炼，本场受伤{hurtCount}次。称号「守域者」已可查阅。",
            _ => "服务器尚不能开启生存试炼。请继续持用同一枚已复生剑魂后重试。"
        };
        LastOutcome = message;
        if (!Main.dedServ && Player.whoAmI == Main.myPlayer) Main.NewText(message, new Color(242, 214, 149));
    }

    private void ClearRuntime()
    {
        soulId = null;
        targets.Clear();
        strikes.Clear();
    }

    public override void OnEnterWorld()
    {
        ClearRuntime();
        attempt = latestFinished = 0;
        round = hurts = 0;
        remote = default;
        requested = false;
        LastOutcome = "";
    }

    public override void PlayerDisconnect() => OnEnterWorld();

    public override void SaveData(TagCompound tag)
    {
        if (Clears <= 0) return;
        tag["survivalClears"] = Clears;
        tag["survivalBestHurt"] = BestHurtCount;
    }

    public override void LoadData(TagCompound tag)
    {
        Clears = Math.Max(0, tag.GetInt("survivalClears"));
        BestHurtCount = Clears > 0 && tag.ContainsKey("survivalBestHurt")
            ? Math.Clamp(tag.GetInt("survivalBestHurt"),0,HurtLimit) : -1;
    }
}
