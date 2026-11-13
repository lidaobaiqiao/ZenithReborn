using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 只接收公共首击预算派发；骨剑交权威控制协议，屠刀生成独立的原目标追斩。
public static class CavernSwordCombat
{
    public static void Hit(Projectile parent,NPC target,int damageDone)
    {
        if(damageDone<=0||!SoulPrimaryCombat.TryOwner(parent,out var player,out var soul))return;
        BoneSwordRelay.Trigger(parent,target);
        NPC root=WoodCombat.Root(target);
        if(!WoodCombat.Eligible(root)||root.life<=0||root.life*2L>root.lifeMax||
            !CavernSwordRules.Provides(soul,parent.GetGlobalProjectile<SoulSource>().SourceWeapon,ItemID.BloodButcherer,out bool support))return;
        long token=root.GetGlobalNPC<CavernSwordTarget>().Token;if(token<=0)return;
        if(!player.GetModPlayer<SoulWeaponProcState>().Ready(soul,ItemID.BloodButcherer,
            support?CavernSwordRules.BloodSupportCooldown:CavernSwordRules.BloodOwnCooldown,Main.GameUpdateCount))return;
        int basis=SoulPrimaryCombat.SpecialDamage(parent);
        int damage=Math.Max(1,(int)((basis>0?basis:parent.damage)*(support?CavernSwordRules.BloodSupportPower:CavernSwordRules.BloodOwnPower)));
        Projectile.NewProjectile(new CavernBloodSpawn(parent,root,token),root.Center,Vector2.Zero,ModContent.ProjectileType<CavernBloodCut>(),
            damage,parent.knockBack*.2f,parent.owner,root.whoAmI,root.netID);
    }
}

// 出生之前传入锁定目标与落点；SoulSource仍由真正的父主槽继承，不能冒用支援剑身份。
public sealed class CavernBloodSpawn(Projectile parent,NPC target,long token) : EntitySource_Parent(parent)
{
    public long Token {get;}=token;
    public Vector2 Origin {get;}=target.Center;
    public int Crit {get;}=parent.CritChance;
}
