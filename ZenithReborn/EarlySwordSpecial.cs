using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace ZenithReborn;

// 冰箭与草叶沿用已有实体/飞刃释放节点；参数集中在肉前武器规则，实际主槽身份由父来源继承。
public static class EarlySwordSpecial
{
    public static void Release(Projectile projectile,Vector2 target)
    {
        if(!EarlySwordCombat.Context(projectile,out var player,out var soul))return;
        foreach(var provider in EarlySwordRules.Providers(soul,projectile.GetGlobalProjectile<SoulSource>().SourceWeapon))
        {
            if(!provider.Rule.Release||!player.GetModPlayer<SoulWeaponProcState>().Ready(soul,provider.Rule.Type,provider.Cooldown,Main.GameUpdateCount))continue;
            EarlySwordEffects.Play(provider.Rule.Kind,projectile.Center);
            Vector2 direction=(target-projectile.Center).SafeNormalize(Vector2.UnitX*player.direction);
            if(provider.Rule.Kind==EarlySwordKind.Ice)
                Spawn(projectile,provider,projectile.Center,direction*new Item(ItemID.IceBlade).shootSpeed,ProjectileID.IceBolt);
            else if(provider.Rule.Kind==EarlySwordKind.Grass)
            {
                float curve=(Main.rand.NextBool()?1:-1)*EarlySwordRules.GrassCurve;
                Spawn(projectile,provider,projectile.Center,direction*EarlySwordRules.GrassSpeed,ProjectileID.BladeOfGrass,-1,curve,EarlySwordRules.GrassAiLength);
            }
        }
    }
    internal static int Spawn(Projectile parent,EarlySwordProvider provider,Vector2 origin,Vector2 velocity,int type,int excluded=-1,float ai0=0,float ai1=0,float ai2=0,long lockedToken=0)
    {
        int snapshot=SoulPrimaryCombat.SpecialDamage(parent);
        int damage=Math.Max(1,(int)(Math.Max(1,snapshot>0?snapshot:parent.damage)*provider.Power));
        return Projectile.NewProjectile(new EarlySwordSpawn(parent,provider.Rule,excluded,lockedToken),origin,velocity,type,damage,parent.knockBack*.5f,parent.owner,ai0,ai1,ai2);
    }
}
