using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

public readonly record struct SoulCombatReviewSlot(int Slot, int Weapon, int Prefix, int Damage, bool Support);
public readonly record struct SoulCombatReviewLine(int Slot, int Weapon, long Primary, long Derived, int Hits);
public enum SoulCombatReviewPhase { Waiting, Recording, Completed, Interrupted }
public readonly record struct SoulCombatReviewProgress(SoulCombatReviewPhase Phase, int FramesLeft, string Message);
public sealed record SoulCombatReviewResult(string SoulId, IReadOnlyList<SoulCombatReviewSlot> Build,
    IReadOnlyList<SoulCombatReviewLine> Lines, IReadOnlyList<int> TargetTypes, int HitSeconds)
{
    public long PrimaryDamage => Lines.Sum(line => line.Primary);
    public long DerivedDamage => Lines.Sum(line => line.Derived);
    public long TotalDamage => PrimaryDamage + DerivedDamage;
    public double DamagePerSecond => (double)TotalDamage / SoulCombatReview.DurationSeconds;
}

// 实战记录仅在玩家自己的客户端采样。计数来自引擎命中回调，不参与伤害、物品和网络结算。
public sealed class SoulCombatReview : ModPlayer
{
    public const int DurationSeconds = 20;
    public const int DurationFrames = DurationSeconds * 60;
    private const int WaitingFrames = 45 * 60;
    private const int NoticeFrames = 4 * 60;
    private const int ResultCapacity = 16;
    private sealed class Run(string soulId, SoulCombatReviewSlot[] build, ulong created)
    {
        public readonly string SoulId = soulId;
        public readonly SoulCombatReviewSlot[] Build = build;
        public readonly ulong Created = created;
        public ulong? FirstHit;
        public uint HitSecondMask;
        public readonly Dictionary<int,SoulCombatReviewLine> Lines = [];
        public readonly HashSet<int> TargetTypes = [];
    }

    private Run current;
    private readonly List<SoulCombatReviewResult> results = [];
    private string outcomeSoul = "";
    private string outcome = "";
    private ulong outcomeAt;
    private bool completed;

    private bool Local => Main.netMode != NetmodeID.Server && Main.myPlayer == Player.whoAmI;
    private SoulItem Held => Player.active && !Player.dead && Player.HeldItem.ModItem is SoulItem { Attached: true } soul ? soul : null;

    public bool Begin(SoulItem soul)
    {
        if (!Local || current != null || soul == null || !ReferenceEquals(Held, soul) || !soul.Active.Any()) return false;
        current = new(soul.SoulId, Capture(soul), Main.GameUpdateCount);
        SetOutcome(soul.SoulId, "已开始等待首次有效弹体命中。");
        return true;
    }

    public bool IsRunning(SoulItem soul) => current?.SoulId == soul.SoulId;
    public IReadOnlyList<SoulCombatReviewResult> Recent(SoulItem soul) => results.Where(r => r.SoulId == soul.SoulId).Take(2).ToArray();
    public SoulCombatReviewProgress? Progress
    {
        get
        {
            if (!Local) return null;
            ulong now = Main.GameUpdateCount;
            if (current?.FirstHit is ulong first)
                return new(SoulCombatReviewPhase.Recording, FramesUntil(first, DurationFrames, now), "");
            if (current != null)
                return new(SoulCombatReviewPhase.Waiting, FramesUntil(current.Created, WaitingFrames, now), "");
            if (outcomeSoul.Length == 0 || now - outcomeAt >= NoticeFrames) return null;
            return new(completed ? SoulCombatReviewPhase.Completed : SoulCombatReviewPhase.Interrupted, 0, outcome);
        }
    }

    public string Status(SoulItem soul)
    {
        if (IsRunning(soul))
        {
            if (current.FirstHit is not ulong start) return "等待首次有效弹体命中。";
            return $"记录中 · 剩余 {FramesUntil(start, DurationFrames, Main.GameUpdateCount) / 60d:0.0} 秒";
        }
        return outcomeSoul == soul.SoulId ? outcome : "可以开始新记录。";
    }

    public void Cancel(SoulItem soul)
    {
        if (IsRunning(soul)) Discard("已取消本次记录。");
    }

    public override void PostUpdate()
    {
        if (Local && current != null) Advance(Main.GameUpdateCount, true);
    }

