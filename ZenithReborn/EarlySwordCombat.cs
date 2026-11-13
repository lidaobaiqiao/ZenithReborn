using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 四剑实际命中入口：首次命中预算、来源及提供者冷却；不接管弹体绘制或原有木矿结算。
public static class EarlySwordCombat
{
    public static bool Context(Projectile projectile,out Player player,out SoulItem soul)
    {
        player=null;soul=null;
        if(!SoulPrimaryCombat.IsPrimary(projectile)||SoulPrimaryCombat.IsThinbladeDisabled(projectile)||
            projectile.owner<0||projectile.owner>=Main.maxPlayers||Main.netMode==NetmodeID.Server||projectile.owner!=Main.myPlayer)return false;
        player=Main.player[projectile.owner];return player.GetModPlayer<BlessingPlayer>().ValidSource(projectile,out soul);
    }
    public static void Hit(Projectile projectile,NPC target,int damageDone)
    {
        if(damageDone<=0||!HardOrePlayer.ValidTarget(target,false)||!Context(projectile,out var player,out var soul)||
            !projectile.GetGlobalProjectile<EarlySwordHitBudget>().Take())return;
        foreach(var provider in EarlySwordRules.Providers(soul,projectile.GetGlobalProjectile<SoulSource>().SourceWeapon))
        {
            if(provider.Rule.Release||!player.GetModPlayer<EarlySwordState>().Ready(soul,provider,Main.GameUpdateCount))continue;
            EarlySwordEffects.Play(provider.Rule.Kind,target.Center);
            int root=WoodCombat.Root(target).whoAmI;
            Vector2 direction=(target.Center-player.Center).SafeNormalize(Vector2.UnitX*player.direction);
            for(int i=0;i<provider.Count;i++)
            {
                if(provider.Rule.Kind==EarlySwordKind.Cactus)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,direction.RotatedBy((i-(provider.Count-1)*.5f)*.3f)*EarlySwordRules.NeedleSpeed,
                        ModContent.ProjectileType<EarlyCactusNeedle>(),root);
                else if(provider.Rule.Kind==EarlySwordKind.Volcano)
                    EarlySwordSpecial.Spawn(projectile,provider,target.Center,-Vector2.UnitY,ProjectileID.Volcano,-1,0,EarlySwordRules.VolcanoAiScale);
            }
        }
    }
}
