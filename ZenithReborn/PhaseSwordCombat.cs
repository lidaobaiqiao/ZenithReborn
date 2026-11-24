using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 首次主攻命中派发相位剑光；使用真实主槽伤害，同档优先选自身，其次选槽位顺序中的有效支援。
internal static class PhaseSwordCombat
{
    internal static void Hit(Projectile parent,NPC target)
    {
        if(!SoulPrimaryCombat.TryOwner(parent,out var player,out var soul))return;
        int host=parent.GetGlobalProjectile<SoulSource>().SourceWeapon;
        PhaseSwordRules.TryGet(host,out var ownStyle);
        foreach(var rule in PhaseSwordRules.All)
        {
            bool support=ownStyle.Rule.Kind!=rule.Kind;
            int variant=support
                ? soul.TraitSupports.FirstOrDefault(item=>PhaseSwordRules.TryGet(item.type,out var style)&&style.Rule.Kind==rule.Kind)?.type??0
                : host;
            if(variant==0||!player.GetModPlayer<SoulWeaponProcState>().Ready(soul,rule.Type,support?rule.SupportCooldown:rule.OwnCooldown,Main.GameUpdateCount))continue;

            Vector2 aim=(target.Center-player.Center).SafeNormalize(Vector2.UnitX*player.direction);
            int excluded=rule.Kind==EarlySwordKind.MeteorPhase?WoodCombat.Root(target).whoAmI:-1;
            EarlySwordSpecial.Spawn(parent,new(rule,support),target.Center,Vector2.Zero,ModContent.ProjectileType<PhaseSwordCut>(),
                excluded,ai0:aim.ToRotation(),ai2:variant);
            if(!Main.dedServ)
            {
                var sound=rule.Kind==EarlySwordKind.MeteorPhase?SoundID.Item15:SoundID.Item33;
                SoundEngine.PlaySound(sound with{Volume=.35f,MaxInstances=2},target.Center);
            }
        }
    }
}
