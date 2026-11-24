using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 在NewProjectile内部携带真实寄宿对象，保证召唤体首个网络包已有完整来源。
public sealed class LivingArmamentSpawn : EntitySource_ItemUse
{
    public SoulItem Soul {get;}
    public Item Host {get;}
    public int Slot {get;}
    public LivingArmamentSpawn(Player player,SoulItem soul,Item host,int slot):base(player,soul.Item)
    {Soul=soul;Host=host;Slot=slot;}
}

// 剑灵召唤体与原版ItemCheck子弹的来源绑定、服务端重判和有界创建预算。
internal static class LivingArmamentTraffic
{
    public static void BindSummon(Projectile projectile,SoulItem soul,Item host,int slot)
    {
        var source=projectile.GetGlobalProjectile<SoulSource>();
        source.SoulId=soul.SoulId;source.SourceWeapon=host.type;source.HostSlot=slot;
        source.PrimaryOrdinal=System.Array.FindIndex(soul.Active.ToArray(),item=>ReferenceEquals(item,host));
    }
    public static void BindProxySpawn(Projectile projectile,LivingWeaponProxy proxy)
    {
        if(!proxy.Active||proxy.Owner.HeldItem.ModItem is not SoulItem soul)return;
        Item host=proxy.SourceItem;int slot=(int)proxy.Summon.ai[0];
        if(!soul.VisibleSlotIds.Contains(slot)||!ReferenceEquals(soul.ItemAt(slot),host))return;
        BindSummon(projectile,soul,host,slot);
    }
    public static bool AcceptIncoming(Projectile projectile,SoulSource source)
    {
        bool summon=projectile.ModProjectile is LivingArmament;
        // 主攻和百炼继续走原有专用入口；剑灵只额外登记召唤体及原版武器子弹。
        if(!summon&&(projectile.ModProjectile!=null||SoulPrimaryCombat.IsPrimary(projectile)))return false;
        if(!source.TryResolve(projectile,out Player player,out SoulItem soul))return false;
        Item host=soul.ItemAt(source.HostSlot);
        if(!LivingArmamentFamily.Enabled(soul)||!LivingArmamentFamily.IsMember(host.type))return false;
        if(summon&&(int)projectile.ai[0]!=source.HostSlot)return false;
        if(projectile.damage<0||projectile.damage>(long)System.Math.Max(1,soul.BladeDamage(player,host))*16)return false;
        var traffic=player.GetModPlayer<SoulProjectileTraffic>();
        var identity=new BlessingHost(soul.SoulId,source.HostSlot,host.type);
        if(!traffic.Quota.TakeLiving(identity,Main.GameUpdateCount))return false;
        traffic.AcceptSpawn(projectile.owner,true);return true;
    }
}
