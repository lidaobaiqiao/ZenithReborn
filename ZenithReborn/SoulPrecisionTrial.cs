using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

public sealed class SoulPrecisionTrial : ModPlayer
{
    public const int Steps = 6;
    public const int MissLimit = 2;
    public const int Radius = 20 * 16;
    private const int OpeningFrames = 5 * 60;
    private const int ClosingFrames = 4 * 60;
    internal const int MaxTime = 3 * OpeningFrames + 3 * ClosingFrames;
    internal static int FramesFor(int step) => step <= 3 ? OpeningFrames : ClosingFrames;
    private static readonly Vector2[] Offsets = [new(-188, -12), new(0, -140), new(188, -12)];
    private readonly List<SoulPrecisionTarget> targets = [];
    private string soulId;
    private string requestedSoulId;
    private Vector2 origin;
    private uint started;
    private uint stepStarted;
    private int focused;
    private int step, misses;
    private static long nextAttempt;
    private long attempt, latestFinished;
    private bool requested;
    private uint lastRequest, remoteReceived;
    private SoulPrecisionSnapshot remote;
    private readonly SoulTrialStrikeLedger strikes = new();

    private bool Client => Main.netMode == NetmodeID.MultiplayerClient;
    public bool Active => Client ? remote.Active : soulId != null;
    internal long Attempt => Client ? remote.Attempt : attempt;
    public int Step => Client ? remote.Step : step;
    public int Misses => Client ? remote.Misses : misses;
    public int TargetNumber => Client ? remote.Target : focused + 1;
    public int Clears { get; private set; }
    public int BestMisses { get; private set; } = -1;
    public int BestFrames { get; private set; }
    public string LastOutcome { get; private set; } = "";
    private Vector2 Origin => Client ? remote.Origin : origin;
    public float DistanceFromCenter => Vector2.Distance(Player.Center, Origin);
    private uint StepElapsed => Main.GameUpdateCount - stepStarted;
    private int FramesLeft => Client ? remote.Frames - (int)Math.Min((uint)remote.Frames, Main.GameUpdateCount - remoteReceived) :
        (int)Math.Max(0, FramesFor(Step) - (double)StepElapsed);
    public int SecondsLeft => Active ? (FramesLeft + 59) / 60 : 0;

    public bool CanBegin(SoulItem soul) => SoulTrialAccess.CanStart(Player, soul, multiplayer: true);

