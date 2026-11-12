using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 固定输入验证生产通道，覆盖去重、来源、免疫、预算与实际引擎修饰器。
internal static class PrehardOreCheck
{
    private static bool Near(float a,float b)=>Math.Abs(a-b)<.001f;
    private static (Player P,SoulItem S,NPC N) Setup(params int[] types)
    {
        foreach(var q in Main.projectile)q.active=false;
        foreach(var n in Main.npc)n.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var p=new Player{whoAmI=0,active=true,position=new(1000,1000)};Main.player[0]=p;p.ResetEffects();p.statLifeMax2=400;
        var s=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        s.Attached=true;s.Cores=63;s.Kills=SoulProgress.All;s.Seals=SoulCurses.All;
        for(int i=0;i<types.Length;i++)s.Hosts[i]=new Item(types[i]);
        p.inventory[0]=s.Item;p.selectedItem=0;s.RefreshStats();
        var target=new NPC();target.SetDefaults(NPCID.Zombie);target.active=true;target.whoAmI=20;
        target.life=target.lifeMax=100000;target.HideStrikeDamage=true;target.Center=p.Center+new Vector2(120,0);Main.npc[20]=target;
        return(p,s,target);
    }
    private static Projectile Blade(Player p,SoulItem s,int slot=0)=>Main.projectile[s.EmitBlade(p,s.Hosts[slot],0,s.Active.Count())];
    private static NPC.HitModifiers Modify(Projectile q,NPC n)
    {var m=n.GetIncomingStrikeModifiers(DamageClass.Melee,1);PrehardOreCombat.ModifyPrimary(q,n,ref m);return m;}
    internal static void Run(Action<bool,string> check)
    {
        check(PrehardOreTypes.All.Count==16&&PrehardOreTypes.All.Select(t=>t.Type).Distinct().Count()==16,"肉前十六剑资料唯一");
        foreach(var trait in PrehardOreTypes.All)
        {
            var (p,s,n)=Setup(trait.Type);
            check(PrehardOreTypes.Enabled(s,trait.Type)&&SoulTraits.All(s).Single(t=>t.Key=="ore-pre-"+trait.Type).Active,"有效主槽激活同源资料 "+trait.Title);
            s.Attached=false;check(!PrehardOreTypes.Enabled(s,trait.Type),"未附着不激活 "+trait.Title);
        }
        var (player,soul,target)=Setup(ItemID.WoodenSword,ItemID.CopperShortsword);
        soul.SupportHosts[0]=new Item(ItemID.IronShortsword);
        check(PrehardOreTypes.Enabled(soul,ItemID.IronShortsword),"有效通用支援激活肉前能力");
        soul.SupportHosts[5]=new Item(ItemID.LeadShortsword);soul.Hosts[10]=new Item(ItemID.SilverShortsword);
        check(!PrehardOreTypes.Enabled(soul,ItemID.LeadShortsword)&&!PrehardOreTypes.Enabled(soul,ItemID.SilverShortsword),"停用支援和旧取回槽不激活");
        soul.SupportHosts[0]=new Item(ItemID.CopperBroadsword);
        check(PrehardOreTypes.Cooldown(soul,45)==43&&PrehardOreTypes.Cooldown(soul,180)==171,"导流冷却向上取整");
        soul.SupportHosts[0]=new Item(ItemID.TinShortsword);
        check(PrehardOreTypes.DotFrames(soul,240)==264&&PrehardOreTypes.DotFrames(soul,470)==480,"延展持续时长及八秒上限");
        soul.SupportHosts[0]=new Item(ItemID.TinBroadsword);
        check(PrehardOreTypes.MarkFrames(soul,180)==216,"保温三秒到三点六秒");
        var marks=new FlyingBladeMarkLedger();marks.Add(0,soul.SoulId,0,10,out _,216);
        check(marks.Display(10).Frames==216&&marks.Layers(0,soul.SoulId,225)==1&&marks.Layers(0,soul.SoulId,226)==0,"印记按扩展时长准确到期");
        VerifyState(check);VerifyModifiers(check);VerifyWood(check);VerifyGuard(check);
        foreach(var q in Main.projectile)q.active=false;
        foreach(var n in Main.npc)n.active=false;
    }
    private static void VerifyState(Action<bool,string> check)
    {
        var state=new PrehardOreState();
        check(state.GrantGuard("A",20,10)&&!state.GrantGuard("A",20,11),"护盾同魂冷却阻止逐击刷新");
        check(state.PreviewAbsorb("B",100,11)==0&&state.PreviewAbsorb("A",100,11)==20&&state.GuardAmount==20,"护盾来源隔离且预览不扣除");
        check(state.Absorb("A",1,11)==0&&state.GuardAmount==20,"一伤害不消费护盾");
        check(state.Absorb("A",10,11)==9&&state.GuardAmount==0,"实际吸收保留一伤害并一次性消耗");
        check(!state.GrantGuard("A",20,189)&&state.GrantGuard("A",20,190),"消费后仍保留同魂冷却边界");
        state.Advance(370);check(state.GuardAmount==0,"护盾三秒到期");
        var a=new BlessingHost("A",0,ItemID.CopperShortsword);var b=a with{Slot=1};var c=a with{Soul="B"};
        check(state.RecordReturn(a,400)&&!state.RecordReturn(a,401),"回火不可重复叠加");
        check(!state.ConsumeReturn(b,401)&&!state.ConsumeReturn(c,401)&&state.ConsumeReturn(a,401)&&!state.ConsumeReturn(a,401),"回火槽位及魂隔离且只消费一次");
        check(!state.RecordReturn(a,519)&&state.RecordReturn(a,520),"回火独立两秒冷却");
        check(!state.ConsumeReturn(a,700),"回火三秒后失效");
        state.Clear();check(state.GrantGuard("A",1,0)&&state.RecordReturn(a,0),"清除生命周期状态后没有旧冷却");
    }
    private static void VerifyModifiers(Action<bool,string> check)
    {
        var (p,s,n)=Setup(ItemID.IronShortsword,ItemID.LeadShortsword,ItemID.SilverShortsword,ItemID.TungstenShortsword,ItemID.LeadBroadsword);
        var q=Blade(p,s);n.knockBackResist=0;var m=Modify(q,n);
        check(Near(m.ArmorPenetration.Value,5)&&Near(m.ScalingArmorPenetration.Value,.05f)&&Near(m.CritDamage.ApplyTo(100),210),"三种引擎穿甲与暴击通道独立合并");
        n.knockBackResist=1;m=Modify(q,n);check(Near(m.ArmorPenetration.Value,3)&&Near(m.Knockback.ApplyTo(100),120),"钨短剑按真实击退抗性切换");
        var contribution=n.GetGlobalNPC<WoodCombat>().Entry(1,s.SoulId);contribution.Time[2]=100;
        check(Near(Modify(q,n).SourceDamage.ApplyTo(100),100),"咬合不借其他玩家弱化");
        contribution=n.GetGlobalNPC<WoodCombat>().Entry(0,s.SoulId);contribution.Time[2]=contribution.Time[4]=100;
        check(Near(Modify(q,n).SourceDamage.ApplyTo(100),106),"双弱化只给一次咬合");
        (p,s,n)=Setup(ItemID.SilverBroadsword,ItemID.CopperShortsword);q=Blade(p,s,1);
        check(q.CritChance==p.GetWeaponCrit(s.Hosts[1])+3,"原生主攻取得精准三点暴击");
        s.Hosts[2]=new Item(ItemID.BluePhaseblade);var hand=p.GetModPlayer<FlyingBladeHand>();hand.Loaded=1;hand.AimOverride=n.Center;
        check(hand.Launch(s)&&Main.projectile.Where(a=>a.active&&a.ModProjectile is FlyingBladeShot).All(a=>a.CritChance==p.GetWeaponCrit(s.Hosts[0])+3),"飞刃主攻取得精准三点暴击");
        (p,s,n)=Setup(ItemID.CopperShortsword,ItemID.PlatinumShortsword,ItemID.PlatinumBroadsword);
        q=Blade(p,s);int childIndex=Projectile.NewProjectile(q.GetSource_FromThis(),n.Center,Vector2.Zero,ProjectileID.EnchantedBeam,100,0,0);
        var child=Main.projectile[childIndex];m=n.GetIncomingStrikeModifiers(DamageClass.Melee,1);PrehardOreCombat.ModifyDerived(child,ref m);
        check(Near(m.SourceDamage.ApplyTo(100),110),"镀锋增强带真实来源的附属弹幕");
        m=n.GetIncomingStrikeModifiers(DamageClass.Melee,1);PrehardOreCombat.ModifyDerived(q,ref m);check(Near(m.SourceDamage.ApplyTo(100),100),"镀锋不增强主攻及其实体剑影");
        n.friendly=true;PrehardOreCombat.DerivedHit(child,n,10);n.friendly=false;
        check(Near(Modify(q,n).SourceDamage.ApplyTo(100),100),"无效友善目标不授予回火");
        PrehardOreCombat.DerivedHit(child,n,10);var other=Blade(p,s,1);
        check(Near(Modify(other,n).SourceDamage.ApplyTo(100),100)&&Near(Modify(q,n).SourceDamage.ApplyTo(100),108)&&Near(Modify(q,n).SourceDamage.ApplyTo(100),100),"附属命中回火只奖励原来源主槽一次");
        child.GetGlobalProjectile<SoulSource>().HostSlot=-1;m=n.GetIncomingStrikeModifiers(DamageClass.Melee,1);PrehardOreCombat.ModifyDerived(child,ref m);
        check(Near(m.SourceDamage.ApplyTo(100),100),"无合法来源的衍生攻击不能冒领奖励");
    }
    private static void VerifyWood(Action<bool,string> check)
    {
        var (p,s,n)=Setup(ItemID.RichMahoganySword,ItemID.AshWoodSword,ItemID.TinShortsword,ItemID.TungstenBroadsword,ItemID.GoldShortsword,ItemID.GoldBroadsword);
        WoodCombat.Apply(n,p,s,100);var state=n.GetGlobalNPC<WoodCombat>().Contributions[(0,s.SoulId)];float strength=s.HostedWood.Strength;
        check(state.Time[3]==264&&state.Time[6]==264&&state.CatalysisApplications==1,"两个合法伤害通道同批只推进一次催化且延展生效");
        check(Near(state.ForgeBonus,.16f)&&Near(state.Poison,3*strength)&&Near(state.Fire,3.5f*strength),"淬毒与众彩合并独立强度通道");
        WoodCombat.Apply(n,p,s,100);check(state.CatalysisApplications==1,"节流命中不能推进催化");
        for(int i=0;i<3;i++){Array.Clear(state.Next);WoodCombat.Apply(n,p,s,100);}
        check(state.CatalysisApplications==0&&Near(state.Poison,3*strength*1.2f)&&Near(state.Fire,3.5f*strength*1.2f),"第四次施加同时增强两个新快照");
        for(int i=0;i<8;i++){Array.Clear(state.Next);WoodCombat.Apply(n,p,s,100);}
        check(Near(state.Poison,3*strength*1.2f),"重复催化不累乘已保存伤害");
        float before=state.Rate;state.Transfers.Add(new(){Rate=10,Frames=60});check(Near(state.Rate,before+10),"肉前矿石不放大转移预算");
        using(var bytes=new MemoryStream())
        {
            n.GetGlobalNPC<WoodCombat>().SendExtraAI(n,default,new BinaryWriter(bytes));bytes.Position=0;
            var remote=new WoodCombat();remote.ReceiveExtraAI(n,default,new BinaryReader(bytes));var copy=remote.Contributions[(0,s.SoulId)];
            check(bytes.Position==bytes.Length&&Near(copy.Rate,state.Rate)&&copy.CatalysisApplications==state.CatalysisApplications,"木质新增快照字段完整网络往返");
        }
        Array.Clear(state.Time);Array.Clear(state.Next);state.CatalysisApplications=3;WoodCombat.Apply(n,p,s,100);
        check(state.CatalysisApplications==1&&Near(state.Poison,3*strength),"自有伤害全部过期后催化重新计数");
        (p,s,n)=Setup(ItemID.RichMahoganySword,ItemID.AshWoodSword,ItemID.GoldShortsword);
        n.buffImmune[BuffID.Poisoned]=n.buffImmune[BuffID.OnFire]=true;WoodCombat.Apply(n,p,s,100);
        state=n.GetGlobalNPC<WoodCombat>().Contributions[(0,s.SoulId)];check(state.CatalysisApplications==0&&state.Time[3]==0&&state.Time[6]==0,"双通道免疫不获得催化次数或持续伤害");
    }
    private static void VerifyGuard(Action<bool,string> check)
    {
        var (p,s,n)=Setup(ItemID.IronBroadsword);var q=Blade(p,s);((SoulBlade)q.ModProjectile).SpecialDamage=100;
        var state=p.GetModPlayer<PrehardOrePlayer>();PrehardOreCombat.PrimaryHit(q,n,10);
        check(state.State.GuardAmount==32&&p.HasBuff(ModContent.BuffType<PrehardOreGuard>()),"实际主攻命中给予生命上限约束的铁护及可见增益");
        var hurt=new Player.HurtModifiers{DamageSource=Terraria.DataStructures.PlayerDeathReason.ByCustomReason(Terraria.Localization.NetworkText.FromLiteral("隔离检查")),HitDirection=1};
        state.ModifyHurt(ref hurt);var info=hurt.ToHurtInfo(20,0,1,0,false);
        check(info.Damage==1&&state.State.GuardAmount==32,"引擎受伤修饰器保留一伤害且预览未消费");
        state.OnHurt(info);check(state.LastGuardBlocked==19&&state.State.GuardAmount==0,"实际受伤后才消费铁护");
        state.State.Clear();PrehardOreCombat.PrimaryHit(q,n,10);s.Hosts[0].TurnToAir();state.PostUpdate();
        check(state.State.GuardAmount==0&&!p.HasBuff(ModContent.BuffType<PrehardOreGuard>()),"取下铁剑同步清除额度与图标");
    }
}
