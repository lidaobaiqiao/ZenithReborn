using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 肉前单剑实际命中入口：首次命中预算、来源及提供者冷却；不接管弹体绘制或原有木矿结算。
public static class EarlySwordCombat
{
    public static bool Context(Projectile projectile,out Player player,out SoulItem soul)=>SoulPrimaryCombat.TryOwner(projectile,out player,out soul);
    public static void Hit(Projectile projectile,NPC target,int damageDone)
    {
        if(damageDone<=0||!HardOrePlayer.ValidTarget(target,false)||!Context(projectile,out var player,out var soul))return;
        foreach(var provider in EarlySwordRules.Providers(soul,projectile.GetGlobalProjectile<SoulSource>().SourceWeapon))
        {
            if(provider.Rule.Kind==EarlySwordKind.Candy)
            {
                CandySwordRecovery.OnHit(player,soul,provider,target);
                continue;
            }
            Vector2 towardTarget=target.Center-player.Center;
            if(provider.Rule.Kind==EarlySwordKind.Scimitar&&towardTarget.LengthSquared()<1f)continue;
            if(provider.Rule.Release||!player.GetModPlayer<SoulWeaponProcState>().Ready(soul,provider.Rule.Type,provider.Cooldown,Main.GameUpdateCount))continue;
            EarlySwordEffects.Play(provider.Rule.Kind,target.Center);
            int root=WoodCombat.Root(target).whoAmI;
            Vector2 direction=towardTarget.SafeNormalize(Vector2.UnitX*player.direction);
            for(int i=0;i<provider.Count;i++)
            {
                if(provider.Rule.Kind==EarlySwordKind.Cactus)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,direction.RotatedBy((i-(provider.Count-1)*.5f)*.3f)*EarlySwordRules.NeedleSpeed,
                        ModContent.ProjectileType<EarlyCactusNeedle>(),root);
                else if(provider.Rule.Kind==EarlySwordKind.Volcano)
                {
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,-Vector2.UnitY,ProjectileID.Volcano,-1,0,EarlySwordRules.VolcanoAiScale);
                    Projectile.NewProjectile(new EntitySource_Parent(projectile),target.Center,Vector2.Zero,
                        ModContent.ProjectileType<EarlyVolcanoFlash>(),0,0,projectile.owner);
                }
                else if(provider.Rule.Kind==EarlySwordKind.Antlion)
                    EarlySwordSpecial.Spawn(projectile,provider,player.Center,
                        direction.RotatedBy((i-(provider.Count-1)*.5f)*EarlySwordRules.AntlionSpread)*EarlySwordRules.AntlionSpeed,
                        ModContent.ProjectileType<AntlionSandTooth>());
                else if(provider.Rule.Kind==EarlySwordKind.Gladius)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center-direction*EarlySwordRules.GladiusOffset,
                        direction*EarlySwordRules.GladiusSpeed,ModContent.ProjectileType<EarlyGladiusThrust>());
                else if(provider.Rule.Kind==EarlySwordKind.Katana)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,Vector2.Zero,
                        ModContent.ProjectileType<EarlyKatanaSweep>(),root,direction.ToRotation());
                else if(provider.Rule.Kind==EarlySwordKind.Scimitar)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,-direction*EarlySwordRules.ScimitarSpeed,
                        ModContent.ProjectileType<EarlyScimitarReturn>(),root,Math.Min(towardTarget.Length(),provider.Rule.Range));
                else if(provider.Rule.Kind==EarlySwordKind.Muramasa)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,Vector2.Zero,
                        ModContent.ProjectileType<EarlyMuramasaCross>(),ai0:direction.ToRotation());
                else if(provider.Rule.Kind==EarlySwordKind.LightsBane)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,Vector2.Zero,
                        ModContent.ProjectileType<EarlyLightsBaneAmbush>(),ai0:direction.ToRotation());
            }
        }
    }
}
