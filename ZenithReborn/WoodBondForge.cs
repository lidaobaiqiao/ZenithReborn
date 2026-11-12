using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 锻根共生 · 锻芽（组合 A 机制，V2）。
// 派发入口：SoulBlade.OnHitNPC → WoodBondCore.ActiveForge 已确认激活后，
// 以铜阔剑（ItemID.CopperBroadsword）或铁阔剑（ItemID.IronBroadsword）来源主剑影调用本方法。
// 机制规格（V2）：
//  - 触发条件：主剑影命中带盐蚀标记（SaltCorrosion，棕榈木效果，WoodCombat 贡献通道 index 2）的目标时 +1 层锻芽；
//  - 数值：锻芽上限 3 层、每层持续 180 帧；满 3 层立即消耗全部层数并补斩 30%×D
//    （D 为 WoodBondHit.D 本次命中实际伤害快照），仅命中 1 个目标（当前命中对象）；
//  - 冷却：补斩后同目标 90 帧内不得再积层；
//  - 限制：补斩走 NPC.StrikeNPC 直伤路径，不发射 SoulBlade 或派生弹幕，
//    不会再触发任何按主命中计数的机制，也不重新施加状态；盐蚀状态读取经 WoodCombat.HasSalt。
// 多人执行模型：主剑影碰撞只在拥有者客户端发生，故客户端只做条件探测并把命中上报服务端
// （WoodBondRelay，action 12），由服务端用自身 SoulItem 状态重新校验后执行；客户端绝不本地结算。
internal static class WoodBondForge
{
    // 规格常量：上限3层、每层180帧、补斩30%×D、同目标90帧触发冷却。
    private const int MaxLayers = 3, LayerFrames = 180, CooldownFrames = 90;
    private const float StrikeRatio = 0.30f;

    // 锻芽层数：目标侧状态（参考 HardOrePlayer.marks 键形），键＝(玩家, 剑魂, 目标根NPC的HardOreTarget.Id)。
    // 每层独立记录到期帧（180帧内未续层即过期清零）；补斩后记 CooldownUntil，冷却期内命中不积层。
    // 目标重生时 HardOreTarget.Id 为新序列号，天然不串档；条目在每次执行时惰性清理（Prune）。
    // 冷却语义：层数与冷却**只记在执行侧**——单人＝本进程，多人＝服务端字典；客户端不写任何层数/冷却，
    // 因此不存在"两端各记一份把 90 帧冷却翻倍"的问题。
    // 不用 WoodPlayer.Ready 做冷却：Ready 每次成功都会重置窗口，会把积层节流成 90 帧/层，故与层数统一存目标侧。
    private sealed class SproutState
    {
        public int Npc;                       // 目标根NPC 的 Main.npc 索引：用于死亡/换实体时整条清理
        public readonly List<ulong> Expires = [];
        public ulong CooldownUntil;
    }
    private static readonly Dictionary<(int Player, string Soul, long Target), SproutState> sprouts = [];

    public static void OnPrimaryHit(WoodBondHit hit, int identity)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient)
        {
            // 多人：本函数只在弹幕拥有者客户端跑一次；仅探测条件并上报，打击交给服务端（避免双结算）。
            if (hit.Player.whoAmI != Main.myPlayer || !CanTrigger(hit)) return;
            WoodBondRelay.Send(WoodBondRelay.KindForge, hit, identity);
            return;
        }
        // 服务端：唯一执行入口是 WoodBondRelay.Receive（中继包），本地命中不结算，避免与客户端上报重复打击。
        if (Main.netMode == NetmodeID.Server) return;
        // 单人：直接本地执行。
        Execute(hit);
    }

    // 客户端条件探测：组合激活＋本剑魂盐蚀仍在（客户端贡献表由 SendExtraAI 同步，仅用于决定是否上报）。
    private static bool CanTrigger(WoodBondHit hit) =>
        WoodBondCore.ActiveForge(hit.Soul) &&
        WoodCombat.HasSalt(hit.Target, hit.Player.whoAmI, hit.Soul.SoulId);

    // 权威执行：单人本地与服务端中继共用同一入口，条件在此重新校验（服务端用自身 SoulItem/贡献表状态）。
    public static void Execute(WoodBondHit hit)
    {
        if (!WoodBondCore.ActiveForge(hit.Soul)) return;
        // 触发条件：命中目标带本剑魂盐蚀（贡献表 index 2 通道持续中）。
        if (!WoodCombat.HasSalt(hit.Target, hit.Player.whoAmI, hit.Soul.SoulId)) return;
        ulong now = Main.GameUpdateCount;
        Prune(now);
        var root = WoodCombat.Root(hit.Target);
        var key = (hit.Player.whoAmI, hit.Soul.SoulId, root.GetGlobalNPC<HardOreTarget>().Id);
        if (!sprouts.TryGetValue(key, out var state)) sprouts[key] = state = new();
        // 记录根NPC索引供 Prune 存活判定（key 里只有 Id，无法反查索引）。
        state.Npc = root.whoAmI;
        // 触发冷却：补斩后 90 帧内同目标不得再积层。
        if (now < state.CooldownUntil) return;
        // 过期层清零（每层独立 180 帧），随后本次命中 +1 层。
        state.Expires.RemoveAll(e => e <= now);
        state.Expires.Add(now + LayerFrames);
        if (state.Expires.Count < MaxLayers) return;
        // 满3层：立即消耗全部层数，对当前目标补斩 30%×D；
        // 伤害取整沿用项目直伤惯例（BlessingStrike 同式 Max(1,(int)(D×factor))）；
        // StrikeNPC 走 HitInfo 重载（无参构造已默认不暴击/零击退/零方向，与旧三参调用语义一致）。
        state.Expires.Clear();
        state.CooldownUntil = now + CooldownFrames;
        hit.Strike(hit.Target,Math.Max(1,(int)(hit.D*StrikeRatio)));
        // StrikeNPC 为直伤：不进 SoulBlade 命中管道、不触发按主命中计数的机制，杜绝递归。
    }

    // 惰性清理：目标死亡/不存在/索引被新 NPC 复用（Id 不符）即整条移除；
    // 存活但层数已空且冷却结束的条目一并回收，避免长局内存泄漏。
    private static void Prune(ulong now)
    {
        foreach (var pair in sprouts.ToArray())
        {
            SproutState state = pair.Value;
            bool playerAlive = pair.Key.Player >= 0 && pair.Key.Player < Main.maxPlayers && Main.player[pair.Key.Player].active;
            // 目标存活判定按根NPC：蠕虫节段死亡但本体仍在时保留层数，本体灭失或索引被复用（Id 不符）才移除。
            bool targetAlive = false;
            if (state.Npc >= 0 && state.Npc < Main.maxNPCs)
            {
                NPC root = WoodCombat.Root(Main.npc[state.Npc]);
                targetAlive = root.active && root.GetGlobalNPC<HardOreTarget>().Id == pair.Key.Target;
            }
            if (!playerAlive || !targetAlive || (state.Expires.Count == 0 && now >= state.CooldownUntil))
                sprouts.Remove(pair.Key);
        }
    }
}
