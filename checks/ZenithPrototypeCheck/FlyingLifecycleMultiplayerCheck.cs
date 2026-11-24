using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 飞刃真实迟加入、活动中断线与同角色重连。三进程只调用真实发射入口，命中仍由生产网络处理。
public class FlyingLifecycleMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private static FlyingLifecycleMultiplayerCheck current;
    private MonoMod.RuntimeDetour.Hook packetHook;
    private delegate void PacketOriginal(global::ZenithReborn.ZenithReborn mod,BinaryReader reader,int who);
    private static readonly FieldInfo ImpactField=typeof(FlyingBladeShot).GetField("impact",BindingFlags.Instance|BindingFlags.NonPublic);
    private static readonly FieldInfo PendingField=typeof(FlyingBladeShot).GetField("pendingImpact",BindingFlags.Instance|BindingFlags.NonPublic);
    private bool Enabled=>Environment.GetEnvironmentVariable("ZENITH_FLYING_LIFECYCLE_MP")=="1"&&session.Enabled;
    private bool entering,prepared,finished,worldReady,lateJoinCaptured,launchInProgress;
    private int tick,lastReport,stateTimeout;
    private string state="starting";
    private SoulItem soul;
    private Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    private NPC Target=>Main.npc.FirstOrDefault(n=>n.active&&n.ModNPC is FlyingLifecycleTestTarget);
    private string ReportName=>session.Reconnect?session.Role+"-reconnect":session.Role;
    private string DisconnectRequest=>Path.Combine(session.Output,"disconnect.request");

    private int launches,ownerHits,unexpectedShotsBeforeLaunch;
    private bool reconnectLaunched;
    private int activeAtDisconnect;
    private readonly Dictionary<FlyingBladeShot,uint> lateSerials=[],reconnectSerials=[];
    private readonly HashSet<FlyingBladeShot> oldShots=[];
    private readonly List<object> afterDisconnectEvents=[];
    private readonly HashSet<Projectile> burstsSeen=[];
    private int lateJoinShots,expiredJoinEvents,expiredReplayErrors,remoteImpacts,reconnectImpacts;
    private int oldOwnerSlot=-1,ownerMissingTick=-1,cleanupFrames=-1,oldDamageErrors,postDisconnectBursts;
    private bool sawDisconnect,sawReconnect,captureLate,captureReconnect,capturedLate,capturedReconnect;

    private int firstHitTick=-1,observerFirstSeen=-1,ownerLeftTick=-1,reconnectSeenTick=-1,serverCleanupFrames=-1;
    private int ownerSlot=-1,acceptedInitial,acceptedAfterDisconnect,acceptedAfterReconnect,otherPlayerAccepted,observerControlLaunches,marksAfterDisconnect=-1,marksAtReconnect=-1;
    private bool ownerEverSeen;

    public override void Load()
    {
        if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}
        if(!Enabled)return;current=this;
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        packetHook=new(typeof(global::ZenithReborn.ZenithReborn).GetMethod("HandlePacket"),typeof(FlyingLifecycleMultiplayerCheck).GetMethod(nameof(Packet),flags));
    }
    public override void Unload()
    {Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;packetHook?.Dispose();if(current==this)current=null;}
    public override void OnWorldLoad(){if(!Enabled)return;worldReady=true;if(Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}}
    public override void OnWorldUnload()=>worldReady=false;

    private void Enter(GameTime time)
    {
        if(!Enabled||Main.dedServ||finished)return;
        try
        {
            if(prepared&&Main.gameMenu)throw new Exception("飞刃生命周期场景未完成就断开连接："+Main.statusText);
            if(entering||!Main.gameMenu||Main.menuMode!=0)return;entering=true;session.Connect("FL_");
        }catch(Exception ex){Abort(ex);}
    }
    private void Prepare(Player player)
    {
        soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId=session.SoulId(session.Role);soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
        int[] hosts=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade];
        for(int i=0;i<hosts.Length;i++)soul.Hosts[i]=new Item(hosts[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();prepared=true;
        NetMessage.SendData(MessageID.SyncEquipment,number:player.whoAmI,number2:0);
    }
    public override void PostUpdateEverything()
    {
        if(!Enabled||finished||(Main.dedServ?!worldReady:Main.gameMenu))return;
        try
        {
            tick++;
            if(Main.dedServ){Server();return;}
            var player=Main.LocalPlayer;Main.hideUI=true;Main.mapStyle=0;Main.mapFullscreen=false;Main.playerInventory=false;
            player.Center=Anchor;player.velocity=Vector2.Zero;player.immune=true;player.immuneTime=60;player.statLife=player.statLifeMax2;
            if(!prepared)Prepare(player);
            var target=Target;if(target==null){if(tick-lastReport>=60){lastReport=tick;Write(false,"waiting-target");}Timeout();return;}
            if(session.Role=="owner")Owner(player,target);else Observer(target);
            // 已写出的结束或断线回执不能在同一帧被周期状态覆盖。
            if(finished)return;
            if(tick-lastReport>=20){lastReport=tick;Write(false,state);}
            Timeout();
        }catch(Exception ex){Abort(ex);}
    }
    private void Timeout()
    {
        if(tick<7200)return;throw new Exception("飞刃生命周期场景超时："+state);
    }
    private static Player FindOwner()=>Main.player.FirstOrDefault(p=>p.active&&p.name=="FL_owner");
    private static Player FindObserver()=>Main.player.FirstOrDefault(p=>p.active&&p.name=="FL_observer");
    private static bool HasSoul(Player player,string role)=>player.inventory[0].ModItem is SoulItem soul&&soul.SoulId==ModContent.GetInstance<FlyingLifecycleMultiplayerCheck>().session.SoulId(role);
    private int OwnerShots(int owner)=>Main.projectile.Count(p=>p.active&&p.owner==owner&&p.ModProjectile is FlyingBladeShot shot&&shot.SoulId==session.SoulId("owner"));
    private void SetState(string next,int phase=-1)
    {
        state=next;stateTimeout=tick;
        var target=Target;if(target!=null&&phase>=0){target.ai[1]=phase;target.netUpdate=true;}
        Write(false,state);
    }

    private void Server()
    {
        var owner=FindOwner();
        if(owner!=null&&HasSoul(owner,"owner")){ownerEverSeen=true;ownerSlot=owner.whoAmI;}
        var target=Target;
        if(target==null)
        {
            if(!ownerEverSeen)
            {
                if(tick-lastReport>=60)
                {
                    lastReport=tick;
                    var players=Main.player.Where(p=>p.active).Select(p=>new{name=p.name,item=p.inventory[0].ModItem?.GetType().Name,soulId=(p.inventory[0].ModItem as SoulItem)?.SoulId}).ToArray();
                    Write(false,"waiting-owner",new{players});
                }
                return;
            }
            int slot=NPC.NewNPC(new EntitySource_TileUpdate((int)Anchor.X,(int)Anchor.Y),Main.spawnTileX,Main.spawnTileY,ModContent.NPCType<FlyingLifecycleTestTarget>());
            target=Main.npc[slot];target.Center=Anchor+new Vector2(150,0);target.life=target.lifeMax=1000000;target.netUpdate=true;
        }
        ulong now=Main.GameUpdateCount;target.ai[0]=tick;target.Center=Anchor+new Vector2(150,0);target.netSpam=0;
        var observer=FindObserver();
        if(owner!=null)
        {
            ownerSlot=owner.whoAmI;
            if(target.ai[1]>=3&&reconnectSeenTick<0&&HasSoul(owner,"owner")){reconnectSeenTick=tick;marksAtReconnect=Layers(target,owner.whoAmI,now);SetState("reconnect-active");}
        }
        if(observer!=null&&HasSoul(observer,"observer")&&observerFirstSeen<0){observerFirstSeen=tick;SetState("observer-late-joined");}
        if(ownerEverSeen&&observerFirstSeen>=0&&owner==null&&ownerLeftTick<0)
        {
            ownerLeftTick=tick;marksAfterDisconnect=Layers(target,ownerSlot,now);SetState("owner-disconnected",2);
        }
        if(ownerLeftTick>=0&&reconnectSeenTick<0)
        {
            if(serverCleanupFrames<0&&OwnerShots(ownerSlot)==0)serverCleanupFrames=tick-ownerLeftTick;
            if(tick-ownerLeftTick>=90&&serverCleanupFrames>=0&&serverCleanupFrames<=180&&acceptedAfterDisconnect==0&&otherPlayerAccepted>0&&Layers(target,ownerSlot,now)==0)
                SetState("awaiting-reconnect",3);
        }
        if(reconnectSeenTick>=0&&acceptedAfterReconnect>0)
        {
            bool passed=firstHitTick>=0&&observerFirstSeen-firstHitTick>=30&&ownerLeftTick>observerFirstSeen&&
                serverCleanupFrames>=0&&serverCleanupFrames<=180&&acceptedAfterDisconnect==0&&otherPlayerAccepted>0&&marksAfterDisconnect==0&&marksAtReconnect==0;
            Write(passed,"completed");state="completed";
        }
        else if(tick-lastReport>=20){lastReport=tick;Write(false,state);}
        if(tick%5==0)target.netUpdate=true;
        if(tick>=10800&&state!="completed")Write(false,"failed-timeout");
    }
    private int Layers(NPC target,int owner,ulong now)=>owner<0?-1:target.GetGlobalNPC<FlyingBladeMarks>().Ledger.Layers(owner,session.SoulId("owner"),now);

    private void Owner(Player player,NPC target)
    {
        var hand=player.GetModPlayer<FlyingBladeHand>();
        if(!session.Reconnect)
        {
            state=ownerHits>0?"attacking":"waiting-target";
            if(tick%60==20&&target.ai[1]<2){hand.Loaded=6;hand.AimOverride=target.Center;if(hand.Launch(soul))launches++;}
            if(File.Exists(DisconnectRequest)&&OwnerShots(Main.myPlayer)>0)
            {
                activeAtDisconnect=OwnerShots(Main.myPlayer);finished=true;Write(ownerHits>0&&launches>0&&activeAtDisconnect>0,"disconnected");
                Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();return;
            }
            return;
        }
        state="reconnect-waiting";
        if(target.ai[1]<3)return;
        state="reconnect-attacking";
        if(!reconnectLaunched||ownerHits==0&&tick%60==20)
        {
            hand.Loaded=6;hand.AimOverride=target.Center;launchInProgress=true;bool launched=hand.Launch(soul);launchInProgress=false;
            if(launched){launches++;reconnectLaunched=true;}
        }
        int inherited=target.GetGlobalNPC<FlyingBladeMarks>().Ledger.Layers(Main.myPlayer,session.SoulId("owner"),Main.GameUpdateCount);
        if(reconnectLaunched&&ownerHits>0)
        {
            finished=true;Write(unexpectedShotsBeforeLaunch==0&&inherited==0&&launches>0,"completed");
            Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();
        }
    }

    private void Observer(NPC target)
    {
        state="observing";
        var owner=FindOwner();
        if(!lateJoinCaptured&&tick>=30&&tick%15==0)CaptureLateJoin(target);
        TrackLateImpacts();
        if(remoteImpacts>0&&lateJoinShots>0&&expiredReplayErrors==0&&!sawDisconnect){state="ready-disconnect";captureLate=true;}
        if(!sawDisconnect&&owner==null&&lateJoinShots>0)
        {
            // 客户端只以真实玩家消失判定断线，不使用本地文件伪造阶段。
            if(FindObserver()!=null&&remoteImpacts>0){sawDisconnect=true;ownerMissingTick=tick;oldOwnerSlot=ownerSlot>=0?ownerSlot:oldOwnerSlot;}
        }
        if(owner!=null){ownerSlot=owner.whoAmI;if(sawDisconnect&&!sawReconnect){sawReconnect=true;state="reconnect-observed";}}
        if(sawDisconnect&&!sawReconnect&&tick%60==0&&observerControlLaunches<4)
        {
            // 对照：拥有端离线时旁观者正常攻击，验证另一枚魂的合法命中不会被混算或拦截。
            var hand=Main.LocalPlayer.GetModPlayer<FlyingBladeHand>();hand.Loaded=6;hand.AimOverride=target.Center;
            if(hand.Launch(soul))observerControlLaunches++;
        }
        if(sawDisconnect)
        {
            if(!sawReconnect)
            {
                // 引擎会复用 Projectile 容器；只有仍指向同一 ModProjectile 实例才算旧刃存活。
                bool AliveOld(FlyingBladeShot s)=>s.Projectile.active&&ReferenceEquals(s.Projectile.ModProjectile,s);
                if(cleanupFrames<0&&oldShots.Count>0&&oldShots.All(s=>!AliveOld(s)))cleanupFrames=tick-ownerMissingTick;
                if(tick-ownerMissingTick>8)
                {
                    oldDamageErrors+=oldShots.Count(s=>AliveOld(s)&&s.CanDamage()!=false);
                    foreach(var burst in Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeMarkBurst mark&&mark.SourcePlayer==oldOwnerSlot))
                        if(burstsSeen.Add(burst))postDisconnectBursts++;
                }
            }
            else TrackReconnectImpacts();
        }
        if(reconnectImpacts>0){captureReconnect=true;state="reconnect-impact-observed";}
        if(sawReconnect&&reconnectImpacts>0&&cleanupFrames>=0&&capturedLate&&capturedReconnect)
        {
            bool passed=lateJoinShots>0&&expiredReplayErrors==0&&remoteImpacts>0&&sawDisconnect&&cleanupFrames<=180&&
                oldDamageErrors==0&&postDisconnectBursts==0&&reconnectImpacts>0;
            finished=true;Write(passed,"completed");Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();
        }
    }
    private void CaptureLateJoin(NPC target)
    {
        foreach(var projectile in Main.projectile)
        {
            if(!projectile.active||projectile.ModProjectile is not FlyingBladeShot shot||shot.SoulId!=session.SoulId("owner"))continue;
            lateJoinShots++;lateSerials[shot]=shot.ImpactSerial;
            var impact=(FlyingBladeImpactState)ImpactField.GetValue(shot);bool pending=(bool)PendingField.GetValue(shot);
            if(impact.Age>=FlyingBladeImpactState.Life)
            {
                expiredJoinEvents++;if(pending)expiredReplayErrors++;
            }
        }
        if(lateJoinShots>0)lateJoinCaptured=true;
    }
    private void TrackLateImpacts()
    {
        foreach(var projectile in Main.projectile)
        {
            if(!projectile.active||projectile.ModProjectile is not FlyingBladeShot shot||shot.SoulId!=session.SoulId("owner"))continue;
            if(!sawDisconnect)oldShots.Add(shot);
            if(!lateSerials.TryGetValue(shot,out uint previous)){previous=0;lateSerials[shot]=0;}
            if(shot.ImpactSerial<=previous)continue;remoteImpacts+=(int)(shot.ImpactSerial-previous);lateSerials[shot]=shot.ImpactSerial;
        }
    }
    private void TrackReconnectImpacts()
    {
        foreach(var projectile in Main.projectile)
        {
            if(!projectile.active||projectile.ModProjectile is not FlyingBladeShot shot||shot.SoulId!=session.SoulId("owner"))continue;
            if(!reconnectSerials.TryGetValue(shot,out uint previous)){previous=0;reconnectSerials[shot]=0;}
            if(shot.ImpactSerial<=previous)continue;reconnectImpacts+=(int)(shot.ImpactSerial-previous);reconnectSerials[shot]=shot.ImpactSerial;
        }
    }
    private void Capture(GameTime time)
    {
        if(!Enabled||Main.dedServ||Main.gameMenu||finished||session.Role!="observer")return;
        try
        {
            if(captureLate&&!capturedLate){session.Capture("observer-late-join.png");capturedLate=true;captureLate=false;}
            if(captureReconnect&&!capturedReconnect){session.Capture("observer-reconnect-impact.png");capturedReconnect=true;captureReconnect=false;}
        }catch(Exception ex){Abort(ex);}
    }

    private static void Packet(PacketOriginal original,global::ZenithReborn.ZenithReborn mod,BinaryReader reader,int who)
    {
        long position=reader.BaseStream.Position;int identity=-1,index=-1;bool report=false;
        try{if(reader.ReadByte() is 13 or 15){identity=reader.ReadInt32();index=reader.ReadInt16();report=true;}}
        finally{reader.BaseStream.Position=position;}
        var projectile=report&&Main.netMode==NetmodeID.Server?Main.projectile.FirstOrDefault(p=>p.active&&p.owner==who&&p.identity==identity&&p.ModProjectile is FlyingBladeShot):null;
        var target=index>=0&&index<Main.maxNPCs?Main.npc[index]:null;var shot=projectile?.ModProjectile as FlyingBladeShot;
        int before=shot?.Combat.Hits(target)??0;original(mod,reader,who);
        var fixture=current;if(fixture==null||!fixture.Enabled||Main.netMode!=NetmodeID.Server||!report)return;
        int accepted=Math.Max(0,(shot?.Combat.Hits(target)??0)-before);if(accepted==0)return;
        // 服务器也会收到旁观玩家自己的合法飞刃报告；不能把另一枚魂的命中计为离线拥有端命中。
        if(shot.SoulId!=fixture.session.SoulId("owner"))
        {if(fixture.ownerLeftTick>=0&&fixture.reconnectSeenTick<0)fixture.otherPlayerAccepted+=accepted;return;}
        if(fixture.ownerLeftTick>=0&&fixture.reconnectSeenTick<0&&fixture.afterDisconnectEvents.Count<64)
        {
            var peer=who>=0&&who<Main.maxPlayers?Main.player[who]:null;
            var source=projectile?.GetGlobalProjectile<SoulSource>();
            fixture.afterDisconnectEvents.Add(new{fixture.tick,who,accepted,peerActive=peer?.active,peerName=peer?.name,
                heldSoul=(peer?.HeldItem.ModItem as SoulItem)?.SoulId,sourceSoul=source?.SoulId,identity,
                fixture.ownerLeftTick,fixture.reconnectSeenTick});
        }
        if(fixture.reconnectSeenTick>=0)fixture.acceptedAfterReconnect+=accepted;
        else if(fixture.ownerLeftTick>=0)fixture.acceptedAfterDisconnect+=accepted;
        else{fixture.acceptedInitial+=accepted;if(fixture.firstHitTick<0)fixture.firstHitTick=fixture.tick;}
        if(fixture.firstHitTick>=0&&fixture.observerFirstSeen<0&&fixture.tick-fixture.firstHitTick>=30&&fixture.OwnerShots(who)>0&&fixture.state!="awaiting-observer")
            fixture.SetState("awaiting-observer",1);
    }
    internal static void Spawned(Projectile projectile)
    {
        var fixture=current;if(fixture==null||!fixture.Enabled||fixture.session.Role!="owner"||projectile.owner!=Main.myPlayer||projectile.ModProjectile is not FlyingBladeShot)return;
        if(fixture.session.Reconnect&&!fixture.reconnectLaunched&&!fixture.launchInProgress)fixture.unexpectedShotsBeforeLaunch++;
    }
    internal static void Hit(Projectile projectile,NPC target,int damage)
    {
        var fixture=current;if(fixture==null||!fixture.Enabled||fixture.session.Role!="owner"||projectile.owner!=Main.myPlayer||damage<=0||
            projectile.ModProjectile is not FlyingBladeShot||target.ModNPC is not FlyingLifecycleTestTarget)return;
        fixture.ownerHits++;
    }

    private void Abort(Exception exception){finished=true;session.Fail(exception);Write(false,"exception");if(!Main.dedServ)Main.instance.Exit();}
    private void Write(bool passed,string reportState,object diagnostics=null)
    {
        Directory.CreateDirectory(session.Output);
        var target=Target;ulong now=Main.GameUpdateCount;
        string json=JsonSerializer.Serialize(new{role=session.Role,reconnect=session.Reconnect,passed,state=reportState,tick,netMode=Main.netMode,player=Main.myPlayer,
            productionPackageSha256=session.PackageHash,ownerSoulId=session.SoulId("owner"),observerSoulId=session.SoulId("observer"),
            launches,ownerHits,unexpectedShotsBeforeLaunch,activeAtDisconnect,lateJoinShots,expiredJoinEvents,expiredReplayErrors,remoteImpacts,reconnectImpacts,
            sawDisconnect,sawReconnect,cleanupFrames,oldDamageErrors,postDisconnectBursts,capturedLate,capturedReconnect,
            firstHitTick,observerFirstSeen,lateJoinFrames=observerFirstSeen>=0&&firstHitTick>=0?observerFirstSeen-firstHitTick:-1,
            ownerLeftTick,reconnectSeenTick,serverCleanupFrames,acceptedInitial,acceptedAfterDisconnect,acceptedAfterReconnect,otherPlayerAccepted,observerControlLaunches,marksAfterDisconnect,marksAtReconnect,
            currentOwnerMarks=target!=null&&ownerSlot>=0?Layers(target,ownerSlot,now):-1,diagnostics,afterDisconnectEvents,
            actualClients=Main.player.Count(p=>p.active&&(p.name=="FL_owner"||p.name=="FL_observer")),naturalGameplayTested=false,fullModMultiplayerTested=session.FullModSet},
            new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        File.WriteAllText(Path.Combine(session.Output,ReportName+".json"),json);
    }
}

public class FlyingLifecycleTestTarget : ModNPC
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_FLYING_LIFECYCLE_MP")=="1";
    public override string Texture=>"Terraria/Images/NPC_"+NPCID.Zombie;
    public override void SetDefaults()
    {NPC.width=32;NPC.height=48;NPC.lifeMax=1000000;NPC.damage=NPC.defense=0;NPC.noGravity=NPC.noTileCollide=true;NPC.knockBackResist=0;NPC.aiStyle=-1;}
    public override bool CheckActive()=>false;
    public override void AI()=>NPC.timeLeft=750;
}

public class FlyingLifecycleProbe : GlobalProjectile
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_FLYING_LIFECYCLE_MP")=="1";
    public override void OnSpawn(Projectile projectile,IEntitySource source)=>FlyingLifecycleMultiplayerCheck.Spawned(projectile);
    public override void OnHitNPC(Projectile projectile,NPC target,NPC.HitInfo hit,int damageDone)=>FlyingLifecycleMultiplayerCheck.Hit(projectile,target,damageDone);
}
