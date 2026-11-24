using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 目标选择独立于代理攻击：低阶保持最近目标，高阶在多个有效目标间按真实剑位分配。
public static class LivingArmamentTargeting
{
    public static NPC Select(Player owner,Projectile projectile,int searchRange,bool spreadTargets)
    {
        float rangeSquared=searchRange*searchRange;
        var candidates=Main.npc.Where(n=>n.active&&HardOrePlayer.ValidTarget(n,false)&&
            Vector2.DistanceSquared(owner.Center,n.Center)<=rangeSquared)
            .OrderBy(n=>Vector2.DistanceSquared(owner.Center,n.Center)).ThenBy(n=>n.whoAmI).ToArray();
        if(candidates.Length==0)return null;
        if(!spreadTargets||candidates.Length==1)return candidates[0];
        var peers=Main.projectile.Where(p=>p.active&&p.owner==owner.whoAmI&&p.ModProjectile is LivingArmament)
            .OrderBy(p=>p.ai[0]).ThenBy(p=>p.whoAmI).ToArray();
        int index=Array.FindIndex(peers,p=>ReferenceEquals(p,projectile));
        if(index<0)index=0;
        return candidates[index%candidates.Length];
    }
}
