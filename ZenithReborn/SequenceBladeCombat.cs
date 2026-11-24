using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 只在合法主攻首击末尾收集连击，第二把主攻的真实槽位提供伤害。
internal static class SequenceBladeCombat
{
    internal static void Hit(Projectile parent,NPC target,Player player,SoulItem soul)
    {
        int host=parent.GetGlobalProjectile<SoulSource>().SourceWeapon;
        bool boarding=SoulWeaponProvider.Provides(soul,host,ItemID.Cutlass,out bool boardingSupport);
        bool key=SoulWeaponProvider.Provides(soul,host,ItemID.Keybrand,out bool keySupport);
        if(!boarding&&!key)return;
        var root=WoodCombat.Root(target);
        long token=root.GetGlobalNPC<CavernSwordTarget>().Token;
        if(token<=0)return;
        var contact=new BladeContact(soul.SoulId,token,target.Center,Main.GameUpdateCount);
        var sequence=player.GetModPlayer<SequenceBladePlayer>();
        var cooldown=player.GetModPlayer<SoulWeaponProcState>();
        if(boarding)
        {
            var provider=new EarlySwordProvider(SequenceBladeRules.For(EarlySwordKind.Cutlass),boardingSupport);
            var previous=sequence.RecordBoarding(contact);
            if(previous==null)SequenceBladeEffects.Arm(contact.Point,key:false);
            if(previous is { } prior&&prior.Token!=token)
            {
                Vector2 span=contact.Point-prior.Point;
                float length=span.Length();
                if(length>=4f&&length<=provider.Rule.Range&&Collision.CanHitLine(prior.Point,1,1,contact.Point,1,1)&&
                    cooldown.Ready(soul,provider.Rule.Type,provider.Cooldown,contact.Frame))
                {
                    EarlySwordSpecial.Spawn(parent,provider,prior.Point,Vector2.Zero,ModContent.ProjectileType<CutlassCrosscut>(),
                        ai0:span.ToRotation(),ai2:length);
                    sequence.ClearBoarding();
                }
            }
        }
        if(!key)return;
        if(!root.active||root.life<=0||root.lifeMax<=0||(long)root.life*100>(long)root.lifeMax*SequenceBladeRules.KeyLifePercent)
        {
            sequence.ClearKey();
            return;
        }
        var lockProvider=new EarlySwordProvider(SequenceBladeRules.For(EarlySwordKind.Keybrand),keySupport);
        if(sequence.RecordKey(contact) is not { } armed||armed.Token!=token)
        {
            SequenceBladeEffects.Arm(contact.Point,key:true);
            return;
        }
        if(!cooldown.Ready(soul,lockProvider.Rule.Type,lockProvider.Cooldown,contact.Frame))return;
        EarlySwordSpecial.Spawn(parent,lockProvider,contact.Point,Vector2.Zero,ModContent.ProjectileType<KeybrandSeal>(),
            ai2:root.whoAmI+1,lockedToken:token);
        sequence.ClearKey();
    }
}
