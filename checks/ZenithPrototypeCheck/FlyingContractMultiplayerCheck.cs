using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 五合同真实多人场景；仅用正常装备/生成入口操作拥有端，钩子全部原样调用生产方法并只读采样。
public class FlyingContractMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private bool Enabled=>Environment.GetEnvironmentVariable("ZENITH_FLYING_CONTRACTS_MP")=="1"&&session.Enabled;
    private static FlyingContractMultiplayerCheck current;
    private const int Duration=2400;
    private static readonly string[] Names=["blunt-cursed3","blunt-weakened5","blunt-released","retire","far-scale"];
    private readonly Case[] cases=Names.Select(n=>new Case{Name=n}).ToArray();
    private readonly Dictionary<FlyingBladeShot,Life> lives=[];
    private MonoMod.RuntimeDetour.Hook packetHook;
    private delegate void PacketOriginal(global::ZenithReborn.ZenithReborn mod,BinaryReader reader,int who);
    private static readonly FieldInfo Travel=typeof(FlyingBladeShot).GetField("travel",BindingFlags.Instance|BindingFlags.NonPublic);
    private static readonly FieldInfo ReturnReserve=typeof(BlessingPlayer).GetField("returns",BindingFlags.Instance|BindingFlags.NonPublic);
    private bool entering,prepared,finished,worldReady,started,nativeAttempted;
    private int tick,waiting,configured=-1,targetIndex=-1,serverCase=-1,lastReport=-60,lifeSequence;
    private int scheduledSpawnDepth,inputQuiesceCalls,suppressedUseInputs,suppressedAnimations;
    private FlyingBladeShot farShot;
    private SoulBlade plannedNative;
    private readonly HashSet<SoulBlade> nativeSeen=[];
    private int retireAt=-1;
    private FlyingBladeShot retireOld,retireNew;
    private SoulItem soul;
    private float legalHostScale;
    private int legalPrefix;
    private Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    private int CurrentCase=>Index(tick);
    private static int Index(int frame)=>Math.Min(Math.Clamp(frame,0,Duration-1)/300,4);
    private static int Start(int index)=>index<4?index*300:1200;
    private static float TargetDistance(int index)=>index==4?5000:150;
    private NPC Target=>Main.npc.FirstOrDefault(n=>n.active&&n.ModNPC is FlyingContractTestTarget);
    private sealed class Case
    {
        public string Name{get;set;}
        public int TargetSlot{get;set;}=-1;
        public string PackageSha256{get;set;}="";
        public long TargetToken{get;set;}
        public int Launches{get;set;}
        public int ExpectedOwnerSpawns{get;set;}
        public int UnexpectedOwnerSpawns{get;set;}
        public int ExpectedNativeSpawns{get;set;}
        public int UnexpectedNativeSpawns{get;set;}
        public int ActivityFrames{get;set;}
        public int SourceErrors{get;set;}
        public int OwnerHits{get;set;}
        public long OwnerDamage{get;set;}
        public long ServerLifeLossAllSources{get;set;}
        public int ServerAcceptedReports{get;set;}
        public int ServerRejectedReports{get;set;}
        public int MaximumLedger{get;set;}
        public int SnapshotChanges{get;set;}
        public int RetiredPackets{get;set;}
        public int SentPackets{get;set;}
        public int SentRetiredPackets{get;set;}
        public int ReceivedPackets{get;set;}
        public int RetiredHitErrors{get;set;}
        public bool OwnerOldRetired{get;set;}
        public bool OwnerNewAlive{get;set;}
        public int OldIdentity{get;set;}=-1;
        public int NewIdentity{get;set;}=-1;
        public int CompleteReturns{get;set;}
        public bool ReserveBeforeFarLaunch{get;set;}
        public bool ReserveAtActualKill{get;set;}
        public bool ReserveBeforeNative{get;set;}
        public bool ReserveAfterNative{get;set;}
        public int ReturnIdentity{get;set;}=-1;
        public int ReturnTick{get;set;}=-1;
        public float ReturnDistance{get;set;}=-1;
        public bool NativeReturnArmed{get;set;}
        public int NativeIdentity{get;set;}=-1;
        public List<Life> Lives{get;set;}=[];
        public List<object> Reports{get;set;}=[];
        public List<object> WireSamples{get;set;}=[];
        public List<object> InputSamples{get;set;}=[];
        public string Screenshot{get;set;}="";
        public string ScreenshotSha256{get;set;}="";
        public int ScreenshotTick{get;set;}
    }
    private sealed class Life
    {
        public int CaseIndex{get;set;}
        public int Sequence{get;set;}
        public int Owner{get;set;}
        public int Identity{get;set;}
        public int Weapon{get;set;}
        public int Slot{get;set;}
        public int Ordinal{get;set;}
        public string SoulId{get;set;}="";
        public int FirstTick{get;set;}
        public bool FirstWire{get;set;}
        public float FirstDistance{get;set;}
        public float FirstScale{get;set;}
        public float FirstProjectileScale{get;set;}
        public float FirstX{get;set;}
        public float FirstY{get;set;}
        public float FirstCenterX{get;set;}
        public float FirstCenterY{get;set;}
        public float BirthX{get;set;}
        public float BirthY{get;set;}
        public bool ThinbladeDisabled{get;set;}
        public int FirstLife{get;set;}
        public int Width{get;set;}
        public int Height{get;set;}
        public int ActiveFrames{get;set;}
        public int PositiveHits{get;set;}
        public int MaximumLedger{get;set;}
        public float MaximumDistance{get;set;}
        public float MaximumTravel{get;set;}
        public bool RetiredSeen{get;set;}
        public int RetiredPackets{get;set;}
        public int SentPackets{get;set;}
        public int SentRetiredPackets{get;set;}
        public int ReceivedPackets{get;set;}
        public bool ExpectedOwnerSpawn{get;set;}
        public bool QualifiedReturn{get;set;}
        public bool Killed{get;set;}
        public int KillTick{get;set;}
        public string KillReason{get;set;}="";
    }
    public override void Load()
    {
        if(!Enabled)return;current=this;
        if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        packetHook=new(typeof(global::ZenithReborn.ZenithReborn).GetMethod("HandlePacket"),typeof(FlyingContractMultiplayerCheck).GetMethod(nameof(Packet),flags));
    }
    public override void Unload()
    {Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;packetHook?.Dispose();if(current==this)current=null;}
    public override void OnWorldLoad(){if(!Enabled)return;worldReady=true;if(Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}}
    public override void OnWorldUnload()=>worldReady=false;
    internal static void QuiesceInput(Player player,string site)
    {
        var f=current;if(f==null||!f.Enabled||Main.dedServ||Main.gameMenu||player.whoAmI!=Main.myPlayer)return;
        f.inputQuiesceCalls++;
        bool use=player.controlUseItem||player.controlUseTile||Main.mouseLeft||Main.mouseRight;
        if(use)f.suppressedUseInputs++;if(player.itemAnimation>0||player.itemTime>0)f.suppressedAnimations++;
        var c=f.cases[f.CurrentCase];
        if((use||player.itemAnimation>0||player.itemTime>0)&&c.InputSamples.Count<24)
            c.InputSamples.Add(new{tick=f.tick,site,player.controlUseItem,player.controlUseTile,Main.mouseLeft,Main.mouseRight,player.itemAnimation,player.itemTime});
        // 只清隔离本机输入与物品动画，不清蓄刃、冷却、返回储备或任何生产命中账本。
        Main.mouseLeft=Main.mouseRight=false;Main.mouseLeftRelease=Main.mouseRightRelease=true;
        player.controlUseItem=player.controlUseTile=false;player.releaseUseItem=true;player.channel=false;player.altFunctionUse=0;
        player.itemAnimation=player.itemTime=player.itemAnimationMax=player.itemTimeMax=player.reuseDelay=0;
        player.controlLeft=player.controlRight=player.controlUp=player.controlDown=player.controlJump=false;
    }
    private bool HasReturnReserve()
    {
        if(soul==null||ReturnReserve?.GetValue(Main.LocalPlayer.GetModPlayer<BlessingPlayer>()) is not HashSet<BlessingHost> reserve)
            throw new Exception("不能只读取得真实BlessingPlayer返回储备集合");
        return reserve.Contains(new BlessingHost(soul.SoulId,0,ItemID.BluePhaseblade));
    }
    private void Enter(GameTime time)
    {
        if(!Enabled||Main.dedServ||finished)return;
        try
        {
            if(prepared&&Main.gameMenu)throw new Exception("飞刃合同场景未完成就断开连接："+Main.statusText);
            if(entering||!Main.gameMenu||Main.menuMode!=0)return;entering=true;session.Connect("FC_");
        }
        catch(Exception ex){Abort(ex);}
    }
    private void Prepare(Player player)
    {
        soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId=session.SoulId(session.Role);soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
        var host=new Item(ItemID.BluePhaseblade);
        if(!host.Prefix(PrefixID.Massive)||host.scale<=1)
        {host=new Item(ItemID.BluePhaseblade);if(!host.Prefix(PrefixID.Large)||host.scale<=1)throw new Exception("蓝相位剑未取得真实Massive/Large词缀尺寸");}
        soul.Hosts[0]=host;legalHostScale=host.scale;legalPrefix=host.prefix;player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();prepared=true;Configure(player,0);
    }
    private void Configure(Player player,int index)
    {
        if(configured==index)return;soul.Seals=SoulCurses.All;
        if(index<3)
        {
            // 这些场景仅解除归鞘，不授予轮转，防止前轮返还额外斩痕污染下一场真实次数。
            soul.Seals&=~SoulCurses.Skeleton;
            soul.Seals&=~(SoulCurses.Flesh|SoulCurses.Queen|SoulCurses.Empress);
            if(index>=1)soul.Seals|=SoulCurses.Flesh;
            if(index>=2)soul.Seals|=SoulCurses.Queen;
        }
        else if(index==3)soul.Seals&=~(SoulCurses.Eater|SoulCurses.Skeleton);
        soul.RefreshStats();
        if(soul.Active.Count()!=1||soul.Supports.Any()||!FlyingBladeFamily.Enabled(soul)||soul.HostedWood.Count!=0||
            soul.Hosts[0].type!=ItemID.BluePhaseblade||soul.Hosts[0].prefix is not (PrefixID.Massive or PrefixID.Large)||soul.Hosts[0].scale<=1)
            throw new Exception("合同组合不再是带真实尺寸词缀的独立蓝相位剑");
        configured=index;NetMessage.SendData(MessageID.SyncEquipment,number:player.whoAmI,number2:0);
        NetMessage.SendData(MessageID.PlayerControls,number:player.whoAmI);
    }
    public override void PostUpdateEverything()
    {
        if(!Enabled||finished||(Main.dedServ?!worldReady:Main.gameMenu))return;
        try
        {
            if(Main.dedServ){Server();return;}
            var player=Main.LocalPlayer;QuiesceInput(player,"PostUpdateEverything");Main.hideUI=true;Main.mapStyle=0;Main.mapFullscreen=false;Main.playerInventory=false;
            player.Center=Anchor;player.velocity=Vector2.Zero;player.immune=true;player.immuneTime=60;player.statLife=player.statLifeMax2;
            if(!prepared)Prepare(player);
            var target=Target;if(target==null){if(++waiting>9000)throw new Exception("等待真实合同目标超时");return;}
            tick=Math.Max(tick,(int)target.ai[0]);Configure(player,CurrentCase);Observe(target);
            if(session.Role=="owner"&&tick<Duration)Owner(player,target);
            if(tick-lastReport>=60){lastReport=tick;Write(false,"running");}
            if(tick>=Duration){finished=true;Write(Passed(),"completed");Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();}
        }
        catch(Exception ex){Abort(ex);}
    }
    private void Owner(Player player,NPC target)
    {
        int index=CurrentCase,elapsed=tick-Start(index);var c=cases[index];
        if(c.Launches==0&&elapsed>=120&&elapsed<=165)
        {
            var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=1;hand.AimOverride=Anchor+new Vector2(TargetDistance(index),0);
            if(index==4)
            {
                c.ReserveBeforeFarLaunch=HasReturnReserve();
                if(c.ReserveBeforeFarLaunch)throw new Exception("远程场出生前已有未计划返回储备，不能制造空白基线");
            }
            scheduledSpawnDepth++;
            try
            {
                if(index==3)
                {
                    player.GetModPlayer<SoulSwingPlayer>().Begin(soul);
                    retireOld=Main.projectile.Where(p=>p.active&&p.owner==player.whoAmI&&p.ModProjectile is FlyingBladeShot).Select(p=>(FlyingBladeShot)p.ModProjectile).Single();
                    c.OldIdentity=retireOld.Projectile.identity;retireAt=tick+20;
                }
                else if(!hand.Launch(soul))throw new Exception("真实合同手掷未生成："+c.Name);
            }
            finally{scheduledSpawnDepth--;}
            c.Launches++;
        }
        if(index==3&&c.Launches==1&&tick>=retireAt)
        {
            var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=1;hand.AimOverride=target.Center;
            scheduledSpawnDepth++;try{player.GetModPlayer<SoulSwingPlayer>().Begin(soul);}finally{scheduledSpawnDepth--;}c.Launches++;
            c.OwnerOldRetired=retireOld!=null&&retireOld.Retired&&retireOld.CanDamage()==false;
            retireNew=Main.projectile.Where(p=>p.active&&p.owner==player.whoAmI&&p.ModProjectile is FlyingBladeShot&& !ReferenceEquals(p.ModProjectile,retireOld)).Select(p=>(FlyingBladeShot)p.ModProjectile).Single();
            c.OwnerNewAlive=retireNew.Projectile.active&&!retireNew.Retired;
            c.NewIdentity=retireNew.Projectile.identity;
        }
        if(index==4&&c.CompleteReturns>0&&!nativeAttempted)
        {
            nativeAttempted=true;
            c.ReserveBeforeNative=HasReturnReserve();
            if(!c.ReserveBeforeNative)throw new Exception("真实远程归来后的储备被非计划攻击提前消费");
            // 直接走现有真实主剑生成入口，读取其实际ConsumeReturn结果，不直接调用祝福或伤害方法。
            int id=soul.EmitBlade(player,soul.Hosts[0],0,1);
            if(id<0||id>=Main.maxProjectiles||Main.projectile[id].ModProjectile is not SoulBlade native)throw new Exception("真实返还后继主剑未生成");
            plannedNative=native;c.NativeIdentity=Main.projectile[id].identity;c.NativeReturnArmed=native.Blessings.ReturnArmed;
            c.ReserveAfterNative=HasReturnReserve();
            if(!c.NativeReturnArmed||c.ReserveAfterNative)throw new Exception("真实后继主剑没有消费本宿主返回储备");
        }
    }
    private void Server()
    {
        var peers=Main.player.Where(p=>p.active&&p.name.StartsWith("FC_",StringComparison.Ordinal)).ToArray();
        if(!started)
        {
            if(!new[]{"owner","observer"}.All(role=>peers.Any(p=>p.name=="FC_"+role&&p.inventory[0].ModItem is SoulItem s&&s.SoulId==session.SoulId(role))))
            {if(++waiting%60==0)Write(false,"waiting players");return;}started=true;
        }
        tick++;int index=CurrentCase;
        // 隔离世界只留合同目标，避免五千像素途中撞到自然刷新的其他敌人而提前旋转。
        foreach(var npc in Main.ActiveNPCs)
            if(npc.ModNPC is not FlyingContractTestTarget){npc.active=false;NetMessage.SendData(MessageID.SyncNPC,number:npc.whoAmI);}
        var held=peers.FirstOrDefault(p=>p.name=="FC_owner")?.inventory[0].ModItem as SoulItem;
        if(held==null||held.Active.Count()!=1||held.Supports.Any()||held.Hosts[0].type!=ItemID.BluePhaseblade||
            held.Hosts[0].prefix is not (PrefixID.Massive or PrefixID.Large)||held.Hosts[0].scale<=1)throw new Exception("服务端真实蓝相位词缀/单主槽装备不成立");
        legalHostScale=held.Hosts[0].scale;legalPrefix=held.Hosts[0].prefix;
        if(serverCase!=index)
        {
            if(targetIndex>=0&&targetIndex<Main.maxNPCs){Main.npc[targetIndex].active=false;NetMessage.SendData(MessageID.SyncNPC,number:targetIndex);}
            targetIndex=NPC.NewNPC(new EntitySource_Misc("FlyingContractMultiplayerCheck"),(int)(Anchor.X+TargetDistance(index)),(int)Anchor.Y,ModContent.NPCType<FlyingContractTestTarget>());
            if(targetIndex<0||targetIndex>=Main.maxNPCs)throw new Exception("合同目标创建失败");serverCase=index;
        }
        var target=Main.npc[targetIndex];if(!target.active)throw new Exception("百万生命合同目标意外消失");
        target.Center=Anchor+new Vector2(TargetDistance(index),0);target.velocity=Vector2.Zero;target.ai[0]=tick;target.ai[1]=index;
        if(tick%5==0||tick>=Duration)target.netUpdate=true;
        var c=cases[index];var probe=(FlyingContractTestTarget)target.ModNPC;
        if(probe.PreviousLife>=0&&target.life<probe.PreviousLife)c.ServerLifeLossAllSources+=probe.PreviousLife-target.life;
        probe.PreviousLife=target.life;Observe(target);
        if(tick%30==0)Write(false,"running");
        if(tick>=Duration){finished=true;Write(Passed(),"completed");}
    }
    private Life Attach(FlyingBladeShot shot,bool wire)
    {
        if(lives.TryGetValue(shot,out var existing))return existing;
        var p=shot.Projectile;var life=new Life{CaseIndex=CurrentCase,Sequence=lifeSequence++,Owner=p.owner,Identity=p.identity,FirstTick=tick,FirstWire=wire,
            FirstDistance=shot.Flight.Distance,FirstScale=shot.Flight.Scale,FirstProjectileScale=p.scale,FirstLife=p.timeLeft,Width=p.width,Height=p.height,
            FirstX=p.position.X,FirstY=p.position.Y,FirstCenterX=p.Center.X,FirstCenterY=p.Center.Y,
            BirthX=shot.Birth.Offset.X,BirthY=shot.Birth.Offset.Y,ThinbladeDisabled=shot.Birth.ThinbladeDisabled};
        lives[shot]=life;cases[life.CaseIndex].PackageSha256=session.PackageHash;cases[life.CaseIndex].Lives.Add(life);return life;
    }
    private bool Tracked(Projectile p)=>p.ModProjectile is FlyingBladeShot&&p.owner>=0&&p.owner<Main.maxPlayers&&Main.player[p.owner].name=="FC_owner";
    private void Observe(NPC target)
    {
        var c=cases[CurrentCase];long token=target.GetGlobalNPC<CavernSwordTarget>().Token;
        if(c.TargetSlot<0&&token>0){c.TargetSlot=target.whoAmI;c.TargetToken=token;}
        bool active=false;
        foreach(var p in Main.ActiveProjectiles)
        {
            if(session.Role=="owner"&&p.owner==Main.myPlayer&&p.ModProjectile is SoulBlade native&&
                p.GetGlobalProjectile<SoulSource>().SoulId==session.SoulId("owner")&&nativeSeen.Add(native))
            {if(ReferenceEquals(native,plannedNative))c.ExpectedNativeSpawns++;else c.UnexpectedNativeSpawns++;}
            if(!Tracked(p))continue;active=true;var shot=(FlyingBladeShot)p.ModProjectile;var life=Attach(shot,false);var entry=cases[life.CaseIndex];
            var source=p.GetGlobalProjectile<SoulSource>();
            if(life.ActiveFrames==0)
            {
                life.Weapon=source.SourceWeapon;life.Slot=source.HostSlot;life.Ordinal=source.PrimaryOrdinal;life.SoulId=source.SoulId;
                if(source.SoulId!=session.SoulId("owner")||source.SourceWeapon!=ItemID.BluePhaseblade||source.HostSlot!=0||source.PrimaryOrdinal!=0||
                    p.width!=16||p.height!=16||!float.IsFinite(shot.Flight.Scale)||shot.Flight.Scale<=1||
                    Math.Abs(p.scale-shot.Flight.Scale)>.001f||Math.Abs(shot.Flight.Scale-legalHostScale)>.001f||
                    life.ThinbladeDisabled||life.BirthX!=0||life.BirthY!=0||
                    Math.Abs(shot.Flight.Distance-(life.CaseIndex==4?5000:600))>.01f||session.Role!="owner"&&!life.FirstWire)entry.SourceErrors++;
            }
            else if(source.SoulId!=life.SoulId||source.SourceWeapon!=life.Weapon||source.HostSlot!=life.Slot||source.PrimaryOrdinal!=life.Ordinal||
                shot.Flight.Distance!=life.FirstDistance||shot.Flight.Scale!=life.FirstScale||shot.Birth.Offset.X!=life.BirthX||
                shot.Birth.Offset.Y!=life.BirthY||shot.Birth.ThinbladeDisabled!=life.ThinbladeDisabled)
                entry.SnapshotChanges++;
            life.ActiveFrames++;life.RetiredSeen|=shot.Retired;
            life.MaximumLedger=Math.Max(life.MaximumLedger,shot.Combat.Hits(target));entry.MaximumLedger=Math.Max(entry.MaximumLedger,life.MaximumLedger);
            life.MaximumDistance=Math.Max(life.MaximumDistance,Vector2.Distance(p.Center,Main.player[p.owner].Center));
            life.MaximumTravel=Math.Max(life.MaximumTravel,(float)Travel.GetValue(shot));
        }
        if(active)c.ActivityFrames++;
    }
    internal static void Wire(Projectile projectile,bool sending)
    {
        var f=current;if(f==null||!f.Enabled||!f.Tracked(projectile))return;
        var shot=(FlyingBladeShot)projectile.ModProjectile;var life=f.Attach(shot,!sending);var c=f.cases[life.CaseIndex];
        if(sending)
        {life.SentPackets++;c.SentPackets++;if(shot.Retired){life.SentRetiredPackets++;c.SentRetiredPackets++;}}
        else
        {life.ReceivedPackets++;c.ReceivedPackets++;if(shot.Retired){life.RetiredSeen=true;life.RetiredPackets++;c.RetiredPackets++;}}
        if(c.WireSamples.Count<96)c.WireSamples.Add(new{tick=f.tick,sending,role=f.session.Role,projectile.owner,projectile.identity,
            retired=shot.Retired,projectile.netUpdate,projectile.netSpam,projectile.timeLeft,projectile.damage,profile=shot.DebugState});
    }
    private static void Packet(PacketOriginal original,global::ZenithReborn.ZenithReborn mod,BinaryReader reader,int who)
    {
        var f=current;long position=reader.BaseStream.Position;int identity=-1,index=-1,netId=0;bool report=false;
        try{if(reader.ReadByte() is 13 or 15){identity=reader.ReadInt32();index=reader.ReadInt16();netId=reader.ReadInt32();report=true;}}
        finally{reader.BaseStream.Position=position;}
        var p=report&&Main.netMode==NetmodeID.Server?Main.projectile.FirstOrDefault(p=>p.active&&p.owner==who&&p.identity==identity&&p.ModProjectile is FlyingBladeShot):null;
        var target=index>=0&&index<Main.maxNPCs?Main.npc[index]:null;var shot=p?.ModProjectile as FlyingBladeShot;
        int before=shot?.Combat.Hits(target)??0;original(mod,reader,who);
        if(f==null||!f.Enabled||Main.netMode!=NetmodeID.Server||!report)return;
        int after=shot?.Combat.Hits(target)??0;int ci=shot!=null&&f.lives.TryGetValue(shot,out var found)?found.CaseIndex:f.CurrentCase;var c=f.cases[ci];
        int delta=after-before;if(delta>0)c.ServerAcceptedReports+=delta;else c.ServerRejectedReports++;
        c.MaximumLedger=Math.Max(c.MaximumLedger,after);
        if(shot!=null&&shot.Retired&&delta>0)c.RetiredHitErrors++;
        if(c.Reports.Count<64)c.Reports.Add(new{tick=f.tick,who,identity,index,netId,before,after,delta,active=p?.active??false,damage=p?.damage??0,
            retired=shot?.Retired??false,profile=shot?.DebugState??"missing",distance=p!=null&&target!=null?Vector2.Distance(p.Center,target.Center):-1});
    }
    internal static void Spawned(Projectile p)
    {
        var f=current;if(f==null||!f.Enabled||!f.Tracked(p))return;var shot=(FlyingBladeShot)p.ModProjectile;var life=f.Attach(shot,false);
        if(f.session.Role!="owner"||p.owner!=Main.myPlayer)return;var c=f.cases[life.CaseIndex];
        life.ExpectedOwnerSpawn=f.scheduledSpawnDepth>0;
        if(life.ExpectedOwnerSpawn){c.ExpectedOwnerSpawns++;if(life.CaseIndex==4)f.farShot=shot;}
        else c.UnexpectedOwnerSpawns++;
    }
    internal static void Hit(Projectile p,NPC target,int damage)
    {
        var f=current;if(f==null||!f.Enabled||f.finished||f.session.Role!="owner"||p.owner!=Main.myPlayer||damage<=0||!f.Tracked(p)||target.ModNPC is not FlyingContractTestTarget)return;
        var shot=(FlyingBladeShot)p.ModProjectile;var life=f.Attach(shot,false);var c=f.cases[life.CaseIndex];life.PositiveHits++;c.OwnerHits++;c.OwnerDamage+=damage;
        life.MaximumLedger=Math.Max(life.MaximumLedger,shot.Combat.Hits(target));c.MaximumLedger=Math.Max(c.MaximumLedger,life.MaximumLedger);
        if(shot.Retired||ReferenceEquals(shot,f.retireOld)&&f.retireAt>=0&&f.tick>=f.retireAt)c.RetiredHitErrors++;
    }
    internal static void Killed(Projectile p)
    {
        var f=current;if(f==null||!f.Enabled||!f.Tracked(p))return;var shot=(FlyingBladeShot)p.ModProjectile;var life=f.Attach(shot,false);
        bool repeated=life.Killed;
        life.Killed=true;life.KillTick=f.tick;life.KillReason=shot.KillReason;life.RetiredSeen|=shot.Retired;
        if(repeated||f.session.Role!="owner"||p.owner!=Main.myPlayer||life.CaseIndex!=4||!ReferenceEquals(shot,f.farShot))return;
        var c=f.cases[4];float distance=Vector2.Distance(p.Center,Main.player[p.owner].Center);
        // 三个独立事实同时成立才承认实际归来：生产back结束、确实近身、真实返回集合已经授予本宿主储备。
        // 引擎Kill在通知Global前已把timeLeft清零；生产的back原因和近身位置才是归来依据。
        if(!shot.Retired&&shot.KillReason.StartsWith("kill: back=")&&distance<24)
        {
            c.ReturnDistance=distance;c.ReturnIdentity=p.identity;c.ReturnTick=f.tick;c.ReserveAtActualKill=f.HasReturnReserve();
            if(c.ReserveAtActualKill&&!life.QualifiedReturn){life.QualifiedReturn=true;c.CompleteReturns++;}
        }
    }
    private void Capture(GameTime time)
    {
        if(!Enabled||Main.dedServ||Main.gameMenu||finished||!prepared||tick>=Duration)return;var c=cases[CurrentCase];if(c.Screenshot.Length>0)return;
        bool visible=Main.projectile.Any(p=>p.active&&Tracked(p)&&p.ModProjectile is FlyingBladeShot shot&&
            (CurrentCase==3?shot.Retired&&(session.Role=="owner"||c.RetiredPackets>0):!shot.Retired));
        if(!visible)return;
        try{string name=session.Role+"-"+c.Name+".png";session.Capture(name);c.Screenshot=name;c.ScreenshotTick=tick;
            c.ScreenshotSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(session.Output,name)))).ToLowerInvariant();}
        catch(Exception ex){Abort(ex);}
    }
    private bool Passed()
    {
        if(tick<Duration||Main.player.Count(p=>p.active&&p.name.StartsWith("FC_",StringComparison.Ordinal))!=2||
            cases.Any(c=>c.TargetSlot<0||c.TargetToken<=0||c.SourceErrors!=0||c.SnapshotChanges!=0||c.RetiredHitErrors!=0||c.ActivityFrames<=0||c.Lives.Count==0))return false;
        if(session.Role=="owner"&&(inputQuiesceCalls==0||cases.Where((c,index)=>c.ExpectedOwnerSpawns!=(index==3?2:1)||c.UnexpectedOwnerSpawns!=0||c.UnexpectedNativeSpawns!=0).Any()))return false;
        if(session.Role!="server"&&cases.Any(c=>c.Screenshot.Length==0))return false;
        for(int i=0;i<3;i++)
        {
            var c=cases[i];int count=session.Role=="server"?c.ServerAcceptedReports:c.OwnerHits;
            if(session.Role!="observer"&&(i==0?count!=3:i==1?count!=5:count<=5))return false;
            if(session.Role!="observer"&&c.MaximumLedger!=count)return false;
            // 远端预测移除后可以由原始identity重新建体，独立记录重建，不把它算成一次新发射。
            if(c.Lives.Select(l=>(l.Owner,l.Identity)).Distinct().Count()!=1)return false;
        }
        var retired=cases[3];if(session.Role=="owner"&&(!retired.OwnerOldRetired||!retired.OwnerNewAlive||retireNew==null||!lives.TryGetValue(retireNew,out var fresh)||fresh.PositiveHits<=0))return false;
        if(session.Role!="owner"&&retired.RetiredPackets<=0||session.Role=="owner"&&retired.SentRetiredPackets<=0)return false;
        var rounds=retired.Lives.OrderBy(l=>l.Sequence).GroupBy(l=>(l.Owner,l.Identity)).ToArray();
        if(rounds.Length!=2||!rounds[0].Any(l=>l.RetiredSeen)||rounds[1].Any(l=>l.RetiredSeen)||
            session.Role=="server"&&rounds[1].Max(l=>l.MaximumLedger)<=0)return false;
        if(session.Role=="server"&&rounds.Sum(group=>group.Max(l=>l.MaximumLedger))!=retired.ServerAcceptedReports)return false;
        if(session.Role!="owner"){retired.OldIdentity=rounds[0].Key.Identity;retired.NewIdentity=rounds[1].Key.Identity;}
        var far=cases[4];if(far.Lives.Any(l=>l.FirstDistance!=5000||l.FirstScale<=1)||
            far.Lives.OrderBy(l=>l.FirstTick).First().FirstLife<=600||far.Lives.Max(l=>l.MaximumDistance)<4800||
            far.Lives.Select(l=>(l.Owner,l.Identity)).Distinct().Count()!=1)return false;
        if(session.Role=="owner"&&(far.OwnerHits<=0||far.MaximumLedger!=far.OwnerHits)||
            session.Role=="server"&&(far.ServerAcceptedReports<=0||far.MaximumLedger!=far.ServerAcceptedReports))return false;
        if(session.Role=="owner"&&(far.CompleteReturns!=1||far.ReturnDistance<0||far.ReturnDistance>=24||far.ReserveBeforeFarLaunch||
            !far.ReserveAtActualKill||!far.ReserveBeforeNative||far.ReserveAfterNative||!far.NativeReturnArmed||far.ExpectedNativeSpawns!=1||
            !far.Lives.Any(l=>l.QualifiedReturn&&l.Killed&&l.KillReason.StartsWith("kill: back="))))return false;
        return session.Role!="server"||cases.All(c=>c.ServerLifeLossAllSources>0);
    }
    private void Abort(Exception exception){finished=true;session.Fail(exception);Write(false,"exception");if(!Main.dedServ)Main.instance.Exit();}
    private void Write(bool passed,string state)
    {
        Directory.CreateDirectory(session.Output);
        string json=JsonSerializer.Serialize(new{role=session.Role,passed,state,tick,duration=Duration,netMode=Main.netMode,player=Main.myPlayer,
            worldReady=Main.dedServ?worldReady:!Main.gameMenu,flyingContractSetup=true,actualClients=Main.player.Count(p=>p.active&&p.name.StartsWith("FC_",StringComparison.Ordinal)),
            clients=Main.player.Where(p=>p.active).Select(p=>new{p.whoAmI,p.name,heldSoul=(p.HeldItem.ModItem as SoulItem)?.SoulId,
                host=(p.HeldItem.ModItem as SoulItem)?.Hosts[0].type??0,prefix=(int)((p.HeldItem.ModItem as SoulItem)?.Hosts[0].prefix??0),scale=(p.HeldItem.ModItem as SoulItem)?.Hosts[0].scale??0}).ToArray(),
            ownerSoulId=session.SoulId("owner"),observerSoulId=session.SoulId("observer"),legalPrefix,legalHostScale,
            inputQuiesceCalls,suppressedUseInputs,suppressedAnimations,probeRevision="T142M2-native-wire-and-real-reserve",
            productionPackageSha256=session.PackageHash,cases,captured=cases.Count(c=>c.Screenshot.Length>0),screenAvailable=!Main.dedServ,
            naturalGameplayTested=false,fullModMultiplayerTested=false,damageAttribution="服务器生命差只观测原版网络实际伤害；不由服务器代执行Projectile.Damage。"},
            new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        File.WriteAllText(Path.Combine(session.Output,session.Role+".json"),json);
    }
}

