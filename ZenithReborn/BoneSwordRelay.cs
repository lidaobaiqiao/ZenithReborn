using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 骨剑独立中继：action14 | 主攻identity(int) | 目标根槽(short) | netID(int) | 出生Token(long)。
// 帧没有伤害、持续时间或提供者字段；服务器只从真实主攻、当前寄宿和权威目标重新取得这些信息。
public static class BoneSwordRelay
{
    private const float MaxHitDistance = 180f;

    private static bool NearHitPose(Projectile projectile,NPC target)
    {
        if(Vector2.DistanceSquared(projectile.Center,target.Center)<=MaxHitDistance*MaxHitDistance)return true;
        // 实体剑的三个可见剑影也能真实命中；服务器容差沿相同的真实历史姿态，不能只围本体画圆。
        if(projectile.ModProjectile is SoulBlade blade)
            for(int echo=1;echo<SoulTrailUnits.Count;echo++)
                if(blade.TryGetEchoPose(echo,out var center,out _,out _)&&
                    Vector2.DistanceSquared(center,target.Center)<=MaxHitDistance*MaxHitDistance)return true;
        return false;
    }

    private static bool Source(Projectile projectile, out Player player, out SoulItem soul, out bool support)
    {
        player = null; soul = null; support = false;
        return projectile != null && projectile.active && projectile.damage > 0 &&
            SoulPrimaryCombat.IsPrimary(projectile) && !(SoulPrimaryCombat.IsThinbladeDisabled(projectile)||SoulPrimaryCombat.IsRetired(projectile)) &&
            projectile.GetGlobalProjectile<SoulSource>().TryResolve(projectile, out player, out soul) &&
            CavernSwordRules.Provides(soul, projectile.GetGlobalProjectile<SoulSource>().SourceWeapon, ItemID.BoneSword, out support);
    }

    private static bool Target(Projectile projectile, NPC target, out CavernSwordTarget state)
    {
        state = null;
        // 骨剑不控制分节敌人，故实际受控根必须就是这次真实命中的独立NPC。
        if (target == null || target.whoAmI < 0 || target.whoAmI >= Main.maxNPCs ||
            !ReferenceEquals(Main.npc[target.whoAmI], target) || !CavernSwordTarget.BoneEligible(target) ||
            !ReferenceEquals(WoodCombat.Root(target), target) ||
            !NearHitPose(projectile,target)) return false;
        state = target.GetGlobalNPC<CavernSwordTarget>();
        return state.CanApplyBone(target);
    }

    private static bool Reserve(Player player, SoulItem soul, bool support) =>
        player.GetModPlayer<SoulWeaponProcState>().Ready(soul, ItemID.BoneSword,
            support ? CavernSwordRules.BoneSupportCooldown : CavernSwordRules.BoneOwnCooldown, Main.GameUpdateCount);

    // 仅由本机首次主攻协调器调用；协调器已消费本机SoulPrimaryHitBudget，此处不能再Take一次。
    public static void Trigger(Projectile projectile, NPC target)
    {
        if (Main.netMode == NetmodeID.Server || !Source(projectile, out var player, out var soul, out bool support) ||
            projectile.owner != Main.myPlayer || !Target(projectile, target, out var state)) return;
        // 未收到权威出生令牌的客户端不发请求；所有合法性和抗控判断完成后才预留提供者冷却。
        if (!Reserve(player, soul, support)) return;
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            state.ApplyBone(target, support ? CavernSwordRules.BoneSupportFrames : CavernSwordRules.BoneOwnFrames);
            return;
        }
        var packet = ModContent.GetInstance<ZenithReborn>().GetPacket();
        packet.Write((byte)14);
        packet.Write(projectile.identity);
        packet.Write((short)target.whoAmI);
        packet.Write(target.netID);
        packet.Write(state.Token);
        packet.Send();
    }

    public static void Receive(BinaryReader reader, int who)
    {
        int identity = reader.ReadInt32();
        int index = reader.ReadInt16();
        int netId = reader.ReadInt32();
        long token = reader.ReadInt64();
        if (Main.netMode != NetmodeID.Server || who < 0 || who >= Main.maxPlayers ||
            index < 0 || index >= Main.maxNPCs || token <= 0) return;
        var projectile = Main.projectile.FirstOrDefault(p => p.active && p.owner == who && p.identity == identity && SoulPrimaryCombat.IsPrimary(p));
        if (!Source(projectile, out var player, out var soul, out bool support) || player.whoAmI != who ||
            !ReferenceEquals(player, Main.player[who])) return;
        var target = Main.npc[index];
        if (target.netID != netId || !Target(projectile, target, out var state) || state.Token != token) return;
        // 全部真实来源/目标校验后才碰预算；先挡同主攻重放，避免其在冷却结束后再次占用提供者门。
        if (!projectile.GetGlobalProjectile<SoulPrimaryHitBudget>().Take() || !Reserve(player, soul, support)) return;
        state.ApplyBone(target, support ? CavernSwordRules.BoneSupportFrames : CavernSwordRules.BoneOwnFrames);
    }
}
