using Terraria;
using Terraria.ID;

namespace ZenithReborn;

// 肉前矿石只进入明确的主攻/附属伤害通道，不修改敌人基础属性或其他手持武器。
public static class PrehardOreCombat
{
    private static bool Context(Projectile p,out Player player,out SoulItem soul)
    {
        player=null;soul=null;
        if(p.owner<0||p.owner>=Main.maxPlayers)return false;
        player=Main.player[p.owner];return player.GetModPlayer<BlessingPlayer>().ValidSource(p,out soul);
    }
    public static void ModifyPrimary(Projectile p,NPC target,ref NPC.HitModifiers modifiers)
    {
        if(!Context(p,out var player,out var soul))return;
        var loadout=PrehardOreTypes.For(soul);
        if(loadout.Has(ItemID.IronShortsword))modifiers.ArmorPenetration+=3;
        if(loadout.Has(ItemID.LeadShortsword))modifiers.ScalingArmorPenetration+=.05f;
        if(loadout.Has(ItemID.LeadBroadsword)&&WoodCombat.HasWeakening(target,player.whoAmI,soul.SoulId))modifiers.SourceDamage+=.06f;
        if(loadout.Has(ItemID.SilverShortsword))modifiers.CritDamage+=.1f;
        if(loadout.Has(ItemID.TungstenShortsword))
        {
            if(target.knockBackResist<=0)modifiers.ArmorPenetration+=2;
            else modifiers.Knockback+=.2f;
        }
        if(loadout.Has(ItemID.PlatinumBroadsword)&&player.GetModPlayer<PrehardOrePlayer>().State.ConsumeReturn(BlessingPlayer.Host(p),Main.GameUpdateCount))
            modifiers.SourceDamage+=.08f;
    }
    public static void PrimaryHit(Projectile p,NPC target,int damageDone)
    {
        if(damageDone>0&&HardOrePlayer.ValidTarget(target,false)&&Context(p,out var player,out var soul))
            player.GetModPlayer<PrehardOrePlayer>().PrimaryHit(p,soul);
    }
    public static void ModifyDerived(Projectile p,ref NPC.HitModifiers modifiers)
    {
        if(!SoulPrimaryCombat.IsPrimary(p)&&Context(p,out _,out var soul)&&PrehardOreTypes.Enabled(soul,ItemID.PlatinumShortsword))
            modifiers.SourceDamage+=.1f;
    }
    public static void DerivedHit(Projectile p,NPC target,int damageDone)
    {
        if(damageDone<=0||!HardOrePlayer.ValidTarget(target,false)||SoulPrimaryCombat.IsPrimary(p)||!Context(p,out var player,out var soul)||!PrehardOreTypes.Enabled(soul,ItemID.PlatinumBroadsword))return;
        if(player.GetModPlayer<PrehardOrePlayer>().State.RecordReturn(BlessingPlayer.Host(p),Main.GameUpdateCount))
            OreSwordEffects.TraitAccent(player.Center,OreFamily.Tints[(int)OreMaterial.Platinum]);
    }
}