    public override void UpdateDead()
    {
        if (current != null) Discard("角色死亡，本次记录已结束。");
    }

    public override void OnEnterWorld()
    {
        current = null;
        results.Clear();
        SetOutcome("", "");
    }

    internal void Record(Projectile projectile, SoulSource source, NPC target, int damageDone)
    {
        var run = current;
        if (!Local || run == null || run.SoulId != source.SoulId || damageDone <= 0 ||
            projectile.owner != Player.whoAmI || !HardOrePlayer.ValidTarget(target,false) ||
            target.SpawnedFromStatue || WoodCombat.Root(target).SpawnedFromStatue ||
            SoulPrimaryCombat.IsThinbladeDisabled(projectile) || SoulPrimaryCombat.IsRetired(projectile)) return;
        ulong now = Main.GameUpdateCount;
        if (!Advance(now, false) || !source.TryResolve(projectile, out _, out var soul)) return;
        if (!run.FirstHit.HasValue && !run.Build.SequenceEqual(Capture(soul)))
        {
            Discard("配阵发生变动，本次记录已结束。");
            return;
        }
        // 只接受开始时的真实主槽。支援造成的附属伤害仍归实际出手的主剑。
        if (!run.Build.Any(slot => !slot.Support && slot.Slot == source.HostSlot && slot.Weapon == source.SourceWeapon)) return;
        run.FirstHit ??= now;
        run.HitSecondMask |= 1u << (int)((now - run.FirstHit.Value) / 60);
        run.TargetTypes.Add(WoodCombat.Root(target).type);
        if (!run.Lines.TryGetValue(source.HostSlot, out var line)) line = new(source.HostSlot, source.SourceWeapon, 0, 0, 0);
        run.Lines[source.HostSlot] = SoulPrimaryCombat.IsPrimary(projectile)
            ? line with { Primary = line.Primary + damageDone, Hits = line.Hits + 1 }
            : line with { Derived = line.Derived + damageDone, Hits = line.Hits + 1 };
    }

    private bool Advance(ulong now, bool checkBuild)
    {
        var run = current;
        var soul = Held;
        if (soul?.SoulId != run.SoulId)
        {
            Discard("已切换持用物品，本次记录已结束。");
            return false;
        }
        bool finished = run.FirstHit is ulong start && now - start >= DurationFrames;
        if ((finished || checkBuild && now % 15 == 0) && !run.Build.SequenceEqual(Capture(soul)))
        {
            Discard("配阵发生变动，本次记录已结束。");
            return false;
        }
        if (finished)
        {
            results.Insert(0,new(run.SoulId, Array.AsReadOnly(run.Build),
                Array.AsReadOnly(run.Lines.Values.OrderBy(line => line.Slot).ToArray()), Array.AsReadOnly(run.TargetTypes.Order().ToArray()),
                System.Numerics.BitOperations.PopCount(run.HitSecondMask)));
            if (results.Count > ResultCapacity) results.RemoveAt(results.Count - 1);
            Discard("本次20秒记录已完成。", success: true);
            return false;
        }
        if (run.FirstHit == null && now - run.Created >= WaitingFrames)
        {
            Discard("等待命中超时，请重新开始记录。");
            return false;
        }
        return true;
    }

    private static SoulCombatReviewSlot[] Capture(SoulItem soul)
    {
        var mains = new HashSet<Item>(soul.Active, ReferenceEqualityComparer.Instance);
        var support = new HashSet<Item>(soul.Supports, ReferenceEqualityComparer.Instance);
        var slots = new List<SoulCombatReviewSlot>();
        foreach (int slot in soul.VisibleSlotIds)
        {
            var item = soul.ItemAt(slot);
            bool isSupport = support.Contains(item);
            if (isSupport || mains.Contains(item)) slots.Add(new(slot,item.type,item.prefix,item.damage,isSupport));
        }
        return slots.ToArray();
    }

    private static int FramesUntil(ulong start, int duration, ulong now) => duration - (int)Math.Min((ulong)duration, now - start);

    private void SetOutcome(string soul, string message, bool success = false)
    {
        outcomeSoul = soul;
        outcome = message;
        outcomeAt = Main.GameUpdateCount;
        completed = success;
    }

    private void Discard(string message, bool success = false) { SetOutcome(current.SoulId, message, success); current = null; }
}
