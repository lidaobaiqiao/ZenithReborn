using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 剑魂攻击的来源身份、衍生继承与通用环境入口；实体剑与飞刃共用同一来源。
public class SoulSource : GlobalProjectile
{
    public override bool InstancePerEntity => true;
    public string SoulId = "";
    public float LeashRadius;
    public int SourceWeapon;
    public int PrimaryOrdinal=-1;
    public int HostSlot=-1;
    private bool environmentFirstHit;
    private bool localSpawn,networkSpawnSeen;
    internal bool ServerAcceptedPrimary { get; private set; }
    public bool EnvironmentServerHit;
    // 服务端共用的来源重判：同一把当前有效主剑、真实槽号与序号，不能用另一枚魂借身份。
    public bool TryResolve(Projectile projectile,out Player player,out SoulItem soul)
    {
        player=null;soul=null;
        if(projectile.owner<0||projectile.owner>=Main.maxPlayers)return false;
        player=Main.player[projectile.owner];
        if(!player.active||player.dead||player.HeldItem.ModItem is not SoulItem held||!held.Attached||held.SoulId!=SoulId||
            HostSlot<0||PrimaryOrdinal<0||!held.VisibleSlotIds.Contains(HostSlot))return false;
        Item host=held.ItemAt(HostSlot);
        if(host.IsAir||host.type!=SourceWeapon||Array.FindIndex(held.Active.ToArray(),i=>ReferenceEquals(i,host))!=PrimaryOrdinal)return false;
        soul=held;return true;
    }
    public override void OnHitNPC(Projectile p,NPC target,NPC.HitInfo hit,int damageDone)
    {
        if(target.ModNPC is SoulPrecisionTarget || string.IsNullOrEmpty(SoulId) || damageDone<=0 || p.owner<0 || p.owner>=Main.maxPlayers)return;
        if (Main.netMode == Terraria.ID.NetmodeID.Server)
            Main.player[p.owner].GetModPlayer<SoulSurvivalTrial>().RecordPrimary(p,this,target);
        else if(p.owner==Main.myPlayer)
        {
            Main.player[p.owner].GetModPlayer<SoulCombatReview>().Record(p,this,target,damageDone);
            if(Main.netMode==Terraria.ID.NetmodeID.SinglePlayer)
                Main.player[p.owner].GetModPlayer<SoulSurvivalTrial>().RecordPrimary(p,this,target);
            else SoulTrialNetwork.ReportHit(p,this,target);
        }
        bool first=SoulPrimaryCombat.IsPrimary(p) && !environmentFirstHit;
        if(first)environmentFirstHit=true;
        Main.player[p.owner].GetModPlayer<EnvironmentPlayer>().Hit(p,target,hit,damageDone,first);
        PrehardOreCombat.DerivedHit(p,target,damageDone);
    }
    public override void ModifyHitNPC(Projectile projectile,NPC target,ref NPC.HitModifiers modifiers)
    {
        if(target.ModNPC is SoulPrecisionTarget || string.IsNullOrEmpty(SoulId) || projectile.owner<0 || projectile.owner>=Main.maxPlayers)return;
        var state=Main.player[projectile.owner].GetModPlayer<BlessingPlayer>();
        if(state.Held?.SoulId==SoulId)modifiers.FinalDamage*=state.DistanceMultiplier(state.Held,target);
        Main.player[projectile.owner].GetModPlayer<EnvironmentPlayer>().ModifyHit(projectile,target,ref modifiers);
        PrehardOreCombat.ModifyDerived(projectile,ref modifiers);
    }
    public override void OnSpawn(Projectile projectile, IEntitySource source)
    {
        localSpawn=true;
        SoulId = source switch {
            EntitySource_ItemUse item when item.Item.ModItem is SoulItem soul => soul.SoulId,
            EntitySource_Parent parent when parent.Entity is Projectile p => p.GetGlobalProjectile<SoulSource>().SoulId,
            _ => ""
        };
        SourceWeapon = projectile.ModProjectile is SoulBlade ? (int)projectile.ai[0] :
            source is EntitySource_Parent ancestry && ancestry.Entity is Projectile ancestor ? ancestor.GetGlobalProjectile<SoulSource>().SourceWeapon : 0;
        PrimaryOrdinal=source is EntitySource_Parent parentSource && parentSource.Entity is Projectile parentProjectile?
            parentProjectile.GetGlobalProjectile<SoulSource>().PrimaryOrdinal:-1;
        HostSlot=source is EntitySource_Parent hostSource && hostSource.Entity is Projectile hostParent?
            hostParent.GetGlobalProjectile<SoulSource>().HostSlot:-1;
        if(source is EntitySource_ItemUse use&&use.Item.ModItem is SoulItem owner)
            SoulPrimaryCombat.InitializeSource(projectile,owner,this,(source as SoulPrimarySpawn)?.Host);
        if(source is LivingArmamentSpawn living)LivingArmamentTraffic.BindSummon(projectile,living.Soul,living.Host,living.Slot);
        else if(LivingWeaponProxy.Current is { } proxy)LivingArmamentTraffic.BindProxySpawn(projectile,proxy);
    }
    public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter writer)
    { writer.Write(SoulId); writer.Write(LeashRadius); writer.Write(SourceWeapon); writer.Write(PrimaryOrdinal); writer.Write(HostSlot); }
    public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader reader)
    {
        string id=reader.ReadString();
        // 飞刃改为共享身份后，仍须在最终来源入口保留原来的 GUID 校验，不能被第二段数据覆盖。
        SoulId=projectile.ModProjectile is FlyingBladeShot&&!Guid.TryParseExact(id,"N",out _)?"":id;
        LeashRadius=reader.ReadSingle();SourceWeapon=reader.ReadInt32();PrimaryOrdinal=reader.ReadInt32();HostSlot=reader.ReadInt32();
        // 网络初次创建只SetDefaults、不调用OnSpawn；服务器本地创建和后续更新不重复退回洪泛计数。
        if(!localSpawn&&!networkSpawnSeen)
        {
            networkSpawnSeen=true;
            ServerAcceptedPrimary=SoulProjectileTraffic.AcceptIncoming(projectile,this) && SoulPrimaryCombat.IsPrimary(projectile);
        }
    }
    public override void AI(Projectile projectile)
    {
        if(LeashRadius>0 && projectile.owner>=0 && projectile.owner<Main.maxPlayers &&
            Vector2.Distance(projectile.Center,Main.player[projectile.owner].Center)>LeashRadius) projectile.Kill();
    }
}
