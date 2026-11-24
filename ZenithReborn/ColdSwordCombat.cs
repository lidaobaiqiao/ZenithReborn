using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 仅在合法主攻首击派发霜系附属攻击；支援借用发射主槽快照。
internal static class ColdSwordCombat
{
    internal static void Hit(Projectile parent,NPC target,Player player,SoulItem soul)
    {
        int host=parent.GetGlobalProjectile<SoulSource>().SourceWeapon;
        var cooldown=player.GetModPlayer<SoulWeaponProcState>();
        Vector2 origin=target.Center;
        foreach(var rule in ColdSwordRules.All)
        {
            if(!SoulWeaponProvider.Provides(soul,host,rule.Type,out bool support))continue;
            if(Collision.SolidCollision(origin,1,1))return;
            var provider=new EarlySwordProvider(rule,support);
            if(rule.Kind==EarlySwordKind.Frostbrand)
            {
                Vector2 direction=(origin-player.Center).SafeNormalize(parent.velocity.SafeNormalize(Vector2.UnitX*player.direction));
                if(EarlySwordTerrain.ClearReach(origin,direction.RotatedBy(-ColdSwordRules.ForkAngle),rule.Range)<=4f&&
                   EarlySwordTerrain.ClearReach(origin,direction.RotatedBy(ColdSwordRules.ForkAngle),rule.Range)<=4f)continue;
                if(cooldown.Ready(soul,rule.Type,provider.Cooldown,Main.GameUpdateCount))
                    EarlySwordSpecial.Spawn(parent,provider,origin,Vector2.Zero,ModContent.ProjectileType<FrostbrandFork>(),
                        WoodCombat.Root(target).whoAmI,ai0:direction.ToRotation());
            }
            else if(cooldown.Ready(soul,rule.Type,provider.Cooldown,Main.GameUpdateCount))
                EarlySwordSpecial.Spawn(parent,provider,origin,Vector2.Zero,ModContent.ProjectileType<IceSickleField>());
        }
    }
}
