using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 从首击事件选择新目标或判断高生命门槛，只有能够实际派发时才消费提供者冷却。
internal static class FalconBreakerCombat
{
    internal static void Hit(Projectile parent,NPC target,Player player,SoulItem soul)
    {
        int host=parent.GetGlobalProjectile<SoulSource>().SourceWeapon;
        var cooldown=player.GetModPlayer<SoulWeaponProcState>();
        var root=WoodCombat.Root(target);
        var falcon=FalconBreakerRules.For(EarlySwordKind.Falcon);
        if(SoulWeaponProvider.Provides(soul,host,falcon.Type,out bool wingSupport)&&
            FindWingTarget(target.Center,root.whoAmI,falcon.Range) is { } next)
        {
            var provider=new EarlySwordProvider(falcon,wingSupport);
            if(cooldown.Ready(soul,falcon.Type,provider.Cooldown,Main.GameUpdateCount))
            {
                Vector2 path=next.Center-target.Center;
                EarlySwordSpecial.Spawn(parent,provider,target.Center,Vector2.Zero,ModContent.ProjectileType<FalconWingCut>(),
                    root.whoAmI,ai0:path.ToRotation(),ai2:path.Length());
                if(!Main.dedServ)SoundEngine.PlaySound(SoundID.Item1 with{Pitch=.45f,Volume=.40f,MaxInstances=2},target.Center);
            }
        }
        var breaker=FalconBreakerRules.For(EarlySwordKind.Breaker);
        if(!root.active||root.lifeMax<=0||(long)root.life*100<(long)root.lifeMax*FalconBreakerRules.BreakerLifePercent||
            !SoulWeaponProvider.Provides(soul,host,breaker.Type,out bool fallSupport))return;
        var impact=new EarlySwordProvider(breaker,fallSupport);
        if(cooldown.Ready(soul,breaker.Type,impact.Cooldown,Main.GameUpdateCount))
            EarlySwordSpecial.Spawn(parent,impact,target.Center,Vector2.Zero,ModContent.ProjectileType<BreakerFall>());
    }

    private static NPC FindWingTarget(Vector2 origin,int excluded,float range)
    {
        NPC next=null;
        float best=range*range;
        foreach(var target in Main.ActiveNPCs)
        {
            if(!HardOrePlayer.ValidTarget(target)||WoodCombat.Root(target).whoAmI==excluded)continue;
            float distance=Vector2.DistanceSquared(origin,target.Center);
            if(distance<4f||distance>best||next!=null&&distance==best||
                !Collision.CanHitLine(origin,1,1,target.position,target.width,target.height))continue;
            next=target;best=distance;
        }
        return next;
    }
}
