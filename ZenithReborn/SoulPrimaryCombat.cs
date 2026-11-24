using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace ZenithReborn;

// 主攻命中合同：实体剑与手掷飞刃共享特性派发，各自保留运动、碰撞和帧伤预算。
// 衍生攻击不属于主攻，不能借用此入口递归触发木矿、落星与祝福。
public static class SoulPrimaryCombat
{
    // 单剑效果只由真实拥有端发起；服务端接收请求另走身份重判。
    public static bool TryOwner(Projectile p,out Player player,out SoulItem soul)
    {
        player=null;soul=null;
        if(!IsPrimary(p)||IsThinbladeDisabled(p)||IsRetired(p)||p.owner<0||p.owner>=Main.maxPlayers||
            Main.netMode==NetmodeID.Server||p.owner!=Main.myPlayer)return false;
        player=Main.player[p.owner];return player.GetModPlayer<BlessingPlayer>().ValidSource(p,out soul);
    }
    public static bool IsPrimary(Projectile p)=>p.ModProjectile is SoulBlade or FlyingBladeShot;
    public static bool IsRetired(Projectile p)=>p.ModProjectile switch{
        SoulBlade blade=>blade.Retired,FlyingBladeShot blade=>blade.Retired,_=>false};
    // 残缺判断供真实命中及服务器上报入口共用；不用于拒绝合法弹体出生或取消其飞行。
    public static bool IsThinbladeDisabled(Projectile p)=>p.ModProjectile switch {
        SoulBlade blade=>blade.ThinbladeDisabled,FlyingBladeShot blade=>blade.Birth.ThinbladeDisabled,_=>false};
    // 原版射弹会占用NPC的拥有者免疫；显式独立的剑魂主攻/专属子弹服从各自局部冷却，不能被附属蜜蜂等长期封锁。
    // 只为有效敌人给出明确许可；友善、无敌及无剑魂的旧路径仍交还引擎判定，不清写全局免疫数组。
    public static bool? IndependentHit(Projectile projectile,NPC target)
    {
        if(target==null||!target.active||!WoodCombat.Eligible(target)||SourceSoul(projectile)==null||
            !projectile.usesLocalNPCImmunity||target.whoAmI<0||target.whoAmI>=projectile.localNPCImmunity.Length)return null;
        if(projectile.localNPCImmunity[target.whoAmI]!=0)return false;
        // 引擎会优先保留前面的明确true，因此先尊重NPC自己的阶段/兼容禁伤，避免后续false被吞掉。
        return Terraria.ModLoader.NPCLoader.CanBeHitByProjectile(target,projectile)==false?false:true;
    }
    public static SoulItem SourceSoul(Projectile p)=>p.owner>=0&&p.owner<Main.maxPlayers?
        WoodCombat.FindSoul(Main.player[p.owner],p.GetGlobalProjectile<SoulSource>().SoulId):null;
    public static BladeBlessings Blessings(Projectile p)=>p.ModProjectile switch {
        SoulBlade blade=>blade.Blessings,FlyingBladeShot blade=>blade.Combat.Blessings,_=>null};
    public static float TraitPower(Projectile p)=>Blessings(p)?.TraitPower??1;
    public static int SpecialDamage(Projectile p)=>p.ModProjectile switch {
        SoulBlade blade=>blade.SpecialDamage,FlyingBladeShot blade=>blade.Combat.SpecialDamage,_=>p.damage};
    public static int HitUnit(Projectile p)=>p.ModProjectile is SoulBlade blade?blade.HitUnit:0;
    public static bool ConsumeOre(Projectile p)=>p.ModProjectile switch {
        SoulBlade blade=>blade.TryConsumeOreHit(blade.HitUnit),FlyingBladeShot blade=>blade.Combat.ConsumeOre(),_=>false};
    // 首包生成之前绑定真实主攻位置；暂停槽、支援槽或不存在的来源不会被伪装成主攻。
    public static void InitializeSource(Projectile p,SoulItem soul,SoulSource source,Item host=null)
    {
        if(!IsPrimary(p))return;
        Item[] mains=soul.Active.ToArray();
        if(host==null)
        {
            var candidates=mains.Where(i=>i.type==(int)p.ai[0]).Take(2).ToArray();
            if(candidates.Length!=1)return;host=candidates[0];
        }
        int ordinal=Array.FindIndex(mains,i=>ReferenceEquals(i,host));
        if(host.type!=(int)p.ai[0]||ordinal<0)return;
        source.SourceWeapon=host.type;
        source.PrimaryOrdinal=ordinal;
        source.HostSlot=soul.VisibleSlotIds.FirstOrDefault(slot=>ReferenceEquals(soul.ItemAt(slot),host),-1);
        if(p.ModProjectile is FlyingBladeShot blade)blade.Combat.Initialize(p,soul,host);
    }
    public static void Hit(Projectile projectile,NPC target,int damageDone,BladeBlessings blessings)
    {
        if(!IsPrimary(projectile)||target.ModNPC is SoulPrecisionTarget)return;
        var soul=SourceSoul(projectile);
        var family=soul==null || soul.TraitEnabled((int)projectile.ai[0])?WeaponFamilies.Of((int)projectile.ai[0]):BladeFamily.Plain;
        if(family==BladeFamily.Frost) target.AddBuff(BuffID.Frostburn,(int)(120*blessings.TraitPower));
        else if(family==BladeFamily.Nature) target.AddBuff(BuffID.Poisoned,(int)(180*blessings.TraitPower));
        // 无玩家来源的实体剑仍保留原有寒霜/自然附着；依赖剑魂的收益必须有真实玩家。
        if(projectile.owner<0||projectile.owner>=Main.maxPlayers)return;
        if (soul != null)
        {
            if (soul.TraitSupports.Any(i => WeaponFamilies.Of(i.type) == BladeFamily.Frost)) target.AddBuff(BuffID.Frostburn,(int)(120*blessings.TraitPower));
            if (soul.TraitSupports.Any(i => WeaponFamilies.Of(i.type) == BladeFamily.Nature)) target.AddBuff(BuffID.Poisoned,(int)(180*blessings.TraitPower));
        }
        WoodCombat.FinishPrimaryHit(projectile, target, damageDone);
        // 木质族 V2 复合羁绊派发：按弹幕携带的来源武器（SoulSource.SourceWeapon）路由——
        // 铜/铁阔剑→锻根共生、魔光/永夜刃→腐林凋蚀、火山→灰烬繁生。
        // 门限：仅 PrimaryOrdinal>=0 的真主命中且实际造成伤害（damageDone>0）才进入；附属弹幕不进。
        // 零开销：先按来源武器短路，再判组合激活，最后才构造上下文——未匹配/未激活时无任何分配。
        // 防递归：三个机制的衍生伤害（补斩/爆发/提前结算）均走直伤路径，不发射 SoulBlade 或派生弹幕，
        // 因此不会再进入本命中管道；7.5 统一来源规则见 WoodBondHit 注释。
        if (soul != null && damageDone > 0)
        {
            var bondSource = projectile.GetGlobalProjectile<SoulSource>();
            if (bondSource.PrimaryOrdinal >= 0)
            {
                int weapon = bondSource.SourceWeapon;
                if (weapon is ItemID.CopperBroadsword or ItemID.IronBroadsword && WoodBondCore.ActiveForge(soul))
                    WoodBondForge.OnPrimaryHit(NewBondHit(projectile,bondSource, soul, target, damageDone), projectile.identity);
                else if (weapon is ItemID.LightsBane or ItemID.NightsEdge && WoodBondCore.ActiveRot(soul))
                    WoodBondRot.OnPrimaryHit(NewBondHit(projectile,bondSource, soul, target, damageDone), projectile.identity);
                else if (weapon == ItemID.FieryGreatsword && WoodBondCore.ActiveEmber(soul))
                    WoodBondEmber.OnPrimaryHit(NewBondHit(projectile,bondSource, soul, target, damageDone), projectile.identity);
            }
        }
        Main.player[projectile.owner].GetModPlayer<HardOrePlayer>().Hit(projectile, target, damageDone);
        OreFamily.OnMainHit(projectile, target, damageDone);
        HolyHeavenProc.OnMainHit(projectile, target, damageDone);
        PrehardOreCombat.PrimaryHit(projectile,target,damageDone);
        if(damageDone>0&&HardOrePlayer.ValidTarget(target,false)&&TryOwner(projectile,out var owner,out var ownerSoul)&&projectile.GetGlobalProjectile<SoulPrimaryHitBudget>().Take())
        {
            EarlySwordCombat.Hit(projectile,target,damageDone);
            CavernSwordCombat.Hit(projectile,target,damageDone);
            PhaseSwordCombat.Hit(projectile,target);
            FalconBreakerCombat.Hit(projectile,target,owner,ownerSoul);
            SequenceBladeCombat.Hit(projectile,target,owner,ownerSoul);
            ColdSwordCombat.Hit(projectile,target,owner,ownerSoul);
        }
        blessings.Hit(projectile,target,damageDone);
    }
    public static void Modify(Projectile projectile,NPC target,BladeBlessings blessings,ref NPC.HitModifiers modifiers,bool first=true)
    {
        if(!IsPrimary(projectile)||target.ModNPC is SoulPrecisionTarget||projectile.owner<0||projectile.owner>=Main.maxPlayers)return;
        blessings.Prepare(projectile,target);
        if(first)WoodCombat.PreparePrimaryHit(projectile, target);
        WoodCombat.ModifyPrimaryHit(projectile, target, ref modifiers);
        Main.player[projectile.owner].GetModPlayer<HardOrePlayer>().Modify(projectile, target, ref modifiers);
        PrehardOreCombat.ModifyPrimary(projectile,target,ref modifiers);
        var soul = WoodCombat.FindSoul(Main.player[projectile.owner], projectile.GetGlobalProjectile<SoulSource>().SoulId);
        if (soul!=null && (soul.TraitEnabled((int)projectile.ai[0]) && (int)projectile.ai[0] == ItemID.CopperShortsword || soul.TraitSupports.Any(i => i.type == ItemID.CopperShortsword)) &&
            Vector2.Distance(Main.player[projectile.owner].Center, target.Center) < 180)
            modifiers.FinalDamage *= 1.2f;
    }
    private static WoodBondHit NewBondHit(Projectile projectile,SoulSource source,SoulItem soul,NPC target,int damageDone)=>
        new(Main.player[projectile.owner],soul,source.SourceWeapon,source.HostSlot,source.PrimaryOrdinal,target,damageDone,true);
}
