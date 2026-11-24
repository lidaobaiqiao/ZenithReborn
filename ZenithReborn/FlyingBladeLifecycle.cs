using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 飞刃的连接生命周期只处理临时状态，不碰剑魂存档、槽位或逐剑伤害。
// ModPlayer.PlayerDisconnect 在服务端和旁观客户端执行；本地重进世界则由 OnEnterWorld 清理蓄刃。
public static class FlyingBladeLifecycle
{
    public static void EnterWorld(Player player)=>player.GetModPlayer<FlyingBladeHand>().ResetConnectionState();

    public static void Disconnect(Player player)
    {
        if(Main.netMode==NetmodeID.SinglePlayer)return;
        player.GetModPlayer<FlyingBladeHand>().ResetConnectionState();
        foreach(Projectile projectile in Main.projectile)
        {
            if(!projectile.active||projectile.owner!=player.whoAmI||projectile.ModProjectile is not FlyingBladeShot shot)continue;
            // 先走既有不可逆退场，确保任何迟到的命中报告都不能再消费次数或叠印。
            shot.Retire();
            if(Main.netMode==NetmodeID.Server)projectile.netUpdate=true;
        }
        foreach(NPC npc in Main.ActiveNPCs)
        {
            if(!npc.GetGlobalNPC<FlyingBladeMarks>().RemovePlayer(player.whoAmI,Main.GameUpdateCount))continue;
            if(Main.netMode==NetmodeID.Server)npc.netUpdate=true;
        }
    }
}
