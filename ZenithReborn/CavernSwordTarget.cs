using System;
using System.IO;
using System.Threading;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 洞穴剑的目标侧身份与短控；出生令牌由服务器生成，骨剑抗控在目标上跨玩家共享。
public class CavernSwordTarget : GlobalNPC
{
    private static long tokenSequence;
    public override bool InstancePerEntity => true;
    public long Token { get; private set; }
    public int BoneLeft { get; private set; }
    public int BoneResistanceLeft { get; private set; }

    public override void OnSpawn(NPC npc, IEntitySource source)
    {
        BoneLeft = BoneResistanceLeft = 0;
        Token = Main.netMode == NetmodeID.MultiplayerClient ? 0 : Interlocked.Increment(ref tokenSequence);
        if (Main.netMode == NetmodeID.Server) npc.netUpdate = true;
    }

    // 不控制Boss、分节敌人、免击退敌人或悬浮/穿墙AI；只限制地面敌人的水平运动。
    public static bool BoneEligible(NPC npc) => npc != null && npc.active && npc.life > 0 &&
        HardOrePlayer.ValidTarget(npc) && !npc.boss && npc.knockBackResist > 0 &&
        npc.realLife < 0 && !npc.noGravity && !npc.noTileCollide;

    public bool CanApplyBone(NPC npc) => Token > 0 && BoneEligible(npc) && BoneResistanceLeft == 0;

    public bool ApplyBone(NPC npc, int frames)
    {
        // 观测端只能读取服务器的倒计时，不能由本地命中或外部调用授予控制。
        if (Main.netMode == NetmodeID.MultiplayerClient || !CanApplyBone(npc)) return false;
        int duration = Math.Clamp(frames, 0, CavernSwordRules.BoneOwnFrames);
        if (duration == 0) return false;
        BoneLeft = duration;
        BoneResistanceLeft = CavernSwordRules.BoneResistanceFrames;
        npc.velocity.X = 0;
        npc.netUpdate = true;
        // 常规NPC同步受netSpam节流，短于其延迟的6/12帧控制可能整段丢失。
        // 每次权威授控仅立即广播一次，不修改节流阈值或清写计数；150帧抗控限制事件频率。
        if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.SyncNPC, number: npc.whoAmI);
        return true;
    }

    public override void PostAI(NPC npc)
    {
        bool authority = Main.netMode != NetmodeID.MultiplayerClient;
        if (BoneLeft > 0)
        {
            // 客户端仅重放已收到的权威断步；不会自行授控或发送控制状态。
            if (BoneEligible(npc)) npc.velocity.X = 0;
            else if (authority) BoneLeft = 0;
            if (BoneLeft > 0) BoneLeft--;
            if (authority && BoneLeft == 0) npc.netUpdate = true;
        }
        if (BoneResistanceLeft > 0)
        {
            BoneResistanceLeft--;
            if (authority && BoneResistanceLeft == 0) npc.netUpdate = true;
        }
    }

    public override void SendExtraAI(NPC npc, BitWriter bitWriter, BinaryWriter writer)
    {
        writer.Write(Token);
        writer.Write((short)BoneLeft);
        writer.Write((short)BoneResistanceLeft);
    }

    public override void ReceiveExtraAI(NPC npc, BitReader bitReader, BinaryReader reader)
    {
        long token = reader.ReadInt64();
        int left = reader.ReadInt16(), resistance = reader.ReadInt16();
        // 对称消费全部字段，但服务器和单机不会被网络输入覆盖权威出生身份或控制状态。
        if (Main.netMode != NetmodeID.MultiplayerClient) return;
        Token = token > 0 ? token : 0;
        BoneResistanceLeft = Token == 0 ? 0 : Math.Clamp(resistance, 0, CavernSwordRules.BoneResistanceFrames);
        BoneLeft = Token == 0 ? 0 : Math.Min(Math.Clamp(left, 0, CavernSwordRules.BoneOwnFrames), BoneResistanceLeft);
    }
}
