using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.Utilities;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 四剑候选专项：实际实体剑AI、手蓄飞刃AI与引擎碰撞负责证明派发时机。
internal static class EarlySwordCheck
{
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static int HeadlessText(TextOriginal original,Rectangle area,Color color,string text,bool dramatic,bool dot)=>
        Main.dedServ?100:original(area,color,text,dramatic,dot);
    private static void Clear()
    {foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;}
    internal static (Player Player,SoulItem Soul) Setup(params int[] types)
    {
        Clear();Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;
        Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);
        var player=new Player{whoAmI=0,active=true,position=new Vector2(-1000,-1000),direction=1};
        player.ResetEffects();player.statLifeMax2=player.statLife=400;Main.player[0]=player;
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;soul.LegacyReleased=0;
        for(int i=0;i<types.Length;i++)soul.Hosts[i]=new Item(types[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        Main.screenPosition=Vector2.Zero;Main.mouseX=(int)player.Center.X+300;Main.mouseY=(int)player.Center.Y;
        Main.rand=new UnifiedRandom(20261113);return(player,soul);
    }
    private static NPC Target(Player player,int slot=20,int root=-1)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=slot;npc.active=true;npc.realLife=root;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.knockBackResist=0;npc.HideStrikeDamage=true;
        npc.width=80;npc.height=120;npc.Center=player.Center+new Vector2(120,0);Main.npc[slot]=npc;return npc;
    }
    internal static Projectile Native(Player player,SoulItem soul,int slot=0)
    {
        var p=Main.projectile[soul.EmitBlade(player,soul.Hosts[slot],slot,soul.Active.Count())];
        p.CritChance=37;p.damage=200;((SoulBlade)p.ModProjectile).SpecialDamage=200;
        ((SoulBlade)p.ModProjectile).AI();return p;
    }
    internal static Projectile Flying(Player player,SoulItem soul,int type)
    {
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=soul.Active.Count();hand.AimOverride=player.Center+new Vector2(300,0);
        if(!hand.Launch(soul))throw new Exception("四剑夹具实际Hand.Launch失败");
        var parent=Main.projectile.First(p=>p.active&&p.ModProjectile is FlyingBladeShot&&p.GetGlobalProjectile<SoulSource>().SourceWeapon==type);
        parent.CritChance=37;return parent;
    }
    private static Projectile[] Children(EarlySwordKind kind)=>Main.projectile.Where(p=>p.active&&p.GetGlobalProjectile<EarlySwordPayload>().Kind==kind).ToArray();
    internal static void Hit(Projectile p,NPC npc)
    {
        p.Center=npc.Center;p.localNPCImmunity[npc.whoAmI]=0;npc.immune[p.owner]=0;p.Damage();
    }
    private static void Release(Projectile parent)
    {
        if(parent.ModProjectile is SoulBlade blade)
        {for(int guard=0;blade.MotionPhase<24&&guard<80;guard++)blade.AI();}
        else for(int i=0;i<FlyingBladeShot.LaunchEaseFrames;i++){parent.ModProjectile.AI();parent.position+=parent.velocity;}
    }
    private static void Trigger(Projectile parent,EarlySwordRule rule,Player player)
    {if(rule.Release)Release(parent);else Hit(parent,Target(player));}
    internal static void Run(Action<bool,string> check)
    {
        var oldRand=Main.rand;var oldView=Main.GameViewMatrix;var oldOwner=Main.player[0];
        int oldMode=Main.netMode,oldMy=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY;var oldScreen=Main.screenPosition;
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(EarlySwordCheck).GetMethod(nameof(HeadlessText),BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            foreach(var rule in EarlySwordRules.All){Own(check,rule,false);Own(check,rule,true);Supports(check,rule);State(check,rule);Disabled(check,rule);}
            CactusTargets(check);VolcanoTargets(check);
        }
        finally
        {Clear();Main.rand=oldRand;Main.GameViewMatrix=oldView;Main.player[0]=oldOwner;Main.netMode=oldMode;Main.myPlayer=oldMy;Main.mouseX=oldX;Main.mouseY=oldY;Main.screenPosition=oldScreen;}
    }
    private static void Own(Action<bool,string> check,EarlySwordRule rule,bool flying)
    {
        int[] hosts=flying?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,rule.Type]:[rule.Type];
        var (player,soul)=Setup(hosts);var parent=flying?Flying(player,soul,rule.Type):Native(player,soul);
        string label=rule.Kind+(flying?"飞刃":"实体剑");
        check(Children(rule.Kind).Length==0,"释放节点或首次碰撞前没有衍生："+label);
        if(rule.Release)
        {
            if(flying)
            {for(int i=0;i<5;i++){parent.ModProjectile.AI();parent.position+=parent.velocity;}check(Children(rule.Kind).Length==0,"五帧内飞刃尚未释放："+label);parent.ModProjectile.AI();}
            else
            {
                var blade=(SoulBlade)parent.ModProjectile;bool beforeRelease=true;
                while(blade.MotionPhase<24)
                {float before=blade.MotionPhase;blade.AI();if(blade.MotionPhase<24)beforeRelease&=Children(rule.Kind).Length==0;if(blade.MotionPhase<=before)throw new Exception("实体剑阶段未前进");}
                check(beforeRelease,"实体剑阶段24之前未释放："+label);
            }
        }
        else {var npc=Target(player);int hp=npc.life;Hit(parent,npc);check(npc.life<hp,"实际主攻Damage命中产生首击："+label);}
        var shots=Children(rule.Kind);check(shots.Length==rule.OwnCount,"实际入口生成自身规定数量："+label);
        int expected=Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*rule.OwnPower));
        check(shots.All(p=>p.damage==expected&&p.CritChance==37&&p.DamageType==DamageClass.Melee),"伤害快照、暴击和近战类别正确："+label);
        var source=parent.GetGlobalProjectile<SoulSource>();
        check(source.HostSlot==(flying?4:0)&&source.PrimaryOrdinal==(flying?4:0),"父体真实槽位没有按发射节点改写："+label);
        check(shots.All(p=>{var s=p.GetGlobalProjectile<SoulSource>();return s.SoulId==soul.SoulId&&s.SourceWeapon==rule.Type&&s.HostSlot==source.HostSlot&&s.PrimaryOrdinal==source.PrimaryOrdinal&&!SoulPrimaryCombat.IsPrimary(p);}),"衍生继承真实主槽且不成为新主攻："+label);
        check(shots.All(p=>p.usesLocalNPCImmunity&&p.localNPCHitCooldown==-1&&!p.usesIDStaticNPCImmunity&&p.timeLeft<=rule.Life),"衍生局部免疫和寿命受规则约束："+label);
        if(rule.Kind==EarlySwordKind.Ice)check(shots.All(p=>p.type==ProjectileID.IceBolt&&Math.Abs(p.velocity.Length()-new Item(ItemID.IceBlade).shootSpeed)<.001f),"实际冰箭使用原版类型与武器速度："+label);
        if(rule.Kind==EarlySwordKind.Grass)check(shots.All(p=>p.type==ProjectileID.BladeOfGrass&&Math.Abs(p.ai[0])==EarlySwordRules.GrassCurve&&p.ai[1]==EarlySwordRules.GrassAiLength&&Math.Abs(p.velocity.Length()-EarlySwordRules.GrassSpeed)<.001f),"实际草叶使用原版类型及弯曲AI参数："+label);
        if(rule.Kind==EarlySwordKind.Cactus)check(shots.All(p=>p.ModProjectile is EarlyCactusNeedle&&p.tileCollide&&Math.Abs(p.velocity.Length()-EarlySwordRules.NeedleSpeed)<.001f),"棘刺使用短距直线实体："+label);
        if(rule.Kind==EarlySwordKind.Volcano)check(shots.All(p=>p.type==ProjectileID.Volcano&&p.ai[0]==0&&p.ai[1]==EarlySwordRules.VolcanoAiScale),"火山使用原版爆裂与尺度AI："+label);
        RoundTrip(check,shots[0],rule,player);
        // 清掉提供者冷却，隔离验证同一主攻自身的一次预算，避免仅由共享冷却掩盖重复派发。
        player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();
        if(rule.Release)for(int i=0;i<8;i++)parent.ModProjectile.AI();
        else {foreach(var n in Main.npc)n.active=false;Hit(parent,Target(player,21));}
        check(Children(rule.Kind).Length==shots.Length,"同一弹体后续AI或新主体命中不重复派发："+label);
    }
    private static void Supports(Action<bool,string> check,EarlySwordRule rule)
    {
        var (player,soul)=Setup(ItemID.WoodenSword);soul.SupportHosts[0]=new Item(rule.Type);soul.RefreshStats();
        check(soul.TraitSupports.Any(i=>i.type==rule.Type),"提供武器确为已生效支援："+rule.Kind);
        var parent=Native(player,soul);Trigger(parent,rule,player);var children=Children(rule.Kind);
        check(children.Length==rule.SupportCount&&children.All(p=>p.damage==Math.Max(1,(int)(200*rule.SupportPower))),"支援按较低份额和规定数量生成："+rule.Kind);
        check(children.All(p=>p.GetGlobalProjectile<SoulSource>().SourceWeapon==ItemID.WoodenSword&&p.GetGlobalProjectile<SoulSource>().HostSlot==0),"支援射弹来源保留实际发射主剑而非提供者："+rule.Kind);
        foreach(var n in Main.npc)n.active=false;
        Trigger(Native(player,soul),rule,player);check(Children(rule.Kind).Length==children.Length,"同魂同提供者的不同主攻共享冷却："+rule.Kind);
        soul.Hosts[1]=soul.SupportHosts[0];soul.SupportHosts[0]=new Item();soul.RefreshStats();
        foreach(var n in Main.npc)n.active=false;
        Trigger(Native(player,soul,1),rule,player);check(Children(rule.Kind).Length==children.Length,"支援转为主槽不能绕过已生效90帧提供者门："+rule.Kind);
        (player,soul)=Setup(ItemID.BluePhaseblade);soul.SupportHosts[4]=new Item(rule.Type);soul.RefreshStats();
        check(!soul.TraitSupports.Any(i=>i.type==rule.Type),"暂停支援仍在存储但没有进入有效支援："+rule.Kind);
        Trigger(Native(player,soul),rule,player);check(Children(rule.Kind).Length==0,"暂停支援不提供四剑能力："+rule.Kind);
    }
    private static void State(Action<bool,string> check,EarlySwordRule rule)
    {
        var (player,soul)=Setup(rule.Type);var state=player.GetModPlayer<SoulWeaponProcState>();ulong start=Main.GameUpdateCount+1000;
        var support=new EarlySwordProvider(rule,true);var own=new EarlySwordProvider(rule,false);
        check(support.Cooldown==90&&support.Power<own.Power,"支援实值为90帧且份额低于自身："+rule.Kind);
        check(state.Ready(soul,support.Rule.Type,support.Cooldown,start),"支援冷却首次可用："+rule.Kind);
        check(!state.Ready(soul,support.Rule.Type,support.Cooldown,start+89),"89帧尚不可再次提供："+rule.Kind);
        check(state.Ready(soul,support.Rule.Type,support.Cooldown,start+90),"90帧精确边界允许再次提供："+rule.Kind);
        check(!state.Ready(soul,own.Rule.Type,own.Cooldown,start+90),"同提供者的主槽和支援共用键："+rule.Kind);
        player.inventory[1]=new Item(ItemID.IronBroadsword);player.selectedItem=1;state.PostUpdate();player.selectedItem=0;
        check(!state.Ready(soul,own.Rule.Type,own.Cooldown,start+91),"短暂换持物不会清掉原魂未过期门："+rule.Kind);
        var other=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        check(state.Ready(other,own.Rule.Type,own.Cooldown,start+91),"另一真实魂身份不借用前魂冷却："+rule.Kind);
        state.OnEnterWorld();check(state.Ready(soul,own.Rule.Type,own.Cooldown,start)&&!state.Ready(soul,own.Rule.Type,own.Cooldown,start+(ulong)own.Cooldown-1)&&state.Ready(soul,own.Rule.Type,own.Cooldown,start+(ulong)own.Cooldown),"自身冷却也严格遵守规则边界："+rule.Kind);
    }
    private static void Disabled(Action<bool,string> check,EarlySwordRule rule)
    {
        foreach(bool flying in new[]{false,true})
        {
            int[] hosts=flying?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,rule.Type]:[rule.Type];
            var (player,soul)=Setup(hosts);var p=flying?Flying(player,soul,rule.Type):Native(player,soul);
            if(p.ModProjectile is SoulBlade native)native.ThinbladeDisabled=true;
            else
            {
                var shot=(FlyingBladeShot)p.ModProjectile;using var data=new MemoryStream();shot.SendExtraAI(new BinaryWriter(data));var bytes=FlyingBirthCheck.ReplaceBirth(data.ToArray(),new(shot.Birth.Offset,true));
                using var incoming=new MemoryStream(bytes);shot.ReceiveExtraAI(new BinaryReader(incoming));
            }
            Trigger(p,rule,player);check(Children(rule.Kind).Length==0,"实际AI/碰撞路径中的残缺父体不触发四剑："+rule.Kind+(flying?"飞刃":"实体剑"));
        }
    }
    private static void RoundTrip(Action<bool,string> check,Projectile p,EarlySwordRule rule,Player player)
    {
        var copy=new Projectile();copy.SetDefaults(p.type);copy.owner=p.owner;copy.CritChance=0;
        using var bytes=new MemoryStream();var payload=p.GetGlobalProjectile<EarlySwordPayload>();payload.SendExtraAI(p,null,new BinaryWriter(bytes));bytes.Position=0;
        var received=copy.GetGlobalProjectile<EarlySwordPayload>();received.ReceiveExtraAI(copy,null,new BinaryReader(bytes));
        check(bytes.Position==bytes.Length&&received.Kind==rule.Kind&&copy.CritChance==p.CritChance,"Payload种类/暴击精确往返："+rule.Kind);
        check(copy.DamageType==DamageClass.Melee&&copy.usesLocalNPCImmunity&&copy.localNPCHitCooldown==-1&&!copy.usesIDStaticNPCImmunity,"Payload接收端恢复近战与独立免疫："+rule.Kind);
        if(rule.Kind==EarlySwordKind.Cactus)
        {var original=Main.npc[20];check(received.CanHitNPC(copy,original)==false,"原主目标主体排除随ExtraAI往返");}
    }
    private static void CactusTargets(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.CactusSword);var parent=Native(player,soul);var original=Target(player);Hit(parent,original);
        var needle=Children(EarlySwordKind.Cactus)[0];int life=original.life;Hit(needle,original);
        check(original.life==life&&needle.active,"棘刺实际Damage跳过原主目标且未花掉单穿透");
        foreach(var n in Main.npc)n.active=false;original.active=true;original.Center+=new Vector2(1000,0);
        var segment=Target(player,21,20);int rootLife=original.life,segmentLife=segment.life;Hit(needle,segment);
        check(original.life==rootLife&&segment.life==segmentLife&&needle.active,"棘刺实际Damage也排除原主目标的蠕虫段");
        segment.active=false;original.active=false;var next=Target(player,22);life=next.life;Hit(needle,next);
        check(next.life<life,"跳过原主体后另一个敌人实际扣血");
        check(!needle.active||needle.penetrate==0,"棘刺合法命中遵守单次穿透");
    }
    private static void VolcanoTargets(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.FieryGreatsword);var parent=Native(player,soul);Hit(parent,Target(player));
        var eruption=Children(EarlySwordKind.Volcano)[0];foreach(var n in Main.npc)n.active=false;
        var first=Target(player,30);int life=first.life;Hit(eruption,first);check(first.life<life,"火山爆裂实际命中第一个主体");
        first.Center+=new Vector2(1000,0);var segment=Target(player,31,30);int rootLife=first.life,segmentLife=segment.life;Hit(eruption,segment);
        check(first.life==rootLife&&segment.life==segmentLife,"同根蠕虫段不产生第二份火山伤害");segment.active=false;first.active=false;
        var second=Target(player,32);life=second.life;Hit(eruption,second);check(second.life<life,"重复根未多占名额，第二个主体仍实际受伤");second.active=false;
        var third=Target(player,33);life=third.life;Hit(eruption,third);check(third.life<life,"火山第三个不同主体实际受伤");third.active=false;
        var fourth=Target(player,34);life=fourth.life;Hit(eruption,fourth);check(fourth.life==life,"火山第四个不同主体被上限挡住");
    }
}
