using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// A/B/C 三个复合羁绊共用的中继协议（ModPacket action 12）——新增独立帧，不改动 WoodCombat 的 action 3 布局。
// 帧格式：kind(byte) | 目标 whoAmI(short) | 目标 netID(int) | 来源武器 type(int) | HostSlot(short) | identity(int) | SoulId(string)
// 方向：拥有者客户端 → 服务端（单机不走本协议）。
// 帧不再携带客户端自报伤害 D，改带本次命中主剑影弹幕的 identity；服务端按 identity 在 Main.projectile
// 定位真实 SoulBlade，以 projectile.damage 覆盖结算值，找不到/不匹配即丢弃（防 D 伪造）。收发两端字段必须对称。
// 服务端校验：发包者在位且存活、目标索引/实体/类型一致、距离合理、剑魂仍寄宿、来源武器与 kind 匹配、
// 按 (owner=who, identity, active, SoulBlade) 定位弹幕；随后各 Execute 再用服务端自己的状态重判条件。
internal static class WoodBondRelay
{
    public const byte KindForge = 0, KindRot = 1, KindEmber = 2;
    // 距离上限：主剑影由玩家发射并持有，正常命中不会离玩家太远（牵引半径见 SoulSource.LeashRadius）；
    // 4000 像素（250 格）留足飞行余量，同时挡掉伪造的远处目标。
    private const float MaxRelayDistance = 4000f;

    public static void Send(byte kind, WoodBondHit hit, int identity)
    {
        var packet = ModContent.GetInstance<ZenithReborn>().GetPacket();
        packet.Write((byte)12);
        packet.Write(kind);
        packet.Write((short)hit.Target.whoAmI);
        packet.Write(hit.Target.netID);
        packet.Write(hit.SourceWeapon);
        packet.Write((short)hit.HostSlot);
        packet.Write(identity);
        packet.Write(hit.Soul.SoulId);
        packet.Send();
    }

    public static void Receive(BinaryReader reader, int who)
    {
        byte kind = reader.ReadByte();
        short index = reader.ReadInt16();
        int netId = reader.ReadInt32();
        int weapon = reader.ReadInt32();
        short hostSlot = reader.ReadInt16();
        int identity = reader.ReadInt32();
        string soulId = reader.ReadString();
        if (Main.netMode != NetmodeID.Server || who < 0 || who >= Main.maxPlayers) return;
        if (index < 0 || index >= Main.maxNPCs || soulId.Length > 64) return;
        Player player = Main.player[who];
        NPC npc = Main.npc[index];
        if (!player.active || player.dead || !npc.active || npc.netID != netId || !WoodCombat.Eligible(npc)) return;
        if (Vector2.Distance(player.Center, npc.Center) > MaxRelayDistance) return;
        if (!WeaponMatches(kind, weapon)) return;
        SoulItem soul = WoodCombat.FindSoul(player, soulId);
        if (soul == null) return;
        // 按 identity + owner + active 定位真实主剑影（照 WoodCombat.ReceiveHit 的 action 3 写法）。
        // 伪造包没有对应弹幕，或 identity/owner/类型不匹配，FirstOrDefault 返回 null 即 early return 丢弃。
        Projectile blade = Main.projectile.FirstOrDefault(p => p.active && p.owner == who && p.identity == identity && SoulPrimaryCombat.IsPrimary(p));
        if (blade == null || (SoulPrimaryCombat.IsThinbladeDisabled(blade)||SoulPrimaryCombat.IsRetired(blade))) return;
        // 中继帧不能把另一把主剑或另一枚剑魂的真实弹幕借来触发羁绊。
        var source=blade.GetGlobalProjectile<SoulSource>();
        if(source.SoulId!=soulId||source.SourceWeapon!=weapon||source.HostSlot!=hostSlot||
            !source.TryResolve(blade,out var owner,out var resolved)||!ReferenceEquals(owner,player)||!ReferenceEquals(resolved,soul))return;
        // 结算值一律用服务端真实弹幕伤害覆盖；客户端上报帧里不再有 D，无法自报数值。
        // 主攻序号同样取已核对的真实来源，不把任意后槽伪装成第一把。
        var hit = new WoodBondHit(player, soul, weapon, hostSlot, source.PrimaryOrdinal, npc, blade.damage, true);
        switch (kind)
        {
            case KindForge: WoodBondForge.Execute(hit); break;
            case KindRot: WoodBondRot.Execute(hit); break;
            case KindEmber: WoodBondEmber.Execute(hit); break;
        }
    }

    // 来源武器→机制映射与 SoulBlade.OnHitNPC 的派发条件一致，防止客户端把别的武器命中塞进某个机制。
    private static bool WeaponMatches(byte kind, int weapon) => kind switch
    {
        KindForge => weapon is ItemID.CopperBroadsword or ItemID.IronBroadsword,
        KindRot => weapon is ItemID.LightsBane or ItemID.NightsEdge,
        KindEmber => weapon == ItemID.FieryGreatsword,
        _ => false
    };
}
