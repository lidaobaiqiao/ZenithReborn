using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.Utilities;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 候选夹具：实际Launch的逐刃出生、出生时序、方向/运动、网络往返及残缺真实碰撞。
// 只覆盖稳定的Birth接口；地形武装和服务器RPC门由独立夹具验证。
internal static class FlyingBirthCheck
{
    private const int Seed=20261106;
    private const int OtherSeals=SoulCurses.Eye|SoulCurses.Moon|SoulCurses.Destroyer|SoulCurses.Retinazer|SoulCurses.Spazmatism|SoulCurses.Prime;
    private delegate void SpawnOriginal(FlyingBladeShot shot,IEntitySource source);
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static readonly Dictionary<Projectile,(FlyingBladeBirth Birth,byte[] Packet)> atSpawn=[];
    private static void ObserveSpawn(SpawnOriginal original,FlyingBladeShot shot,IEntitySource source)
    {
        original(shot,source);
        // 在OnSpawn返回前序列化，晚到Launch返回后才赋值的错误不能被正常往返掩盖。
        atSpawn[shot.Projectile]=(shot.Birth,Packet(shot));
    }
    private static int HeadlessText(TextOriginal original,Rectangle area,Color color,string text,bool dramatic,bool dot)=>
        Main.dedServ?100:original(area,color,text,dramatic,dot);
    private static bool Near(float a,float b)=>Math.Abs(a-b)<.001f;
    private static void ClearProjectiles()
    {foreach(var p in Main.projectile)p.active=false;atSpawn.Clear();}
    private static (Player Player,SoulItem Soul,FlyingBladeHand Hand) Setup(int seals=0,int legacy=0,bool mixed=false)
    {
        ClearProjectiles();foreach(var npc in Main.npc)npc.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);
        var player=new Player{whoAmI=0,active=true,direction=1,position=new Vector2(-1000,-1000)};
        player.ResetEffects();player.statLifeMax2=player.statLife=400;Main.player[0]=player;
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=OtherSeals|seals;soul.LegacyReleased=legacy;
        soul.Hosts[0]=new Item(ItemID.BluePhaseblade);
        if(mixed)
        {
            int[] types=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,
                ItemID.WhitePhaseblade,ItemID.YellowPhaseblade,ItemID.PalmWoodSword,ItemID.RichMahoganySword,ItemID.CopperShortsword,ItemID.TinBroadsword];
            for(int i=0;i<types.Length;i++)soul.Hosts[i]=new Item(types[i]);
            soul.SupportHosts[0]=new Item(ItemID.Starfury);
            soul.EnvironmentCollection|=EnvironmentRules.Bit(SwordEnvironment.Caverns);soul.SetEnvironmentDomain(SwordEnvironment.Caverns);
        }
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        player.GetModPlayer<EnvironmentPlayer>().RefreshEnvironmentStats();
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.AimOverride=player.Center+new Vector2(320,75);
        return(player,soul,hand);
    }
    private static Projectile[] Launch(FlyingBladeHand hand,SoulItem soul,int count=10)
    {
        ClearProjectiles();hand.Loaded=count;
        if(!hand.Launch(soul))throw new Exception("出生夹具的实际Hand.Launch失败");
        return Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).ToArray();
    }
    private static byte[] Packet(FlyingBladeShot shot)
    {using var bytes=new MemoryStream();shot.SendExtraAI(new BinaryWriter(bytes));return bytes.ToArray();}
    private static int Apply(FlyingBladeShot shot,byte[] packet)
    {
        using var bytes=new MemoryStream(packet);shot.ReceiveExtraAI(new BinaryReader(bytes));return checked((int)(bytes.Length-bytes.Position));
    }
    private static Projectile Copy(Projectile source,byte[] packet,out int unread)
    {
        var remote=new Projectile();remote.SetDefaults(source.type);remote.owner=source.owner;remote.damage=source.damage;
        remote.position=source.position;remote.velocity=source.velocity;remote.CritChance=source.CritChance;
        for(int i=0;i<source.ai.Length;i++)remote.ai[i]=source.ai[i];
        unread=Apply((FlyingBladeShot)remote.ModProjectile,packet);return remote;
    }
    internal static byte[] ReplaceBirth(byte[] packet,FlyingBladeBirth birth)
    {
        using var stream=new MemoryStream(packet);using var reader=new BinaryReader(stream);
        reader.ReadByte();reader.ReadInt32();reader.ReadSingle();reader.ReadInt32();reader.ReadSingle();
        new FlyingBladeImpactState().Read(reader);reader.ReadString();
        int offset=checked((int)stream.Position);
        using var value=new MemoryStream();birth.Write(new BinaryWriter(value));
        var changed=(byte[])packet.Clone();Array.Copy(value.ToArray(),0,changed,offset,checked((int)value.Length));return changed;
    }
    private static NPC Target(Player player)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.active=true;npc.whoAmI=20;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.knockBackResist=0;npc.HideStrikeDamage=true;
        npc.width=80;npc.height=120;npc.Center=player.Center+new Vector2(150,0);Main.npc[20]=npc;return npc;
    }
    internal static void Run(Action<bool,string> check)
    {
        var oldRand=Main.rand;var oldView=Main.GameViewMatrix;Player oldOwner=Main.player[0];
        int oldMode=Main.netMode,oldPlayer=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY;Vector2 oldScreen=Main.screenPosition;
        using var spawnHook=new MonoMod.RuntimeDetour.Hook(typeof(FlyingBladeShot).GetMethod(nameof(FlyingBladeShot.OnSpawn)),
            typeof(FlyingBirthCheck).GetMethod(nameof(ObserveSpawn),BindingFlags.NonPublic|BindingFlags.Static));
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),new[]{typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)}),
            typeof(FlyingBirthCheck).GetMethod(nameof(HeadlessText),BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            check(Main.dedServ,"出生合同在无图形引擎夹具中检查，避免绘制粒子消耗随机流");
            Stages(check);Motion(check);Network(check);DisabledDamage(check);
        }
        finally
        {
            ClearProjectiles();foreach(var npc in Main.npc)npc.active=false;
            Main.rand=oldRand;Main.GameViewMatrix=oldView;Main.player[0]=oldOwner;Main.netMode=oldMode;Main.myPlayer=oldPlayer;
            Main.mouseX=oldX;Main.mouseY=oldY;Main.screenPosition=oldScreen;
        }
    }
    private static void Stages(Action<bool,string> check)
    {
        var cases=new[]{
            ("全诅咒",0,0,48f,.70f,2000),
            ("仅克脑",SoulCurses.Brain,0,24f,.70f,100),
            ("仅教徒",SoulCurses.Cultist,0,24f,.70f,100),
            ("偏锋双铭刻",SoulCurses.Brain|SoulCurses.Cultist,0,0f,.70f,100),
            ("偏锋旧档",0,1<<(int)SoulCurse.Switching,0f,.70f,100),
            ("薄刃削弱",SoulCurses.Bee,0,48f,.90f,2000),
            ("薄刃解除",SoulCurses.Bee|SoulCurses.Flower,0,48f,1f,2000),
            ("薄刃祝福",SoulCurses.Bee|SoulCurses.Flower|SoulCurses.Temple,0,48f,1f,2000),
            ("薄刃旧档",0,1<<(int)SoulCurse.Thinblade,48f,1f,100),
            ("两诅咒旧档",0,(1<<(int)SoulCurse.Switching)|(1<<(int)SoulCurse.Thinblade),0f,1f,100)
        };
        foreach(var (name,seals,legacy,maximum,chance,samples) in cases)
        {
            var (player,soul,hand)=Setup(seals,legacy);Main.rand=new UnifiedRandom(Seed);
            bool bounds=true,independent=true,early=true,mixedRoll=false;int valid=0,count=0;
            var offsets=new HashSet<Vector2>();var quadrants=new bool[4];FlyingBladeBirth[] first=null;
            for(int batch=0;batch<samples/10;batch++)
            {
                var shots=Launch(hand,soul);if(first==null)first=shots.Select(p=>((FlyingBladeShot)p.ModProjectile).Birth).ToArray();
                var births=shots.Select(p=>((FlyingBladeShot)p.ModProjectile).Birth).ToArray();
                if(maximum>0)independent&=births.Select(b=>b.Offset).Distinct().Count()==shots.Length;
                mixedRoll|=births.Any(b=>b.ThinbladeDisabled)&&births.Any(b=>!b.ThinbladeDisabled);
                early&=shots.Length==10&&atSpawn.Count==shots.Length;
                foreach(var p in shots)
                {
                    var shot=(FlyingBladeShot)p.ModProjectile;var birth=shot.Birth;float radius=birth.Offset.Length();count++;
                    if(!birth.ThinbladeDisabled)valid++;
                    bounds&=maximum==0?birth.Offset==Vector2.Zero:radius>=maximum*.35f-.001f&&radius<=maximum+.001f;
                    offsets.Add(birth.Offset);quadrants[(birth.Offset.X>=0?1:0)+(birth.Offset.Y>=0?2:0)]=true;
                    early&=atSpawn.TryGetValue(p,out var captured)&&captured.Birth==birth;
                }
                if(batch==0)
                {
                    var source=shots[0];var clone=Copy(source,atSpawn[source].Packet,out int unread);
                    early&=unread==0&&((FlyingBladeShot)clone.ModProjectile).Birth==((FlyingBladeShot)source.ModProjectile).Birth;
                }
            }
            check(count==samples&&bounds,"真实逐把Launch遵守个人偏锋上限与固定半径分布："+name);
            check(early,"OnSpawn结束前Birth已就绪，首次ExtraAI精确往返："+name);
            if(maximum>0)check(independent&&offsets.Count>1&&quadrants.All(q=>q),"同一宿主的不同飞刃仍独立偏移并覆盖四象限："+name);
            else check(offsets.SetEquals(new[]{Vector2.Zero}),"解除或旧档兼容不会重新附加偏锋："+name);
            check(chance==1?valid==samples:Math.Abs(valid/(float)samples-chance)<(samples>=2000?.05f:.10f),"真实出生残缺结果符合本阶段概率："+name);
            if(chance<1)check(mixedRoll,"一轮齐射内各刃独立判薄刃，不复用整轮结果："+name);
            Main.rand=new UnifiedRandom(Seed);var replay=Launch(hand,soul).Select(p=>((FlyingBladeShot)p.ModProjectile).Birth).ToArray();
            check(first.SequenceEqual(replay),"同一固定随机输入可重现实际Launch出生序列："+name);
        }
    }
    private static void Motion(Action<bool,string> check)
    {
        foreach(var (requested,direction,legacy) in new[]{(new Vector2(320,75),1,0),(new Vector2(3,-2),-1,0),(new Vector2(320,75),1,1<<(int)SoulCurse.Switching)})
        {
            var (player,soul,hand)=Setup(SoulCurses.Bee|SoulCurses.Flower,legacy);player.direction=direction;hand.AimOverride=player.Center+requested;
            Main.rand=new UnifiedRandom(Seed);var shots=Launch(hand,soul,5);
            Vector2 aim=requested.LengthSquared()<2500?Vector2.UnitX*direction*50:requested;
            bool fan=true,immutable=true,easing=true;
            for(int i=0;i<shots.Length;i++)
            {
                var p=shots[i];var shot=(FlyingBladeShot)p.ModProjectile;var birth=shot.Birth;
                Vector2 expected=(aim+birth.Offset).SafeNormalize(Vector2.UnitX).RotatedBy((i-(shots.Length-1)*.5f)*MathHelper.ToRadians(FlyingBladeHand.SpreadDegrees));
                fan&=Vector2.Distance(p.velocity,expected*FlyingBladeShot.LaunchSpeed)<.001f&&Vector2.Distance(p.Center,player.Center)<.001f;
                for(int age=1;age<=FlyingBladeShot.LaunchEaseFrames+2;age++)
                {
                    shot.AI();p.position+=p.velocity;
                    float speed=FlyingBladeShot.LaunchSpeed*(age<FlyingBladeShot.LaunchEaseFrames?
                        FlyingBladeShot.LaunchEaseStart+(1-FlyingBladeShot.LaunchEaseStart)*age/FlyingBladeShot.LaunchEaseFrames:1);
                    immutable&=shot.Birth==birth;easing&=Near(p.velocity.Length(),speed)&&Vector2.Distance(p.velocity.SafeNormalize(Vector2.UnitX),expected)<.001f;
                }
            }
            check(fan,"实际速度按逐刃偏移后的目标再叠加原扇面，出生中心与12速度保持");
            check(immutable&&easing,"偏移不在AI重抽，不改变原6帧速度缓入及之后的方向");
        }
    }
    private static void Network(Action<bool,string> check)
    {
        var (player,soul,hand)=Setup(SoulCurses.Bee|SoulCurses.Flower);Main.rand=new UnifiedRandom(Seed);
        var source=Launch(hand,soul,1)[0];var shot=(FlyingBladeShot)source.ModProjectile;var birth=shot.Birth;
        soul.Seals|=SoulCurses.Brain|SoulCurses.Cultist|SoulCurses.Temple;
        Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=1;
        Main.rand=new UnifiedRandom(9191);int next=new UnifiedRandom(9191).Next();
        var remote=Copy(source,Packet(shot),out int unread);var received=(FlyingBladeShot)remote.ModProjectile;
        check(unread==0&&received.Birth==birth&&birth.Offset!=Vector2.Zero,"首包保留出生时偏移，不按接收时已解咒的进度归零");
        check(Main.rand.Next()==next,"远端ReceiveExtraAI不消耗随机数");
        Main.rand=new UnifiedRandom(3131);next=new UnifiedRandom(3131).Next();
        for(int i=0;i<8;i++){received.AI();remote.position+=remote.velocity;}
        check(received.Birth==birth&&Main.rand.Next()==next,"旁观端AI不重抽出生快照");
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var npc=Target(player);source.Center=npc.Center;source.CritChance=0;source.Damage();
        check(npc.life<npc.lifeMax&&shot.DebugState.Contains("phase=Rotate"),"真实有效命中进入旋转后生成更新包");
        byte[] update=Packet(shot);Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=1;
        check(Apply(received,update)==0&&received.Birth==birth&&received.DebugState.Contains("phase=Rotate"),"阶段更新包保留同一Birth并精确消费");
        foreach(var offset in new[]{new Vector2(float.NaN,0),new Vector2(float.PositiveInfinity,0),new Vector2(0,float.NegativeInfinity),new Vector2(float.MaxValue,float.MaxValue),new Vector2(49,0),new Vector2(40,40)})
        {
            byte[] bad=ReplaceBirth(update,new(offset,false));
            check(Apply(received,bad)==0&&received.Birth.Offset==Vector2.Zero&&received.Birth.ThinbladeDisabled,"非法偏移经真实Shot更新包收敛为零偏移残缺刃");
        }
        check(Apply(received,ReplaceBirth(update,new(new Vector2(48,0),false)))==0&&received.Birth==new FlyingBladeBirth(new Vector2(48,0),false),"网络读取沿唯一全幅上限接受历史边界，不按当前零偏移进度夹掉");
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
    }
    private static void DisabledDamage(Action<bool,string> check)
    {
        var (player,soul,hand)=Setup(legacy:1<<(int)SoulCurse.Switching,mixed:true);Projectile selected=null;
        Main.rand=new UnifiedRandom(Seed);
        for(int attempt=0;attempt<32&&selected==null;attempt++)
        {
            var volley=Launch(hand,soul);
            selected=volley.FirstOrDefault(p=>((FlyingBladeShot)p.ModProjectile).HostType==ItemID.CopperShortsword&&((FlyingBladeShot)p.ModProjectile).Birth.ThinbladeDisabled);
        }
        if(selected==null)throw new Exception("固定种子下32轮实际Launch未找到残缺铜短剑");
        var shot=(FlyingBladeShot)selected.ModProjectile;var npc=Target(player);selected.Center=npc.Center;selected.CritChance=0;
        npc.immune[0]=17;int life=npc.life;int[] local=(int[])selected.localNPCImmunity.Clone(),global=(int[])npc.immune.Clone();uint serial=shot.ImpactSerial;
        selected.Damage();player.GetModPlayer<BlessingPlayer>().PostUpdate();
        check(npc.life==life&&local.SequenceEqual(selected.localNPCImmunity)&&global.SequenceEqual(npc.immune),"实际残缺碰撞不扣血，也不消费本地或全局命中免疫");
        check(npc.GetGlobalNPC<WoodCombat>().Contributions.Count==0&&!Main.projectile.Any(p=>p.active&&p.ModProjectile is OreFlyingSword),"残缺真实碰撞不施加木质状态或积攒百炼");
        check(npc.GetGlobalNPC<FlyingBladeMarks>().Ledger.Layers(0,soul.SoulId,Main.GameUpdateCount)==0&&shot.ImpactSerial==serial&&shot.DebugState.Contains("phase=Fly"),"残缺碰撞不积印、不消费命中事件或抢转旋转阶段");
        check(soul.YujianCharge==0&&npc.GetGlobalNPC<EnvironmentTarget>().Find(0,soul.SoulId)==null&&!Main.projectile.Any(p=>p.active&&p.ModProjectile is HolyHeavenStar),"残缺碰撞不消费充能、环境或神圣首击收益");
        // 经稳定的网络读取口替换为有效出生值，然后继续同一实体碰撞；不重建预算或免疫。
        var valid=new FlyingBladeBirth(shot.Birth.Offset,false);check(Apply(shot,ReplaceBirth(Packet(shot),valid))==0,"固定输入通过真实ExtraAI读取口切换为有效刃");
        selected.Damage();player.GetModPlayer<BlessingPlayer>().PostUpdate();
        check(npc.life<life&&selected.localNPCImmunity[npc.whoAmI]!=0,"同一实体转为有效后实际命中，证明残缺检查不是碰撞或所有者环境恒失效");
        check(WoodCombat.HasSalt(npc,0,soul.SoulId)&&WoodCombat.HasToxin(npc,0,soul.SoulId)&&Main.projectile.Any(p=>p.active&&p.ModProjectile is OreFlyingSword),"此前残缺未消费木质/矿石首击资格，有效碰撞仍可取得");
        check(npc.GetGlobalNPC<FlyingBladeMarks>().Ledger.Layers(0,soul.SoulId,Main.GameUpdateCount)>0&&soul.YujianCharge>0&&Main.projectile.Any(p=>p.active&&p.ModProjectile is HolyHeavenStar),"印记、御剑与神圣收益只在真实有效命中后出现");
    }
}
