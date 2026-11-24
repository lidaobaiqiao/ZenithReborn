using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.Utilities;

namespace ZenithPrototypeCheck;

// 只验证当前引擎的原生合同；不把直接Damage或受控Update称作自然游玩、图形或多人证据。
internal static class NativeMainlineCheck
{
    private const float SnapshotScale=1.18f;
    private static readonly Vector2 Anchor=new(1000,1000);
    private static readonly FieldInfo Clock=typeof(Main).GetField("_gameUpdateCount",BindingFlags.NonPublic|BindingFlags.Static);
    private static readonly MethodInfo NpcSpawn=typeof(NPCLoader).GetMethod("OnSpawn",BindingFlags.NonPublic|BindingFlags.Static,
        null,[typeof(NPC),typeof(IEntitySource)],null);
    private static readonly List<object> Rows=[];
    private static Player Owner=>Main.player[0];
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static int HeadlessText(TextOriginal original,Rectangle area,Color color,string text,bool dramatic,bool dot)=>
        Main.dedServ?100:original(area,color,text,dramatic,dot);

    internal static void Run(Action<bool,string> check)
    {
        var players=Main.player;var projectiles=Main.projectile;var npcs=Main.npc;var identity=Main.projectileIdentity;
        var dust=Main.dust;var gore=Main.gore;var combatText=Main.combatText;
        var rand=Main.rand;var view=Main.GameViewMatrix;var screen=Main.screenPosition;
        int mode=Main.netMode,my=Main.myPlayer,loop=Main.ProjectileUpdateLoopIndex;
        bool menu=Main.gameMenu;object clock=Clock?.GetValue(null);
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(NativeMainlineCheck).GetMethod(nameof(HeadlessText),BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            Lighting.Initialize();
            check(Clock!=null&&Clock.FieldType==typeof(uint),"原生主线检查使用当期真实uint帧钟字段");
            check(NpcSpawn!=null,"原生主线目标使用当前引擎完整NPCLoader.OnSpawn");
            if(Clock==null||Clock.FieldType!=typeof(uint)||NpcSpawn==null)throw new InvalidOperationException("原生主线检查入口与实际引擎不符");
            Main.player=Enumerable.Range(0,players.Length).Select(_=>new Player()).ToArray();
            Main.projectile=Enumerable.Range(0,projectiles.Length).Select(_=>new Projectile()).ToArray();
            Main.npc=Enumerable.Range(0,npcs.Length).Select(_=>new NPC()).ToArray();
            Main.projectileIdentity=new int[identity.GetLength(0),identity.GetLength(1)];
            Main.dust=Enumerable.Range(0,dust.Length).Select(_=>new Dust()).ToArray();
            Main.gore=Enumerable.Range(0,gore.Length).Select(_=>new Gore()).ToArray();
            Main.combatText=Enumerable.Range(0,combatText.Length).Select(_=>new CombatText()).ToArray();
            Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;Main.gameMenu=false;Main.ProjectileUpdateLoopIndex=-1;
            Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);Main.screenPosition=Vector2.Zero;
            Rows.Clear();
            foreach(int type in new[]{972,973,983,982,985}){DefaultsAndGeometry(check,type);Binding(check,type);Lifetime(check,type);}
            MissingTerraArguments(check);TerraDamage(check);ArcDamageAndOwnerCooldown(check);TrueNightImmunity(check);ZeroExcalibur(check);
            string report=Environment.GetEnvironmentVariable("ZENITH_CHECK_REPORT");
            if(!string.IsNullOrEmpty(report))File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"native-mainline-143.json"),
                JsonSerializer.Serialize(new{scope="isolated-native-engine",multiplayer=false,rows=Rows},new JsonSerializerOptions{WriteIndented=true}));
        }
        finally
        {
            Main.player=players;Main.projectile=projectiles;Main.npc=npcs;Main.projectileIdentity=identity;
            Main.dust=dust;Main.gore=gore;Main.combatText=combatText;Main.rand=rand;Main.GameViewMatrix=view;
            Main.screenPosition=screen;Main.netMode=mode;Main.myPlayer=my;Main.gameMenu=menu;Main.ProjectileUpdateLoopIndex=loop;
            if(Clock!=null&&clock!=null)Clock.SetValue(null,clock);
        }
    }

    private static void Reset()
    {
        foreach(var p in Main.projectile)p.active=false;
        foreach(var n in Main.npc)n.active=false;
        Main.rand=new UnifiedRandom(20261114);
        var owner=new Player{whoAmI=0,active=true,direction=1,gravDir=1,position=Anchor};owner.ResetEffects();
        owner.inventory[0]=new Item(ItemID.TerraBlade);owner.selectedItem=0;owner.itemAnimation=owner.itemAnimationMax=32;
        owner.statLife=owner.statLifeMax2=400;Main.player[0]=owner;
    }
    private static Projectile Spawn(int type,bool missing=false,int damage=200)
    {
        Vector2 velocity=type==985?new(60,0):type==973?new(14,0):Vector2.UnitX;
        float duration=type is 973 or 972?32:18;
        int id=Projectile.NewProjectile(new EntitySource_Misc("原生主线合同"),Owner.MountedCenter,velocity,type,damage,0,0,
            missing?0:1,missing?0:duration,missing?0:SnapshotScale);
        if(id<0||id>=Main.maxProjectiles)throw new InvalidOperationException("原生主线弹体没有合法出生槽");
        var p=Main.projectile[id];p.CritChance=0;return p;
    }
    private static void Step(Projectile p)
    {
        Clock.SetValue(null,unchecked((uint)Clock.GetValue(null)+1u));
        // 只推进目标弹体的原生Update；不替玩家发射，也不在步进中清任何免疫。
        p.Update(p.whoAmI);
    }
    private static NPC Target(Vector2 center,int slot=20)
    {
        var n=new NPC();n.SetDefaults(NPCID.Zombie);n.whoAmI=slot;n.active=true;
        n.life=n.lifeMax=1000000;n.defense=0;n.knockBackResist=0;n.HideStrikeDamage=true;
        n.noGravity=n.noTileCollide=true;n.width=n.height=20;n.Center=center;Main.npc[slot]=n;
        NpcSpawn.Invoke(null,[n,new EntitySource_Misc("原生主线目标出生")]);return n;
    }
    private static Vector2 Contact(Projectile p)=>p.Center+(p.type==973?Vector2.UnitX:
        (p.rotation+(p.aiStyle==190?MathHelper.TwoPi/25*p.ai[0]:0)).ToRotationVector2())*40;
    private static void DefaultsAndGeometry(Action<bool,string> check,int type)
    {
        Reset();var p=Spawn(type);Step(p);
        check(p.active&&p.scale>0&&float.IsFinite(p.rotation),$"完整参数实际推进AI后保持有效尺寸与姿态：{type} active={p.active} scale={p.scale} rotation={p.rotation} time={p.timeLeft}");
        check(p.owner==0&&p.ai[1]==(type is 972 or 973?32:18)&&p.ai[2]==SnapshotScale,"原生首包参数、owner与尺寸快照保留："+type);
        check(p.usesLocalNPCImmunity&&p.localNPCHitCooldown==(type==973?10:-1),"原生局部免疫真实默认："+type);
        check(p.tileCollide==(type==985)&&p.extraUpdates==0,"原生地形与更新次数真实默认："+type);
        var near=Target(Contact(p));var far=Target(p.Center-new Vector2(800,0),21);
        check(p.Colliding(p.Hitbox,near.Hitbox)&&!p.Colliding(p.Hitbox,far.Hitbox),"原生Colliding真实接受近处弧/圆/锥并拒绝远处："+type);
        Rows.Add(new{test="defaults-collision",type,p.aiStyle,p.penetrate,p.scale,p.localNPCHitCooldown,p.usesOwnerMeleeHitCD,
            ai=p.ai.ToArray(),position=new[]{p.Center.X,p.Center.Y}});
    }
    private static void Binding(Action<bool,string> check,int type)
    {
        Reset();var p=Spawn(type);Step(p);Vector2 before=p.Center;Owner.position+=new Vector2(1000,300);Step(p);
        Vector2 delta=p.Center-before;
        if(type==985)check(Math.Abs(delta.Y)<.01f&&delta.X>0&&delta.X<100,"原生985自主移动，不跟随真实owner位移");
        else check(Math.Abs(delta.Y-300)<.01f&&Math.Abs(delta.X-1000)<30,"原生弧或973真实跟随owner出生基准："+type);
        Rows.Add(new{test="owner-binding",type,delta=new[]{delta.X,delta.Y}});
    }
    private static void Lifetime(Action<bool,string> check,int type)
    {
        Reset();var p=Spawn(type);int frames=0;var samples=new List<object>();
        while(p.active&&frames<110)
        {
            Step(p);frames++;
            if(frames<=2||frames%10==0||!p.active)samples.Add(new{frames,p.active,p.timeLeft,p.damage,p.scale,clock=p.localAI[0]});
        }
        bool correct=type switch{972=>frames==32,982 or 983=>frames==18,985=>frames==37,973=>frames>32&&frames<=90,_=>false};
        check(!p.active&&correct,"原生完整Update实际生命周期："+type+"，更新次数="+frames);
        Rows.Add(new{test="lifetime",type,frames,samples});
    }
    private static void MissingTerraArguments(Action<bool,string> check)
    {
        Reset();var wrong=Spawn(985,true);Step(wrong);
        check(wrong.scale==0,"旧985缺ai2不能以出生成功冒充有效尺寸");
        int wrongFrames=1;while(wrong.active&&wrongFrames<60){Step(wrong);wrongFrames++;}
        Reset();var right=Spawn(985);Step(right);
        check(right.scale>SnapshotScale,"补全985参数后实际AI产生非零原生扩张尺寸");
        int rightFrames=1;while(right.active&&rightFrames<60){Step(right);rightFrames++;}
        check(wrongFrames==19&&rightFrames==37,"缺参985与完整参数的真实退场为19/37次Update");
        Rows.Add(new{test="missing-terra-ai",wrongFrames,rightFrames});
    }
    private static void TerraDamage(Action<bool,string> check)
    {
        Reset();var p=Spawn(985);var first=Target(p.Center+new Vector2(90,0));int hp=first.life;
        Step(p);
        check(first.life<hp&&p.damage==150,"原生985通过真实Update物理命中，后续伤害从200衰减为150");
        check(p.localNPCImmunity[first.whoAmI]==-1,"原生985真实命中后本目标局部免疫为永久");
        int firstAfter=first.life;p.Damage();check(first.life==firstAfter&&p.damage==150,"985同目标再次真实Damage被自身局部免疫挡住，不再衰减");
        first.active=false;var second=Target(Contact(p),21);hp=second.life;p.Damage();
        check(second.life<hp&&p.damage==112,"985另一真实主体继续命中，后续伤害按150乘0.75取整");
        check(!p.usesOwnerMeleeHitCD,"985原生默认不占真实owner动画近战冷却");
        Rows.Add(new{test="terra-actual-damage",firstDamage=1000000-firstAfter,secondDamage=hp-second.life,nextDamage=p.damage});
    }
    private static void ArcDamageAndOwnerCooldown(Action<bool,string> check)
    {
        foreach(int type in new[]{972,983})
        {
            Reset();var p=Spawn(type);Step(p);var n=Target(Contact(p));int hp=n.life;p.Damage();
            check(n.life<hp&&p.localNPCImmunity[n.whoAmI]==-1,"原生弧真实Damage与自身永久局部免疫："+type);
            check(!Owner.CanHitNPCWithMeleeHit(n.whoAmI),"原生弧命中真实占用owner动画近战冷却："+type);
            var next=Spawn(type);Step(next);hp=n.life;next.Damage();
            check(n.life==hp,"第二把原生弧被真实owner近战冷却拦截："+type);
            // 独立模式明确解除owner近战CD；为只检查这一层门，目标全局免疫在两种模式共同清零。
            n.immune[0]=0;next.usesOwnerMeleeHitCD=false;next.Damage();
            check(n.life<hp,"显式独立usesOwnerMeleeHitCD=false解除该共享门："+type);
        }
    }
    private static void TrueNightImmunity(Action<bool,string> check)
    {
        Reset();var p=Spawn(973);Step(p);var n=Target(Contact(p));int hp=n.life;p.Damage();
        check(n.life<hp&&p.localNPCImmunity[n.whoAmI]==10&&p.penetrate==2,"973真实Damage命中消耗总贯穿且建立10步局部免疫");
        hp=n.life;p.Damage();check(n.life==hp&&p.penetrate==2,"973同一步再次Damage被局部免疫挡住");
        n.active=false;for(int i=0;i<10&&p.active;i++)Step(p);
        check(p.active&&p.localNPCImmunity[n.whoAmI]==0,"973局部免疫由真实Update自然递减到零");
        n.active=true;n.Center=Contact(p);n.immune[0]=0;hp=n.life;p.Damage();
        check(n.life<hp&&p.penetrate==1,"973十步后同一真实目标可再次命中且独立消耗贯穿");
    }
    private static void ZeroExcalibur(Action<bool,string> check)
    {
        Reset();var p=Spawn(982,damage:0);Step(p);var n=Target(Contact(p));int hp=n.life;
        check(p.Colliding(p.Hitbox,n.Hitbox),"982零伤辅助弧真实几何接触目标");
        p.Damage();check(n.life==hp&&p.damage==0&&p.localNPCImmunity[n.whoAmI]==0,"982虽有几何接触，真实Damage不扣血也不建立命中免疫");
    }
}