    public bool Begin(SoulItem soul)
    {
        if (!CanBegin(soul)) return false;
        if (Client)
        {
            if (!SoulTrialNetwork.RequestStart(soul, SoulTrialMode.Precision)) return false;
            requestedSoulId = soul.SoulId;
            return true;
        }
        origin = Player.Center;
        if (Offsets.Any(offset => !SoulTrialArena.IsOpen(origin, origin + offset, SoulPrecisionTarget.Size, SoulPrecisionTarget.Size)) ||
            Main.npc.Take(Main.maxNPCs).Count(npc => !npc.active) < Offsets.Length)
        {
            Notify(SoulPrecisionOutcome.ArenaBlocked, 1, 0);
            if (Main.netMode == NetmodeID.Server) SendDenial(SoulPrecisionOutcome.ArenaBlocked);
            return false;
        }

        soulId = soul.SoulId;
        attempt = System.Threading.Interlocked.Increment(ref nextAttempt);
        started = Main.GameUpdateCount;
        step = 1;
        misses = 0;
        LastOutcome = "";
        for (int i = 0; i < Offsets.Length; i++)
        {
            Vector2 point = origin + Offsets[i];
            int index = NPC.NewNPC(Player.GetSource_Misc("ZenithPrecisionTrial"), (int)point.X, (int)point.Y,
                ModContent.NPCType<SoulPrecisionTarget>(), ai0: Player.whoAmI, ai1: i);
            if (index >= Main.maxNPCs || Main.npc[index].ModNPC is not SoulPrecisionTarget target)
            {
                End(SoulPrecisionOutcome.ArenaBlocked);
                return false;
            }
            target.Assign(Attempt);
            targets.Add(target);
            if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.SyncNPC, number: index);
        }
        Focus(Main.rand.Next(targets.Count));
        return true;
    }

    private void Focus(int index)
    {
        focused = index;
        stepStarted = Main.GameUpdateCount;
        strikes.Clear();
        Broadcast();
    }

    internal void RequestBegin(Guid id)
    {
        uint now = Main.GameUpdateCount;
        if (requested && now - lastRequest < 20) return;
        requested = true;
        lastRequest = now;
        if (Active) { Broadcast(); return; }
        if (Player.HeldItem.ModItem is SoulItem soul && Guid.TryParseExact(soul.SoulId, "N", out var held) && held == id && CanBegin(soul)) Begin(soul);
        else SendDenial(SoulPrecisionOutcome.Unavailable);
    }

    internal bool Contains(SoulPrecisionTarget target) => Active && target.Attempt == Attempt && target.Owner == Player.whoAmI &&
        (Client ? Player.whoAmI == Main.myPlayer : targets.Contains(target));
    internal bool IsFocused(SoulPrecisionTarget target) => Contains(target) && target.Number == TargetNumber;

    internal SoulPrecisionTarget TargetAt(Vector2 aim)
    {
        if (!Active) return null;
        foreach (NPC npc in Main.ActiveNPCs)
            if (npc.ModNPC is SoulPrecisionTarget target && Contains(target) && IsAimedAt(target, aim)) return target;
        return null;
    }

    private static bool IsAimedAt(SoulPrecisionTarget target, Vector2 aim) => Vector2.DistanceSquared(aim, target.NPC.Center) <= 56 * 56;

    internal bool CanBind(long id, int number, int slot, Vector2 aim) => id == Attempt && number == Step && slot >= 0 && slot < Main.maxNPCs &&
        Main.npc[slot].ModNPC is SoulPrecisionTarget target && target.IsPresent && CanFight(target) && IsAimedAt(target, aim);

    internal bool CanFight(SoulPrecisionTarget target) => Contains(target) && FramesLeft > 0 && Player.active && !Player.dead && InBounds() && HoldingOriginSoul();

    internal bool Accepts(SoulPrecisionTarget target, Projectile projectile)
    {
        if (!target.IsPresent || !CanFight(target) || projectile.owner != Player.whoAmI ||
            !SoulPrimaryCombat.IsPrimary(projectile) || SoulPrimaryCombat.IsRetired(projectile) || SoulPrimaryCombat.IsThinbladeDisabled(projectile)) return false;
        var shot = projectile.GetGlobalProjectile<SoulPrecisionShot>();
        if (!shot.Matches(Attempt, Step, target.NPC.whoAmI)) return false;
        return projectile.GetGlobalProjectile<SoulSource>().TryResolve(projectile, out _, out _);
    }

    internal void Hit(SoulPrecisionTarget target, Projectile projectile)
    {
        if (!Accepts(target, projectile)) return;
        // 一个主攻实体只作一次有效选择，既不重复扣错，也不跨步骤续分。
        projectile.GetGlobalProjectile<SoulPrecisionShot>().Consume();
        if (Client)
        {
            SoulTrialNetwork.ReportPrecisionHit(projectile, target.NPC, Attempt, Step);
            return;
        }
        if (!IsFocused(target))
        {
            if (++misses > MissLimit) End(SoulPrecisionOutcome.MissLimit);
            else Broadcast();
            return;
        }
        if (Step < Steps)
        {
            step++;
            Focus((focused + 1 + Main.rand.Next(targets.Count - 1)) % targets.Count);
            return;
        }
        int elapsed = (int)Math.Clamp(Main.GameUpdateCount - started, 1U, (uint)MaxTime);
        if (Main.netMode == NetmodeID.SinglePlayer) RecordClear(elapsed, Misses);
        End(SoulPrecisionOutcome.Cleared, elapsed);
    }

    internal void ObserveStrike(SoulPrecisionTarget target)
    {
        if (CanFight(target)) strikes.Observe(target.NPC);
    }

    internal void ReceiveHit(long id, int number, int identity, int index, long token)
    {
        if (Main.netMode != NetmodeID.Server || id != Attempt || number != Step || !Active ||
            !strikes.TryMatch(Player, soulId, identity, index, token, out var projectile, out _, out var npc) ||
            npc.ModNPC is not SoulPrecisionTarget target || !Accepts(target, projectile)) return;
        strikes.Consume(token);
        Hit(target, projectile);
    }

    private void RecordClear(int elapsed, int missCount)
    {
        if (Clears < int.MaxValue) Clears++;
        if (BestMisses < 0 || missCount < BestMisses || missCount == BestMisses && (BestFrames == 0 || elapsed < BestFrames))
        {
            BestMisses = missCount;
            BestFrames = elapsed;
        }
    }

    private bool HoldingOriginSoul() => Player.HeldItem.ModItem is SoulItem soul &&
        SoulTrialAccess.IsHolding(Player, soul) && soul.SoulId == (Client ? requestedSoulId : soulId);
    private bool InBounds() => Vector2.DistanceSquared(Player.Center, Origin) <= Radius * Radius;

    public override void PostUpdate()
    {
        if (Client || !Active) return;
        if (Player.dead || !Player.active) End(SoulPrecisionOutcome.Dead);
        else if (!HoldingOriginSoul()) End(SoulPrecisionOutcome.HeldChanged);
        else if (!InBounds()) End(SoulPrecisionOutcome.Away);
        else if (targets.Any(target => !target.IsPresent)) End(SoulPrecisionOutcome.MissingTarget);
        else if (FramesLeft == 0) End(SoulPrecisionOutcome.TimedOut);
        else if (Main.GameUpdateCount % 60 == 0) Broadcast();
    }

    public override void UpdateDead()
    {
        if (!Client && Active) End(SoulPrecisionOutcome.Dead);
    }

    public void Cancel()
    {
        if (!Active) return;
        if (Client) SoulTrialNetwork.RequestCancel(Attempt, SoulTrialMode.Precision);
        else End(SoulPrecisionOutcome.Cancelled);
    }

    private void SendDenial(SoulPrecisionOutcome outcome) => SoulTrialNetwork.SendPrecisionSnapshot(Player.whoAmI, new(0, 1, 1, 0, 0, 0, origin, outcome));

    private void Broadcast(SoulPrecisionOutcome outcome = SoulPrecisionOutcome.None, int score = 0)
    {
        if (Main.netMode == NetmodeID.Server)
            SoulTrialNetwork.SendPrecisionSnapshot(Player.whoAmI, new(Attempt, Step, TargetNumber, Misses,
                outcome == SoulPrecisionOutcome.None ? FramesLeft : 0, score, origin, outcome));
    }

    internal void ReceiveSnapshot(SoulPrecisionSnapshot snapshot)
    {
        if (!Client || Player.whoAmI != Main.myPlayer) return;
        if (snapshot.IsDenial)
        {
            if (!Active) Notify(snapshot.Outcome, 1, 0);
            return;
        }
        if (snapshot.Attempt < remote.Attempt || snapshot.Attempt <= latestFinished) return;
        remote = snapshot;
        remoteReceived = Main.GameUpdateCount;
        if (snapshot.Active) { LastOutcome = ""; return; }
        latestFinished = snapshot.Attempt;
        if (snapshot.Outcome == SoulPrecisionOutcome.Cleared) RecordClear(snapshot.Score, snapshot.Misses);
        Notify(snapshot.Outcome, snapshot.Step, snapshot.Misses);
    }

    private void End(SoulPrecisionOutcome outcome, int score = 0)
    {
        Broadcast(outcome, score);
        Notify(outcome, Step, Misses);
        ClearAttempt();
    }

    private void Notify(SoulPrecisionOutcome outcome, int number, int missCount)
    {
        LastOutcome = outcome switch
        {
            SoulPrecisionOutcome.ArenaBlocked => "无法布置三座试炼剑靶，请到开阔处重试。",
            SoulPrecisionOutcome.Cancelled => "已退出精确御剑。",
            SoulPrecisionOutcome.Dead => "角色死亡或离线，精确御剑结束。",
            SoulPrecisionOutcome.HeldChanged => "已切换持用物，精确御剑结束。",
            SoulPrecisionOutcome.Away => "已离开剑靶范围，精确御剑结束。",
            SoulPrecisionOutcome.MissingTarget => "有试炼剑靶已消失，请重新挑战。",
            SoulPrecisionOutcome.TimedOut => $"第{number}步超时，可重新挑战精确御剑。",
            SoulPrecisionOutcome.MissLimit => "误击超过上限，可重新挑战精确御剑。",
            SoulPrecisionOutcome.Cleared => $"通过精确御剑，误击{missCount}次。称号「定锋者」已可查阅。",
            _ => "服务器尚不能开启精确御剑，请持用同一枚已复生剑魂后重试。"
        };
        if (!Main.dedServ && Player.whoAmI == Main.myPlayer) Main.NewText(LastOutcome, new Color(242, 214, 149));
    }

    private void ClearAttempt()
    {
        soulId = null;
        foreach (var target in targets)
            if (target.IsPresent) target.Despawn();
        targets.Clear();
        strikes.Clear();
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

    public override void SaveData(TagCompound tag)
    {
        if (Clears <= 0) return;
        tag["precisionClears"] = Clears;
        tag["precisionMisses"] = BestMisses;
        tag["precisionFrames"] = BestFrames;
    }

    public override void LoadData(TagCompound tag)
    {
        Clears = Math.Max(0, tag.GetInt("precisionClears"));
        BestFrames = Clears > 0 ? Math.Clamp(tag.GetInt("precisionFrames"), 0, MaxTime) : 0;
        BestMisses = BestFrames > 0 ? Math.Clamp(tag.GetInt("precisionMisses"), 0, MissLimit) : -1;
    }
}
