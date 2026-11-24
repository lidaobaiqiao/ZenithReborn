using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 三剑实际实体/飞刃释放、原生弹体与合流隔离检查；不将受控帧、直接Damage冒充多人。
internal static class MainlineSwordCheck
{
    private static readonly FieldInfo Clock=typeof(Main).GetField("_gameUpdateCount",BindingFlags.NonPublic|BindingFlags.Static);
    private static readonly MethodInfo NpcSpawn=typeof(NPCLoader).GetMethod("OnSpawn",BindingFlags.NonPublic|BindingFlags.Static,
        null,[typeof(NPC),typeof(IEntitySource)],null);
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static int HeadlessText(TextOriginal original,Rectangle area,Color color,string text,bool dramatic,bool dot)=>
        Main.dedServ?100:original(area,color,text,dramatic,dot);
    private static bool Near(float a,float b)=>Math.Abs(a-b)<.002f;
    private static MainlineSwordPayload Payload(Projectile p)=>p.GetGlobalProjectile<MainlineSwordPayload>();
    private static Projectile[] Children()=>Main.projectile.Where(p=>p.active&&MainlineSwordRules.UsesNativeType(p.type)&&
        Payload(p).Role!=MainlineSwordRole.None).ToArray();
    private static Projectile Child(MainlineSwordRole role)=>Children().Single(p=>Payload(p).Role==role);
    private static void Release(Projectile parent)
    {
        if(parent.ModProjectile is SoulBlade blade)
        {
            for(int i=0;blade.MotionPhase<24&&i<80;i++)blade.AI();
            if(blade.MotionPhase<24)throw new Exception("实体剑释放阶段未到达");
        }
        else if(parent.ModProjectile is FlyingBladeShot)
            for(int i=0;i<FlyingBladeShot.LaunchEaseFrames;i++){parent.ModProjectile.AI();parent.position+=parent.velocity;}
        else throw new Exception("不是实体剑或飞刃");
    }
    private static void Step(Projectile p)
    {
        Clock.SetValue(null,unchecked((uint)Clock.GetValue(null)+1u));
        p.Update(p.whoAmI);
    }
    private static NPC Target(Vector2 center,int slot,int root=-1)
    {
        var n=new NPC();n.SetDefaults(NPCID.Zombie);n.whoAmI=slot;n.active=true;n.realLife=root;
        n.life=n.lifeMax=1000000;n.defense=0;n.noGravity=n.noTileCollide=true;n.knockBackResist=0;n.HideStrikeDamage=true;
        n.width=n.height=30;n.Center=center;Main.npc[slot]=n;
        NpcSpawn.Invoke(null,[n,new EntitySource_Misc("主线剑检查目标")]);return n;
    }
    private static Vector2 Contact(Projectile p)=>p.Center+(p.rotation+(p.aiStyle==190?MathHelper.TwoPi/25*p.ai[0]:0)).ToRotationVector2()*40;
    private static void RemoveChildren(){foreach(var p in Children())p.active=false;}
    private static Projectile Native(Player player,SoulItem soul,int slot=0)=>EarlySwordCheck.Native(player,soul,slot);
    private static (Player Player,SoulItem Soul) Setup(params int[] hosts)
    {
        var result=EarlySwordCheck.Setup(hosts);
        // 原版 Projectile.Update 会回收世界外的弹体，真实更新夹具必须位于有效地图范围。
        result.Player.position=new Vector2(1000,1000);
        Main.mouseX=(int)result.Player.Center.X+300;Main.mouseY=(int)result.Player.Center.Y;
        return result;
    }
    private static (Player Player,SoulItem Soul,Projectile Parent,Projectile Core) Core()
    {
        var (player,soul)=Setup(ItemID.TerraBlade,ItemID.TrueNightsEdge,ItemID.TrueExcalibur);
        var parent=Native(player,soul);Release(parent);return(player,soul,parent,Child(MainlineSwordRole.TerraCore));
    }
    internal static void Run(Action<bool,string> check)
    {
        var players=Main.player;var projectiles=Main.projectile;var npcs=Main.npc;var identity=Main.projectileIdentity;
        var dust=Main.dust;var gore=Main.gore;var combatText=Main.combatText;var rand=Main.rand;
        var view=Main.GameViewMatrix;var screen=Main.screenPosition;int mode=Main.netMode,my=Main.myPlayer,x=Main.mouseX,y=Main.mouseY,loop=Main.ProjectileUpdateLoopIndex;
        bool menu=Main.gameMenu;object oldClock=Clock?.GetValue(null);
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(MainlineSwordCheck).GetMethod(nameof(HeadlessText),BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            if(Clock?.FieldType!=typeof(uint)||NpcSpawn==null)throw new InvalidOperationException("主线剑检查需要当前引擎帧钟与NPC出生入口");
            Main.player=Enumerable.Range(0,players.Length).Select(_=>new Player()).ToArray();
            Main.projectile=Enumerable.Range(0,projectiles.Length).Select(_=>new Projectile()).ToArray();
            Main.npc=Enumerable.Range(0,npcs.Length).Select(_=>new NPC()).ToArray();
            Main.projectileIdentity=new int[identity.GetLength(0),identity.GetLength(1)];
            Main.dust=Enumerable.Range(0,dust.Length).Select(_=>new Dust()).ToArray();
            Main.gore=Enumerable.Range(0,gore.Length).Select(_=>new Gore()).ToArray();
            Main.combatText=Enumerable.Range(0,combatText.Length).Select(_=>new CombatText()).ToArray();
            Main.gameMenu=false;Main.ProjectileUpdateLoopIndex=-1;
            foreach(int type in new[]{ItemID.NightsEdge,ItemID.TrueNightsEdge,ItemID.TrueExcalibur,ItemID.TerraBlade})
            {Own(check,type,false);Own(check,type,true);Support(check,type);}
            Prefixes(check);Direction(check);Disabled(check);DuskDamage(check);DuskMixed(check);TerraDamage(check);Confluence(check);EchoDirection(check);Packet(check);
        }
        finally
        {
            Main.player=players;Main.projectile=projectiles;Main.npc=npcs;Main.projectileIdentity=identity;
            Main.dust=dust;Main.gore=gore;Main.combatText=combatText;Main.rand=rand;Main.GameViewMatrix=view;Main.screenPosition=screen;
            Main.netMode=mode;Main.myPlayer=my;Main.mouseX=x;Main.mouseY=y;Main.gameMenu=menu;Main.ProjectileUpdateLoopIndex=loop;
            if(Clock!=null&&oldClock!=null)Clock.SetValue(null,oldClock);
        }
    }
    private static void Own(Action<bool,string> check,int type,bool flying)
    {
        int[] hosts=flying?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,type]:[type];
        var (player,soul)=Setup(hosts);var parent=flying?EarlySwordCheck.Flying(player,soul,type):Native(player,soul);
        int basis=SoulPrimaryCombat.SpecialDamage(parent);string label=type+(flying?"飞刃":"实体");
        check(Children().Length==0,"真实释放节点前无主线衍生："+label);
        Release(parent);var children=Children();
        MainlineSwordRole[] expected=type==ItemID.NightsEdge?[MainlineSwordRole.DuskArc]:type==ItemID.TrueNightsEdge?[MainlineSwordRole.NightArc,MainlineSwordRole.NightSpin]:
            type==ItemID.TrueExcalibur?[MainlineSwordRole.DayArc,MainlineSwordRole.DayVisual]:[MainlineSwordRole.TerraCore];
        check(children.Select(p=>Payload(p).Role).OrderBy(r=>r).SequenceEqual(expected.OrderBy(r=>r)),"真实主攻AI释放完整且唯一的原生包："+label);
        var source=parent.GetGlobalProjectile<SoulSource>();
        check(children.All(p=>{var a=Payload(p);var s=p.GetGlobalProjectile<SoulSource>();int d=a.Role==MainlineSwordRole.DayVisual?0:Math.Max(1,(int)(basis*MainlineSwordRules.Power(a.Role,false)));
            return p.type==MainlineSwordRules.NativeType(a.Role)&&p.damage==d&&a.Basis==basis&&!a.Support&&p.CritChance==parent.CritChance&&
                s.SoulId==source.SoulId&&s.SourceWeapon==type&&s.HostSlot==source.HostSlot&&s.PrimaryOrdinal==source.PrimaryOrdinal&&!SoulPrimaryCombat.IsPrimary(p);}),
            "自身包沿真实主槽、原始D、暴击及无递归来源："+label);
        check(children.All(p=>p.usesLocalNPCImmunity&&p.localNPCHitCooldown==-1&&!p.usesOwnerMeleeHitCD&&!p.usesIDStaticNPCImmunity),"附属不占原玩家近战冷却："+label);
        check(children.Where(p=>Payload(p).Role==MainlineSwordRole.DayVisual).All(p=>p.damage==0&&!p.friendly&&Payload(p).CanDamage(p)==false),"辅助金弧严格零伤且不能命中："+label);
        check(children.All(p=>p.ai[2]>0&&float.IsFinite(p.ai[2]))&&children.Where(p=>p.type==985).All(p=>p.ai[1]==18&&Near(p.velocity.Length(),60)),"原生AI尺寸与泰拉时长/60速度出生即有效："+label);
        if(type==ItemID.TrueExcalibur)
        {
            var visual=children.Single(p=>Payload(p).Role==MainlineSwordRole.DayVisual);Step(visual);
            var target=Target(Contact(visual),20);int hp=target.life;visual.Damage();
            check(target.life==hp&&Payload(visual).TargetsHit==0,"零伤辅助金弧推进原生AI后真实Damage仍不扣血、不占主体预算："+label);
            target.active=false;
        }
        var remaining=Children().Select(p=>(p.whoAmI,p.identity)).ToHashSet();
        player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();
        for(int i=0;i<8&&parent.active;i++)parent.ModProjectile.AI();
        check(Children().All(p=>remaining.Contains((p.whoAmI,p.identity))),"同一主攻后续AI不重复释放："+label);
    }
    private static void Support(Action<bool,string> check,int type)
    {
        var (player,soul)=Setup(ItemID.WoodenSword);soul.SupportHosts[0]=new Item(type);soul.RefreshStats();
        check(soul.TraitSupports.Any(i=>i.type==type),"提供者是已生效支援："+type);
        var parent=Native(player,soul);Release(parent);var children=Children();
        check(children.Length==(type is ItemID.TerraBlade or ItemID.NightsEdge?1:2)&&children.All(p=>Payload(p).Support),"支援按单次预算生成完整原生包："+type);
        check(children.All(p=>{var a=Payload(p);var s=p.GetGlobalProjectile<SoulSource>();int d=a.Role==MainlineSwordRole.DayVisual?0:Math.Max(1,(int)(200*MainlineSwordRules.Power(a.Role,true)));
            return p.damage==d&&s.SourceWeapon==ItemID.WoodenSword&&s.HostSlot==0&&s.PrimaryOrdinal==0&&p.CritChance==37;}),"支援份额继承真实木剑D与来源："+type);
        var second=Native(player,soul);Release(second);check(Children().Length==children.Length,"同魂同提供者跨主攻共用冷却："+type);
        (player,soul)=Setup(ItemID.BluePhaseblade);soul.SupportHosts[4]=new Item(type);soul.RefreshStats();
        check(!soul.TraitSupports.Any(i=>i.type==type),"暂停槽未冒充有效支援："+type);
        parent=Native(player,soul);Release(parent);check(Children().Length==0,"暂停支援不派发主线能力："+type);
    }
    private static void Prefixes(Action<bool,string> check)
    {
        foreach(bool reverse in new[]{false,true})
        {
            var (player,soul)=Setup(ItemID.TrueNightsEdge,ItemID.TrueNightsEdge);
            int large=reverse?1:0,light=1-large;
            if(!soul.Hosts[large].Prefix(PrefixID.Massive)||!soul.Hosts[light].Prefix(PrefixID.Light))throw new Exception("未取得实际不同前缀");
            soul.RefreshStats();
            foreach(int slot in new[]{0,1})
            {
                var item=soul.Hosts[slot];var parent=Native(player,soul,slot);Release(parent);
                var arc=Child(MainlineSwordRole.NightArc);float expected=player.GetAdjustedItemScale(item)*(1+player.GetModPlayer<EnvironmentPlayer>().Stat("Size"));
                int duration=Math.Clamp(CombinedHooks.TotalAnimationTime(item.useAnimation,player,item),4,120);
                check(Near(arc.ai[2],expected)&&arc.ai[1]==duration&&parent.GetGlobalProjectile<SoulSource>().HostSlot==slot,
                    "同类型不同前缀按真实主槽快照尺寸/挥斩时长："+reverse+"/"+slot);
                parent.active=false;RemoveChildren();player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();
            }
        }
    }
    private static void Direction(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.TerraBlade);player.gravDir=-1;
        var parent=Native(player,soul);parent.Center=player.Center+new Vector2(500,0);
        MainlineSwordSpecial.Release(parent,player.Center+new Vector2(100,0));var core=Child(MainlineSwordRole.TerraCore);
        check(core.velocity.X<0&&Near(core.ai[0],-player.gravDir)&&Near(core.velocity.Length(),60),"出刃点越过选点时实际剑气回指目标，朝向与反转重力一致");
    }
    private static void Disabled(Action<bool,string> check)
    {
        foreach(int sword in new[]{ItemID.NightsEdge,ItemID.TerraBlade})
        foreach(bool flying in new[]{false,true})
        foreach(bool retired in new[]{false,true})
        {
            int[] hosts=flying?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,sword]:[sword];
            var (player,soul)=Setup(hosts);var parent=flying?EarlySwordCheck.Flying(player,soul,sword):Native(player,soul);
            if(parent.ModProjectile is SoulBlade primaryBlade)
            {if(retired)primaryBlade.Retire();else primaryBlade.ThinbladeDisabled=true;}
            else
            {
                var blade=(FlyingBladeShot)parent.ModProjectile;
                if(retired)blade.Retire();
                else
                {
                    using var packet=new MemoryStream();blade.SendExtraAI(new BinaryWriter(packet));
                    byte[] disabled=FlyingBirthCheck.ReplaceBirth(packet.ToArray(),new FlyingBladeBirth(blade.Birth.Offset,true));
                    using var incoming=new MemoryStream(disabled);blade.ReceiveExtraAI(new BinaryReader(incoming));
                }
            }
            if(flying)for(int i=0;i<8&&parent.active;i++)parent.ModProjectile.AI();
            else
            {
                var blade=(SoulBlade)parent.ModProjectile;
                for(int i=0;i<80&&parent.active&&blade.MotionPhase<26;i++)blade.AI();
            }
            check(Children().Length==0,"残缺或退场实际主攻不触发主线能力："+sword+"/"+flying+"/"+retired);
        }
    }
    private static void DuskMixed(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.TrueNightsEdge,ItemID.WoodenSword);
        soul.SupportHosts[0]=new Item(ItemID.NightsEdge);soul.RefreshStats();
        var parent=Native(player,soul);Release(parent);var children=Children();
        check(children.Count(p=>Payload(p).Role==MainlineSwordRole.DuskArc)==1&&
            children.Count(p=>Payload(p).Role is MainlineSwordRole.NightArc or MainlineSwordRole.NightSpin)==2,
            "真永夜主攻与永夜支援并存时各自释放一次");
        check(children.All(p=>p.GetGlobalProjectile<SoulSource>().SourceWeapon==ItemID.TrueNightsEdge&&
            p.GetGlobalProjectile<SoulSource>().HostSlot==0&&Payload(p).Support==(Payload(p).Role==MainlineSwordRole.DuskArc)&&
            !SoulPrimaryCombat.IsPrimary(p)),"混编衍生保留真实主槽及独立支援身份，不冒充主攻");
    }
    private static void DuskDamage(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.NightsEdge);player.itemAnimation=player.itemAnimationMax=32;
        var parent=Native(player,soul);Release(parent);var arc=Child(MainlineSwordRole.DuskArc);Step(arc);
        check(arc.active&&arc.scale>0,"永夜护弧执行原生AI后仍具备有效尺寸");
        for(int i=0;i<3;i++)
        {
            var npc=Target(Contact(arc),20+i);int before=npc.life;arc.Damage();
            check(i<2?npc.life<before:npc.life==before,"永夜护弧按不同主体限制真实命中："+i);
            if(i==0)
            {
                var segment=Target(Contact(arc),40,20);int segmentLife=segment.life;arc.Damage();
                check(segment.life==segmentLife&&Payload(arc).TargetsHit==1,"永夜护弧拒绝同主体其他分节重复计数");
                segment.active=false;
            }
            npc.active=false;
        }
        check(Payload(arc).TargetsHit==2,"永夜护弧命中预算与两个实际主体一致");
        using var packet=new MemoryStream();Payload(arc).SendExtraAI(arc,null,new BinaryWriter(packet));packet.Position=0;
        var remote=new Projectile();remote.SetDefaults(arc.type);remote.owner=arc.owner;
        Payload(remote).ReceiveExtraAI(remote,null,new BinaryReader(packet));
        check(Payload(remote).Role==MainlineSwordRole.DuskArc&&Payload(remote).Basis==Payload(arc).Basis&&remote.usesLocalNPCImmunity,
            "永夜护弧首包保留独立角色、原始伤害和局部免疫");
    }
    private static void TerraDamage(Action<bool,string> check)
    {
        var setup=Core();var core=setup.Core;int starting=core.damage;Step(core);
        check(core.active&&core.scale>0&&core.ai[1]==18&&core.ai[2]>0,"真实985首次Update产生非零尺寸，完整参数没有丢失");
        var first=Target(Contact(core),20);int hp=first.life;core.Damage();
        check(first.life<hp&&core.damage==(int)(starting*.75f)&&Payload(core).TargetsHit==1,"实际985命中首个主体并按原版衰减后续伤害");
        hp=first.life;core.Damage();check(first.life==hp&&Payload(core).TargetsHit==1,"同一目标的真实局部免疫阻止重复命中");
        var part=Target(Contact(core),21,20);hp=part.life;core.Damage();check(part.life==hp&&Payload(core).TargetsHit==1,"同一主体其他分节不重复计数");part.active=false;first.active=false;
        var second=Target(Contact(core),22);hp=second.life;core.Damage();check(second.life<hp&&Payload(core).TargetsHit==2,"第二主体可真实命中");second.active=false;
        var third=Target(Contact(core),23);hp=third.life;core.Damage();check(third.life<hp&&Payload(core).TargetsHit==3,"第三主体可真实命中");third.active=false;
        var fourth=Target(Contact(core),24);hp=fourth.life;core.Damage();check(fourth.life==hp&&Payload(core).TargetsHit==3,"第四主体被真实命中预算拒绝");
        fourth.active=false;int frames=1;while(core.active&&frames<60){Step(core);frames++;}
        check(!core.active&&frames<=37&&frames>8,"真实985完成有限生命周期，更新次数="+frames);
    }
    private static void Confluence(Action<bool,string> check)
    {
        var s=Core();var p=s.Core;var data=Payload(p);check(data.Confluence.Enabled&&!data.Support,"双真有效寄宿时实际泰拉核心在出生授权合流");
        for(int i=0;i<7;i++)Step(p);
        check(Children().Count(q=>Payload(q).Role==MainlineSwordRole.TerraEcho)==0&&data.Confluence.Age==7,"真实Update前7帧不分裂");
        Step(p);var echoes=Children().Where(q=>Payload(q).Role==MainlineSwordRole.TerraEcho).ToArray();
        check(echoes.Length==2&&data.Confluence.Spent&&echoes.All(q=>q.damage==Math.Max(1,(int)(data.Basis*MainlineSwordRules.EchoOwnPower))),"第8帧仅有两道原出生D余波");
        check(echoes.All(q=>q.GetGlobalProjectile<SoulSource>().SoulId==s.Soul.SoulId&&q.GetGlobalProjectile<SoulSource>().SourceWeapon==ItemID.TerraBlade&&
            q.GetGlobalProjectile<SoulSource>().HostSlot==0&&q.CritChance==p.CritChance&&q.ai[1]==18&&q.ai[2]==p.ai[2]),"余波首包继承真实泰拉主槽、暴击与原生参数");
        foreach(var q in echoes)for(int i=0;i<9&&q.active;i++)Step(q);
        check(Children().Count(q=>Payload(q).Role==MainlineSwordRole.TerraEcho)<=2,"余波推进超过8帧仍不递归生成");
        foreach(string invalid in new[]{"撤下真剑","换魂","撞墙","旁观端"})
        {
            s=Core();p=s.Core;data=Payload(p);for(int i=0;i<7;i++)Step(p);
            if(invalid=="撤下真剑"){s.Soul.Hosts[1].TurnToAir();s.Soul.RefreshStats();}
            else if(invalid=="换魂"){s.Player.inventory[1]=new Item(ItemID.WoodenSword);s.Player.selectedItem=1;}
            else if(invalid=="撞墙")p.localAI[1]=1;
            else {Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=1;Main.player[1]=new Player{whoAmI=1,active=true};}
            // 直接调用载荷的生产PostAI验证失败后不会迟补；其余正例使用真实Update。
            data.PostAI(p);check(data.Confluence.Spent&&Children().All(q=>Payload(q).Role!=MainlineSwordRole.TerraEcho),"第8帧失效不生成余波："+invalid);
            if(invalid=="撤下真剑"){s.Soul.Hosts[1]=new Item(ItemID.TrueNightsEdge);s.Soul.RefreshStats();}
            if(invalid=="换魂")s.Player.selectedItem=0;
            Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
            data.PostAI(p);check(Children().All(q=>Payload(q).Role!=MainlineSwordRole.TerraEcho),"失效尝试恢复后不迟补："+invalid);
        }
        var (player,soul)=Setup(ItemID.TerraBlade,ItemID.TrueNightsEdge);soul.SupportHosts[4]=new Item(ItemID.TrueExcalibur);soul.RefreshStats();
        var parent=Native(player,soul);Release(parent);p=Child(MainlineSwordRole.TerraCore);
        check(!soul.TraitSupports.Any(i=>i.type==ItemID.TrueExcalibur)&&!Payload(p).Confluence.Enabled,"暂停支援的真剑不能授权合流");
        for(int i=0;i<9&&p.active;i++)Step(p);check(Children().All(q=>Payload(q).Role!=MainlineSwordRole.TerraEcho),"未授权核心不能生成余波");
        (player,soul)=Setup(ItemID.WoodenSword,ItemID.BorealWoodSword,ItemID.RichMahoganySword,ItemID.EbonwoodSword);
        soul.SupportHosts[0]=new Item(ItemID.TerraBlade);soul.SupportHosts[1]=new Item(ItemID.TrueNightsEdge);soul.SupportHosts[2]=new Item(ItemID.TrueExcalibur);soul.RefreshStats();
        check(soul.TraitSupports.Count()>=3&&MainlineSwordRules.HasConfluence(soul),"三把主线剑均是实际生效支援");
        parent=Native(player,soul);Release(parent);p=Child(MainlineSwordRole.TerraCore);
        check(Payload(p).Support&&!Payload(p).Confluence.Enabled,"泰拉支援借给其他主剑不能触发合流");
        for(int i=0;i<9&&p.active;i++)Step(p);check(Children().All(q=>Payload(q).Role!=MainlineSwordRole.TerraEcho),"支援泰拉推进8帧仍无余波");
    }
    private static void EchoDirection(Action<bool,string> check)
    {
        foreach(float gravity in new[]{1f,-1f})
        foreach(float horizontal in new[]{0f,.02f})
        {
            var setup=Core();setup.Player.gravDir=gravity;
            setup.Core.velocity=new Vector2(horizontal,1).SafeNormalize(Vector2.UnitY)*MainlineSwordRules.TerraSpeed;
            for(int i=0;i<8;i++)Step(setup.Core);
            var echoes=Children().Where(p=>Payload(p).Role==MainlineSwordRole.TerraEcho).ToArray();
            check(echoes.Length==2&&echoes.Any(p=>p.velocity.X>0)&&echoes.Any(p=>p.velocity.X<0),"竖直或近竖直核心产生两侧余波："+gravity+"/"+horizontal);
            check(echoes.All(p=>p.ai[0]==(p.velocity.X>0?gravity:-gravity)),"每道余波按自身速度与重力确定朝向："+gravity+"/"+horizontal);
        }
    }
    private static void Packet(Action<bool,string> check)
    {
        var s=Core();var p=s.Core;var data=Payload(p);using var bytes=new MemoryStream();
        data.SendExtraAI(p,null,new BinaryWriter(bytes));bytes.Position=0;
        var copy=new Projectile();copy.SetDefaults(p.type);copy.owner=p.owner;copy.ai[0]=p.ai[0];copy.ai[1]=p.ai[1];copy.ai[2]=p.ai[2];
        var received=Payload(copy);received.ReceiveExtraAI(copy,null,new BinaryReader(bytes));
        check(bytes.Position==bytes.Length&&received.Role==MainlineSwordRole.TerraCore&&received.Basis==data.Basis&&
            received.Confluence.Enabled&&copy.CritChance==p.CritChance,"出生载荷完整往返角色、D、许可与暴击");
        check(!copy.usesOwnerMeleeHitCD&&copy.usesLocalNPCImmunity&&copy.localNPCHitCooldown==-1,"远端恢复独立免疫");
        for(int i=0;i<8;i++)data.PostAI(p);check(data.Confluence.Spent,"核心第8次生产PostAI已消费合流");
        bytes.Position=0;received.ReceiveExtraAI(copy,null,new BinaryReader(bytes));
        check(received.Confluence.Age==0&&!received.Confluence.Spent,"新副本在首次旧快照没有被误判已消费");
        using var later=new MemoryStream();data.SendExtraAI(p,null,new BinaryWriter(later));later.Position=0;received.ReceiveExtraAI(copy,null,new BinaryReader(later));
        check(received.Confluence.Spent&&received.Confluence.Age>=8,"已消费状态同步至远端");
        bytes.Position=0;received.ReceiveExtraAI(copy,null,new BinaryReader(bytes));check(received.Confluence.Spent&&received.Confluence.Age>=8,"迟到旧帧不能重置消费状态");
        byte[] original=bytes.ToArray();
        foreach(string change in new[]{"角色降格","伤害快照冲突","截断出生载荷"})
        {
            var remote=new Projectile();remote.SetDefaults(p.type);remote.active=true;remote.owner=p.owner;
            var payload=Payload(remote);
            if(change!="截断出生载荷")payload.ReceiveExtraAI(remote,null,new BinaryReader(new MemoryStream(original)));
            byte[] altered=(byte[])original.Clone();
            if(change=="角色降格")altered[0]=0;
            else if(change=="伤害快照冲突")altered[2]^=1;
            else Array.Resize(ref altered,3);
            payload.ReceiveExtraAI(remote,null,new BinaryReader(new MemoryStream(altered)));
            check(!remote.active&&remote.damage==0&&!remote.friendly,"非法网络载荷停止伤害："+change);
        }
    }
}
