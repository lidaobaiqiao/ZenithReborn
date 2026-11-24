using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 只在既有实体/飞刃释放节点调用；一次提供者冷却覆盖完整原生包，辅助零伤弧不抬为1伤害。
public static class MainlineSwordSpecial
{
    public static void Release(Projectile parent,Vector2 target)
    {
        if(!SoulPrimaryCombat.TryOwner(parent,out var player,out var soul))return;
        var source=parent.GetGlobalProjectile<SoulSource>();
        int host=source.SourceWeapon;
        foreach(var rule in MainlineSwordRules.All)
        {
            if(!SoulWeaponProvider.TryGet(soul,host,rule.Type,out var provider,out bool support)||
                !player.GetModPlayer<SoulWeaponProcState>().Ready(soul,rule.Type,
                    PrehardOreTypes.Cooldown(soul,support?rule.SupportCooldown:rule.OwnCooldown),Main.GameUpdateCount))continue;
            // 同类型可出现在多个主槽；自身能力的词缀与攻速必须取本次真实来源槽，不能取第一把同类剑。
            if(!support)provider=soul.ItemAt(source.HostSlot);
            int basis=Math.Max(1,SoulPrimaryCombat.SpecialDamage(parent));
            float scale=player.GetAdjustedItemScale(provider)*(1+player.GetModPlayer<EnvironmentPlayer>().Stat("Size"));
            scale=float.IsFinite(scale)&&scale>0?Math.Clamp(scale,.25f,8f):1;
            int duration=Math.Clamp(CombinedHooks.TotalAnimationTime(provider.useAnimation,player,provider),4,120);
            Vector2 near=player.RotatedRelativePoint(player.MountedCenter);
            Vector2 toward=(target-near).SafeNormalize(Vector2.UnitX*player.direction);
            int direction=toward.X>=0?1:-1;float flip=direction*player.gravDir;
            if(rule.Type==ItemID.NightsEdge)
                Spawn(parent,MainlineSwordRole.DuskArc,support,basis,false,near,new Vector2(direction,0),flip,duration,scale);
            else if(rule.Type==ItemID.TrueNightsEdge)
            {
                Spawn(parent,MainlineSwordRole.NightArc,support,basis,false,near,new Vector2(direction,0),flip,duration,scale);
                Spawn(parent,MainlineSwordRole.NightSpin,support,basis,false,near,toward*MainlineSwordRules.NightSpinSpeed,flip,32,scale);
            }
            else if(rule.Type==ItemID.TrueExcalibur)
            {
                Spawn(parent,MainlineSwordRole.DayArc,support,basis,false,near,new Vector2(direction,0),flip,duration,scale);
                Spawn(parent,MainlineSwordRole.DayVisual,support,basis,false,near,new Vector2(direction,0),flip,duration,scale);
            }
            else
            {
                // 泰拉保留一发半D；只修完整原生AI参数和实际出生点瞄准，不再额外叠加984伤害弧。
                Vector2 origin=parent.Center;
                Vector2 velocity=(target-origin).SafeNormalize(Vector2.UnitX*player.direction)*MainlineSwordRules.TerraSpeed;
                // 主剑可能已越过选点；剑气朝向必须以出刃点的实际速度为准。
                int beamDirection=velocity.X<0?-1:velocity.X>0?1:player.direction;
                Spawn(parent,MainlineSwordRole.TerraCore,support,basis,!support&&MainlineSwordRules.HasConfluence(soul),
                    origin,velocity,beamDirection*player.gravDir,18,scale);
            }
        }
    }
    private static int Spawn(Projectile parent,MainlineSwordRole role,bool support,int basis,bool confluence,
        Vector2 origin,Vector2 velocity,float ai0,float ai1,float scale)
    {
        int damage=role==MainlineSwordRole.DayVisual?0:Math.Max(1,(int)(basis*MainlineSwordRules.Power(role,support)));
        return Projectile.NewProjectile(new MainlineSwordSpawn(parent,role,support,basis,confluence),origin,velocity,
            MainlineSwordRules.NativeType(role),damage,parent.knockBack*.5f,parent.owner,ai0,ai1,scale);
    }
    public static int SpawnEcho(Projectile parent,int basis,Vector2 velocity)
    {
        // 两道余波可分列竖直方向两侧，必须分别按自身速度确定镜像与重力方向。
        float gravity=parent.owner>=0&&parent.owner<Main.maxPlayers?Main.player[parent.owner].gravDir:1f;
        float facing=velocity.X>0?gravity:velocity.X<0?-gravity:parent.ai[0];
        return Spawn(parent,MainlineSwordRole.TerraEcho,false,basis,false,parent.Center,velocity,facing,18,parent.ai[2]);
    }
}
