using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 四合同专项候选：真实发射、AI、Damage及Begin两轮；少量固定边界通过ExtraAI往返检查。
internal static class FlyingContractsCheck
{
    private static readonly int[] Six=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade];
    private delegate void SpawnOriginal(FlyingBladeShot shot,IEntitySource source);
    private static readonly Dictionary<Projectile,(FlyingBladeFlight Flight,float Scale,int Life,byte[] Packet)> born=[];
    private static void ObserveSpawn(SpawnOriginal original,FlyingBladeShot shot,IEntitySource source)
    {original(shot,source);born[shot.Projectile]=(shot.Flight,shot.Projectile.scale,shot.Projectile.timeLeft,Packet(shot));}
    private static bool Near(float a,float b)=>Math.Abs(a-b)<.001f;
    private static Projectile One(Player player,SoulItem soul,Vector2 aim)
    {
        var before=Main.projectile.Where(p=>p.active).ToHashSet();var hand=player.GetModPlayer<FlyingBladeHand>();
        hand.Loaded=1;hand.AimOverride=player.Center+aim;
        if(!hand.Launch(soul))throw new Exception("合同夹具真实Hand.Launch失败");
        return Main.projectile.First(p=>p.active&&p.ModProjectile is FlyingBladeShot&&!before.Contains(p));
    }
    private static NPC Target(Player player,int slot=20,int root=-1)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.active=true;npc.whoAmI=slot;npc.realLife=root;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.knockBackResist=0;npc.HideStrikeDamage=true;
        npc.width=80;npc.height=120;npc.Center=player.Center+new Vector2(120,0);Main.npc[slot]=npc;
        npc.GetGlobalNPC<HardOreTarget>().OnSpawn(npc,new EntitySource_Misc("合同目标新代"));return npc;
    }
    private static byte[] Packet(FlyingBladeShot shot)
    {using var stream=new MemoryStream();shot.SendExtraAI(new BinaryWriter(stream));return stream.ToArray();}
    private static bool Read(FlyingBladeShot shot,byte[] bytes)
    {using var stream=new MemoryStream(bytes);shot.ReceiveExtraAI(new BinaryReader(stream));return stream.Position==stream.Length;}
    private static Projectile Copy(Projectile parent,byte[] packet)
    {
        var remote=new Projectile();remote.SetDefaults(parent.type);remote.active=true;remote.owner=parent.owner;remote.damage=parent.damage;
        remote.position=parent.position;remote.velocity=parent.velocity;for(int i=0;i<3;i++)remote.ai[i]=parent.ai[i];
        var source=parent.GetGlobalProjectile<SoulSource>();var clone=remote.GetGlobalProjectile<SoulSource>();
        clone.SoulId=source.SoulId;clone.SourceWeapon=source.SourceWeapon;clone.HostSlot=source.HostSlot;clone.PrimaryOrdinal=source.PrimaryOrdinal;
        if(!Read((FlyingBladeShot)remote.ModProjectile,packet))throw new Exception("飞刃ExtraAI候选有未消费尾段");return remote;
    }
    private static bool Hit(Projectile p,NPC npc)
    {int hp=npc.life;EarlySwordCheck.Hit(p,npc);return npc.life<hp;}
    internal static void Run(Action<bool,string> check)
    {
        var oldOwner=Main.player[0];var oldRand=Main.rand;var oldView=Main.GameViewMatrix;var oldScreen=Main.screenPosition;
        int oldMode=Main.netMode,oldMy=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY,oldWidth=Main.screenWidth;bool oldMenu=Main.gameMenu;
        using var spawnHook=new MonoMod.RuntimeDetour.Hook(typeof(FlyingBladeShot).GetMethod(nameof(FlyingBladeShot.OnSpawn)),
            typeof(FlyingContractsCheck).GetMethod(nameof(ObserveSpawn),BindingFlags.NonPublic|BindingFlags.Static));
        using var textHook=new MonoMod.RuntimeDetour.Hook(typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(EarlySwordCheck).GetMethod("HeadlessText",BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            Main.gameMenu=false;Main.screenWidth=1920;
            Limits(check);BeginAndRetire(check);ForestAndSize(check);RangesAndJourney(check);Timeout(check);
        }
        finally
        {
            foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;born.Clear();
            Main.player[0]=oldOwner;Main.rand=oldRand;Main.GameViewMatrix=oldView;Main.screenPosition=oldScreen;
            Main.netMode=oldMode;Main.myPlayer=oldMy;Main.mouseX=oldX;Main.mouseY=oldY;Main.screenWidth=oldWidth;Main.gameMenu=oldMenu;
        }
    }
    private static void Limits(Action<bool,string> check)
    {
        foreach(var (name,seals,limit) in new[]{("诅咒",0,3),("削弱",SoulCurses.Flesh,5),("解除",SoulCurses.Flesh|SoulCurses.Queen,12)})
        {
            var (player,soul)=EarlySwordCheck.Setup(Six);soul.Seals=(SoulCurses.All&~(SoulCurses.Flesh|SoulCurses.Queen|SoulCurses.Empress))|seals;
            var p=One(player,soul,new Vector2(300,0));p.CritChance=0;var shot=(FlyingBladeShot)p.ModProjectile;var npc=Target(player);
            check(Hit(p,npc)&&shot.DebugState.Contains("phase=Rotate"),"断锋真实首次直击进入旋转："+name);
            int rotationHits=name=="解除"?3:limit-2;bool rotation=true;
            for(int i=0;i<rotationHits;i++)rotation&=Hit(p,npc);
            check(rotation,"旋转实际伤害沿用同一命中账本："+name);
            for(int i=0;i<45;i++)shot.AI();check(shot.DebugState.Contains("phase=Return"),"六成员达到保留伤害的真实回收阶段："+name);
            int remaining=name=="解除"?8:1;bool returning=true;for(int i=0;i<remaining;i++)returning&=Hit(p,npc);
            check(returning,"回收实际伤害继续计入同一账本："+name);
            if(name!="解除")check(!Hit(p,npc)&&shot.CanHitNPC(npc)==false,"直击/旋转/回收合计恰好受3或5次约束："+name);
            else check(Hit(p,npc),"解除后超过五次仍可以真实伤害命中");
            var segment=Target(player,21,20);npc.Center+=new Vector2(1000,0);int rootLife=npc.life,segmentLife=segment.life;
            if(name!="解除")
            {Hit(p,segment);check(npc.life==rootLife&&segment.life==segmentLife,"同根蠕虫段不能刷新断锋次数："+name);}
            segment.active=false;npc.active=false;var replacement=Target(player);
            check(Hit(p,replacement),"同槽新出生代不继承旧根断锋计数："+name);
        }
        foreach(int limit in new[]{3,5})
        {
            var (player,soul)=EarlySwordCheck.Setup(Six);soul.Seals&=~(SoulCurses.Flesh|SoulCurses.Queen|SoulCurses.Empress);if(limit==5)soul.Seals|=SoulCurses.Flesh;
            var p=One(player,soul,new Vector2(300,0));var shot=(FlyingBladeShot)p.ModProjectile;var npc=Target(player);p.CritChance=0;
            int damage=p.damage;p.damage=0;p.Center=npc.Center;int hp=npc.life;p.Damage();check(npc.life==hp,"零伤害实际Damage不扣血");p.damage=damage;
            Main.netMode=NetmodeID.Server;Main.myPlayer=255;
            check(!Hit(p,npc)&&shot.Combat.Hits(npc)==0,"专服不会替拥有者实际执行Projectile.Damage，不能把无回调当命中");
            uint oldTick=Main.GameUpdateCount;
            try
            {
                for(int i=0;i<limit+2;i++)
                {
                    using var packet=new MemoryStream();var writer=new BinaryWriter(packet);
                    writer.Write(p.identity);writer.Write((short)npc.whoAmI);writer.Write(npc.netID);packet.Position=0;
                    FlyingBladeHitRelay.Receive(new BinaryReader(packet),0);
                    typeof(Main).GetField("_gameUpdateCount",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,Main.GameUpdateCount+8u);
                }
            }
            finally{typeof(Main).GetField("_gameUpdateCount",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,oldTick);}
            check(shot.Combat.Hits(npc)==limit&&shot.CanHitNPC(npc)==false,"服务器通过真实收包入口独立执行3/5次报告账本："+limit);
            check(shot.DebugState.Contains("phase=Fly"),"报告计数不代拥有者切阶段或制造原版直接伤害");
        }
    }
    private static void BeginAndRetire(Action<bool,string> check)
    {
        foreach(bool released in new[]{false,true})
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);soul.Seals&=~(SoulCurses.Eater|SoulCurses.Skeleton);if(released)soul.Seals|=SoulCurses.Eater;
            var other=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;other.Attached=true;other.Cores=63;other.Kills=SoulProgress.All;other.Seals=SoulCurses.All;other.Hosts[0]=new Item(ItemID.BluePhaseblade);
            player.inventory[1]=other.Item;player.selectedItem=1;other.RefreshStats();var otherShot=One(player,other,new Vector2(300,0));player.selectedItem=0;
            var old=One(player,soul,new Vector2(300,0));var native=EarlySwordCheck.Native(player,soul);var oldShot=(FlyingBladeShot)old.ModProjectile;byte[] live=Packet(oldShot);
            var before=Main.projectile.Where(p=>p.active).ToHashSet();var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=1;hand.AimOverride=player.Center+new Vector2(300,0);
            player.GetModPlayer<SoulSwingPlayer>().Begin(soul);
            var current=Main.projectile.Single(p=>p.active&&p.ModProjectile is FlyingBladeShot&&!before.Contains(p));
            check(!((FlyingBladeShot)current.ModProjectile).Retired&&current.damage>0,"真实Begin不会将新齐射当成旧轮退场");
            check(!((FlyingBladeShot)otherShot.ModProjectile).Retired,"真实Begin不退另一魂的旧飞刃");
            check(oldShot.Retired==!released&&((SoulBlade)native.ModProjectile).Retired==!released,"归鞘解除决定同魂实体剑与飞刃旧轮是否共存");
            if(released)continue;
            var npc=Target(player);int hp=npc.life;Hit(old,npc);
            check(oldShot.CanDamage()==false&&npc.life==hp&&!old.friendly,"提前退场立即关闭真实Damage和命中资格");
            var remote=Copy(old,Packet(oldShot));var received=(FlyingBladeShot)remote.ModProjectile;
            for(int i=0;i<3;i++)received.AI();float alpha=remote.Opacity;
            check(Read(received,live)&&received.Retired&&received.CanDamage()==false&&remote.Opacity<=alpha,"退场包后迟到的旧活跃包不能复活或回退淡出年龄");
            bool fading=true;float previous=old.Opacity;
            for(int i=1;i<=7;i++){oldShot.AI();fading&=old.active&&old.Opacity<previous;previous=old.Opacity;}
            check(fading,"真实退场AI保留七帧单调淡出");oldShot.AI();check(!old.active,"第八帧结束旧轮飞刃");
        }
    }
    private static void ForestAndSize(Action<bool,string> check)
    {
        int[] woods=[ItemID.WoodenSword,ItemID.BorealWoodSword,ItemID.PalmWoodSword,ItemID.RichMahoganySword,ItemID.EbonwoodSword,ItemID.ShadewoodSword,ItemID.AshWoodSword,ItemID.PearlwoodSword];
        foreach(var (layers,crown) in new[]{(0,false),(6,false),(12,true)})
        {
            var hosts=new int[]{ItemID.BluePhaseblade}.Concat(woods).Concat(crown?new int[]{ItemID.TerraBlade}:Array.Empty<int>()).ToArray();
            var (player,soul)=EarlySwordCheck.Setup(hosts);var wood=player.GetModPlayer<WoodPlayer>();
            for(int i=0;i<layers*300;i++){wood.RecordHit(soul);wood.AdvanceGrowth();}
            check(ForestPower.Layers(player)==layers&&ForestPower.CrownActive(player)==crown,"通过真实森林成长取得待测出生层数");
            int basis=soul.BladeDamage(player,soul.Hosts[0]);float bonus=ForestPower.DamageBonus(player);
            var p=One(player,soul,new Vector2(300,0));var shot=(FlyingBladeShot)p.ModProjectile;
            int expected=(int)(Math.Max(1,(int)(basis*(1+bonus)))*FlyingBladeFamily.DamageBonus(soul));
            check(p.damage==expected&&shot.Combat.SpecialDamage==basis,"森林只乘一次主攻出生伤害，专属D保留原始快照");
            var npc=Target(player);check(Hit(p,npc),"有层/无层/归冠的出生伤害均进入真实NPC扣血");
        }
        foreach(float hostScale in new[]{.5f,2f})
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);soul.Hosts[0].scale=hostScale;
            soul.EnvironmentCollection|=EnvironmentRules.Bit(SwordEnvironment.Underground);soul.SetEnvironmentDomain(SwordEnvironment.Underground);
            var env=player.GetModPlayer<EnvironmentPlayer>();env.RefreshEnvironmentStats();float size=env.Stat("Size");
            var p=One(player,soul,new Vector2(300,0));var shot=(FlyingBladeShot)p.ModProjectile;float scale=hostScale*(1+size);
            check(size>0&&Near(shot.Flight.Scale,scale)&&Near(p.scale,scale),"宿主尺寸与实际环境尺寸形成同份出生尺度");
            var first=born[p];var remote=Copy(p,first.Packet);var received=(FlyingBladeShot)remote.ModProjectile;
            check(first.Flight==shot.Flight&&Near(first.Scale,scale)&&first.Life==p.timeLeft&&received.Flight==shot.Flight&&Near(remote.scale,scale),"OnSpawn返回前尺度/行程/寿命已就绪，首包精确保留");
            var inside=new Rectangle((int)p.Center.X,(int)p.Center.Y,1,1);var edge=new Rectangle((int)p.Center.X+12,(int)p.Center.Y,1,1);
            check(shot.Colliding(p.Hitbox,inside)==true&&shot.Colliding(p.Hitbox,edge)==(hostScale>1),"实际Colliding读取出生尺度，非仅放大贴图");
            soul.Hosts[0].scale=1;soul.EnvironmentCollection=0;env.RefreshEnvironmentStats();
            check(received.Flight==shot.Flight&&Near(remote.scale,scale),"远端快照不随当前宿主或环境尺寸重新计算");
        }
    }
    private static void RangesAndJourney(Action<bool,string> check)
    {
        foreach(var (name,binding,legacy) in new[]{("缚身",0,0),("解除",SoulCurses.Eye,0),("祝福",SoulCurses.Eye|SoulCurses.Moon,0),("旧档解除",0,1<<(int)SoulCurse.Binding)})
        foreach(float requested in new[]{100f,5000f})
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);soul.Seals=(SoulCurses.All&~(SoulCurses.Eye|SoulCurses.Moon))|binding;soul.LegacyReleased=legacy;
            float reach=Math.Min(1_000_000,soul.Reach(player)),selected=Math.Min(requested,reach),expected=Math.Min(Math.Max(600,selected),reach);
            var p=One(player,soul,new Vector2(requested,0));var shot=(FlyingBladeShot)p.ModProjectile;
            check(Near(shot.Flight.Distance,expected)&&shot.Flight.Distance<=reach,"近远选点遵守共享Reach，600基础受实际操控上限约束："+name);
            check(shot.Flight.Distance<=5000&&shot.Flight.Distance<1_000_000,"无上限哨兵不直接成为线性旅程距离："+name);
            check(born[p].Flight==shot.Flight&&born[p].Life==shot.Flight.Lifetime,"真实出生首包保存本次选点的行程和足够寿命："+name);
        }
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);soul.Seals&=~SoulCurses.Moon;
            float ordinary=soul.Reach(player);soul.EnvironmentCollection|=EnvironmentRules.Bit(SwordEnvironment.Space);soul.SetEnvironmentDomain(SwordEnvironment.Space);
            var env=player.GetModPlayer<EnvironmentPlayer>();env.RefreshEnvironmentStats();float extended=soul.Reach(player);
            var p=One(player,soul,new Vector2(5000,0));check(extended>ordinary&&Near(((FlyingBladeShot)p.ModProjectile).Flight.Distance,extended),"真实环境Reach扩大有限阶段的远点旅程");
        }
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);soul.YujianCharge=BlessingTuning.ChargeFrames;
            check(player.GetModPlayer<BlessingPlayer>().TryActivate(),"使用真实手动御剑入口建立出生测试状态");
            var p=One(player,soul,new Vector2(1700,0));check(Near(((FlyingBladeShot)p.ModProjectile).Flight.Distance,1700),"御剑状态仍按实际有限选点出发，不把祝福哨兵翻倍旅行");
        }
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);var p=One(player,soul,new Vector2(5000,0));var shot=(FlyingBladeShot)p.ModProjectile;
            check(p.timeLeft>600&&Near(shot.Flight.Distance,5000),"实际长旅程出生寿命超过原固定600帧");
            int frames=0;bool rotated=false,returned=false;
            while(p.active&&frames++<shot.Flight.Lifetime+5)
            {shot.AI();rotated|=shot.DebugState.Contains("phase=Rotate");returned|=shot.DebugState.Contains("phase=Return");if(p.active){p.position+=p.velocity;if(--p.timeLeft<=0)p.Kill();}}
            check(!p.active&&rotated&&returned&&Vector2.Distance(p.Center,player.Center)<24,"真实AI及逐帧位移完成长旅程旋转与归位，不依靠超时结束");
            var next=One(player,soul,new Vector2(300,0));check(((FlyingBladeShot)next.ModProjectile).Combat.Blessings.ReturnArmed,"完整长旅程才为同真实主槽存入归鞘留锋");
        }
    }
    private static void Timeout(Action<bool,string> check)
    {
        foreach(bool retired in new[]{false,true})
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);var p=One(player,soul,new Vector2(300,0));var shot=(FlyingBladeShot)p.ModProjectile;
            if(retired){shot.Retire();for(int i=0;i<8;i++)shot.AI();}
            else
            {Hit(p,Target(player));for(int i=0;i<45;i++)shot.AI();p.Center=player.Center+new Vector2(1000,0);p.timeLeft=4;shot.AI();}
            check(!p.active,"提前退场或远端回收超时确实结束弹体");
            var next=One(player,soul,new Vector2(300,0));check(!((FlyingBladeShot)next.ModProjectile).Combat.Blessings.ReturnArmed,"提前取消/超时没有伪造完整归还奖励");
        }
    }
}