// 固定目标是独立无重力实体，单场只存在一只，不叠加木矿、印记或召唤物伤害。
public class FlyingContractTestTarget : ModNPC
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_FLYING_CONTRACTS_MP")=="1";
    public override string Texture=>"Terraria/Images/NPC_"+NPCID.Zombie;
    internal int PreviousLife=-1;
    public override void SetDefaults()
    {NPC.width=32;NPC.height=48;NPC.lifeMax=1000000;NPC.damage=NPC.defense=0;NPC.noGravity=NPC.noTileCollide=true;NPC.knockBackResist=0;NPC.aiStyle=-1;}
    public override bool CheckActive()=>false;
    public override void AI()=>NPC.timeLeft=750;
}

// 仅记录实际生命周期与命中回调，不修改生产预算，不调用命中或控制入口。
public class FlyingContractProbe : GlobalProjectile
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_FLYING_CONTRACTS_MP")=="1";
    public override void OnSpawn(Projectile p,IEntitySource source)=>FlyingContractMultiplayerCheck.Spawned(p);
    public override void OnHitNPC(Projectile p,NPC target,NPC.HitInfo hit,int damageDone)=>FlyingContractMultiplayerCheck.Hit(p,target,damageDone);
    public override void OnKill(Projectile p,int timeLeft)=>FlyingContractMultiplayerCheck.Killed(p);
    // 零载荷：不写入或读取任何生产字节；框架先完成ModProjectile，再进入GlobalProjectile的接收钩子。
    public override void SendExtraAI(Projectile p,BitWriter bits,BinaryWriter writer)=>FlyingContractMultiplayerCheck.Wire(p,true);
    public override void ReceiveExtraAI(Projectile p,BitReader bits,BinaryReader reader)=>FlyingContractMultiplayerCheck.Wire(p,false);
}

// 输入清理发生在玩家输入形成后，并在物品检查前再次确认，避免真实鼠标残留触发额外齐射。
public class FlyingContractInput : ModPlayer
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_FLYING_CONTRACTS_MP")=="1";
    public override void SetControls()=>FlyingContractMultiplayerCheck.QuiesceInput(Player,"SetControls");
    public override bool PreItemCheck(){FlyingContractMultiplayerCheck.QuiesceInput(Player,"PreItemCheck");return true;}
}
