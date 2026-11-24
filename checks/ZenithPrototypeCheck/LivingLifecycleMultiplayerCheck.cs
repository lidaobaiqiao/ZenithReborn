using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 剑灵真实双客户端生命周期：迟加入、活动中退出、旧攻击清理与同魂重连。
public class LivingLifecycleMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private static LivingLifecycleMultiplayerCheck current;
    private bool Enabled=>Environment.GetEnvironmentVariable("ZENITH_LIVING_LIFECYCLE_MP")=="1"&&session.Enabled;
    private bool entering,prepared,finished,worldReady;
    private int tick,lastReport,previousTargetLife=-1;
    private string state="starting";
    private SoulItem soul;
    private Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    private NPC Target=>Main.npc.FirstOrDefault(n=>n.active&&n.ModNPC is LivingLifecycleTestTarget);
    private string ReportName=>session.Reconnect?session.Role+"-reconnect":session.Role;
    internal static string CurrentRole=>current?.session.Role??"";
    internal static void Observe(Projectile projectile)=>current?.ObserveRemoteSummon(projectile);
    private string DisconnectRequest=>Path.Combine(session.Output,"disconnect.request");

    private int summonsSeen,ownerHits,ownerDamage,activeAtDisconnect,activeAttacksAtDisconnect;
    private int lateJoinSummons,lateJoinAttacks,remoteDamage,reconnectSummons,reconnectDamage;
    private int ownerSlot=-1,ownerLeftTick=-1,reconnectSeenTick=-1,summonCleanupFrames=-1,attackCleanupFrames=-1,postDisconnectDamage;
    private int postDisconnectDirectDamage,reconnectDirectDamage;
    private bool ownerEverSeen,sawDisconnect,sawReconnect,captureLate,captureReconnect,capturedLate,capturedReconnect;
    private readonly HashSet<int> oldSummonIds=[],oldAttackIds=[],observerOldIds=[];
    private int initialDamage,initialDamageTick=-1,observerFirstSeenTick=-1;
    private int remoteSummonAiTicks,remoteSummonUnique;private bool remoteOwnerActive,remoteOwnerDead;
    private readonly HashSet<int> remoteSummonIdentities=[];
    internal void ObserveRemoteSummon(Projectile projectile)
    {
        remoteSummonAiTicks++;remoteSummonIdentities.Add(projectile.identity);remoteSummonUnique=remoteSummonIdentities.Count;
        if(projectile.owner>=0&&projectile.owner<Main.maxPlayers)
        {remoteOwnerActive=Main.player[projectile.owner].active;remoteOwnerDead=Main.player[projectile.owner].dead;}
    }
    private float spamMaximum;private int acceptedSpawns,livingAcceptedSpawns;
    private readonly int[] acceptedBySlot=new int[Main.maxPlayers],livingAcceptedBySlot=new int[Main.maxPlayers];
    private int reconnectIdentityReuse;private bool reconnectSourceValid;
    public override void Load(){if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}if(Enabled)current=this;}
    public override void Unload(){Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;if(current==this)current=null;}
    public override void OnWorldLoad(){if(!Enabled)return;worldReady=true;if(Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}}
    public override void OnWorldUnload()=>worldReady=false;
    private void Enter(GameTime time)
    {
        if(!Enabled||Main.dedServ||finished)return;
        try
        {
            if(prepared&&Main.gameMenu)throw new Exception("剑灵生命周期场景未完成就断开连接："+Main.statusText);
            if(entering||!Main.gameMenu||Main.menuMode!=0)return;entering=true;session.Connect("LA_");
        }catch(Exception ex){Abort(ex);}
    }
    private void Prepare(Player player)
    {
        soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId=session.SoulId(session.Role);soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;soul.LegacyReleased=63;
        if(session.Role=="owner")for(int i=0;i<LivingArmamentFamily.MemberCount;i++)soul.Hosts[i]=new Item(LivingArmamentFamily.MemberAt(i));
        else soul.Hosts[0]=new Item(ItemID.WoodenSword);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();prepared=true;
        NetMessage.SendData(MessageID.SyncEquipment,number:player.whoAmI,number2:0);
    }
    public override void PostUpdateEverything()
    {
        if(!Enabled||finished||(Main.dedServ?!worldReady:Main.gameMenu))return;
        try
        {
            tick++;Main.dayTime=true;Main.time=27000;
            if(Main.dedServ){Server();return;}
            var player=Main.LocalPlayer;Main.hideUI=true;Main.mapStyle=0;Main.mapFullscreen=false;Main.playerInventory=false;
            player.Center=Anchor;player.velocity=Vector2.Zero;player.immune=true;player.immuneTime=60;player.statLife=player.statLifeMax2;
            if(!prepared)Prepare(player);
            var target=Target;if(target==null){if(tick-lastReport>=60){lastReport=tick;Write(false,"waiting-target");}Timeout();return;}
            TrackDamage(target,false);
            if(session.Role=="owner")Owner(player,target);else Observer(target);
            // 已写出的结束或断线回执不能在同一帧被周期状态覆盖。
            if(finished)return;
            if(tick-lastReport>=20){lastReport=tick;Write(false,state);}
            Timeout();
        }catch(Exception ex){Abort(ex);}
    }
    private void Timeout(){if(tick>=9000)throw new Exception("剑灵生命周期场景超时："+state);}
    private static Player FindOwner()=>Main.player.FirstOrDefault(p=>p.active&&p.name=="LA_owner");
    private static Player FindObserver()=>Main.player.FirstOrDefault(p=>p.active&&p.name=="LA_observer");
    private bool HasSoul(Player player,string role)=>player.inventory[0].ModItem is SoulItem held&&held.SoulId==session.SoulId(role);
    private int Summons(int owner)=>owner<0?0:Main.projectile.Count(p=>p.active&&p.owner==owner&&p.ModProjectile is LivingArmament);
    private void SetState(string next){state=next;Write(false,state);}
    private void TrackDamage(NPC target,bool server)
    {
        if(previousTargetLife<0){previousTargetLife=target.life;return;}
        int damage=Math.Max(0,previousTargetLife-target.life);previousTargetLife=target.life;if(damage==0)return;
        if(server)
        {
            if(reconnectSeenTick>=0)reconnectDamage+=damage;
            else if(ownerLeftTick>=0)postDisconnectDamage+=damage;
            else {if(initialDamage==0)initialDamageTick=tick;initialDamage+=damage;}
        }
        else if(session.Role=="owner")ownerDamage+=damage;
        else if(sawReconnect)reconnectDamage+=damage;
        else remoteDamage+=damage;
    }
    private void RememberOwnerProjectiles(int owner)
    {
        foreach(var projectile in Main.projectile)
        {
            if(!projectile.active||projectile.owner!=owner)continue;
            if(projectile.ModProjectile is LivingArmament)oldSummonIds.Add(projectile.identity);
            else oldAttackIds.Add(projectile.identity);
        }
    }
    private static bool Gone(IEnumerable<int> identities,int owner)=>identities.All(identity=>!Main.projectile.Any(p=>p.active&&p.owner==owner&&p.identity==identity));
    private void Server()
    {
        spamMaximum=Math.Max(spamMaximum,Netplay.Clients.Max(client=>client.SpamProjectile));
        for(int slot=0;slot<Main.maxPlayers;slot++)
        {
            var player=Main.player[slot];
            if(!player.active){acceptedBySlot[slot]=livingAcceptedBySlot[slot]=0;continue;}
            var traffic=player.GetModPlayer<SoulProjectileTraffic>();
            acceptedSpawns+=traffic.Accepted>=acceptedBySlot[slot]?traffic.Accepted-acceptedBySlot[slot]:traffic.Accepted;
            livingAcceptedSpawns+=traffic.LivingAccepted>=livingAcceptedBySlot[slot]?traffic.LivingAccepted-livingAcceptedBySlot[slot]:traffic.LivingAccepted;
            acceptedBySlot[slot]=traffic.Accepted;livingAcceptedBySlot[slot]=traffic.LivingAccepted;
        }
        var owner=FindOwner();var target=Target;
        if(owner!=null&&HasSoul(owner,"owner")){ownerEverSeen=true;ownerSlot=owner.whoAmI;}
        if(target==null)
        {
            if(!ownerEverSeen){if(tick-lastReport>=60){lastReport=tick;Write(false,"waiting-owner");}return;}
            int slot=NPC.NewNPC(new EntitySource_TileUpdate((int)Anchor.X,(int)Anchor.Y),Main.spawnTileX,Main.spawnTileY,ModContent.NPCType<LivingLifecycleTestTarget>());
            target=Main.npc[slot];target.Center=Anchor+new Vector2(150,0);target.life=target.lifeMax=1000000;target.netUpdate=true;previousTargetLife=target.life;
        }
        target.Center=Anchor+new Vector2(150,0);target.netSpam=0;TrackDamage(target,true);
        if(owner!=null&&reconnectSeenTick<0&&ownerLeftTick<0)
        {oldSummonIds.Clear();oldAttackIds.Clear();RememberOwnerProjectiles(owner.whoAmI);}
        var observer=FindObserver();
        if(observer!=null&&HasSoul(observer,"observer")&&state=="awaiting-observer")
        {observerFirstSeenTick=tick;SetState("observer-late-joined");}
        if(ownerEverSeen&&ownerLeftTick<0&&owner==null&&state is "observer-late-joined" or "ready-disconnect")
        {
            ownerLeftTick=tick;SetState("owner-disconnected");
        }
        if(ownerLeftTick>=0&&reconnectSeenTick<0)
        {
            if(summonCleanupFrames<0&&Gone(oldSummonIds,ownerSlot))summonCleanupFrames=tick-ownerLeftTick;
            if(attackCleanupFrames<0&&Gone(oldAttackIds,ownerSlot))attackCleanupFrames=tick-ownerLeftTick;
            if(tick-ownerLeftTick>=90&&summonCleanupFrames>=0&&attackCleanupFrames>=0&&postDisconnectDirectDamage==0)SetState("awaiting-reconnect");
        }
        if(ownerLeftTick>=0&&owner!=null&&HasSoul(owner,"owner")&&state=="awaiting-reconnect")
        {reconnectSeenTick=tick;ownerSlot=owner.whoAmI;SetState("reconnect-active");}
        if(reconnectSeenTick>=0)
        {
            reconnectSummons=Summons(ownerSlot);
            var reconnectLiving=Main.projectile.Where(p=>p.active&&p.owner==ownerSlot&&p.ModProjectile is LivingArmament).ToArray();
            reconnectIdentityReuse=reconnectLiving.Count(p=>oldSummonIds.Contains(p.identity)||oldAttackIds.Contains(p.identity));
            // 数字编号可由重连客户端复用；旧实例已在重连前清空，新实例必须重新通过当前魂、真实槽和武器来源校验。
            reconnectSourceValid=reconnectLiving.Length>=8&&reconnectLiving.All(p=>p.GetGlobalProjectile<SoulSource>().TryResolve(p,out _,out _));
            if(state!="completed"&&reconnectSummons>=8&&reconnectDamage>0&&reconnectSourceValid)
            {
                bool passed=initialDamage>0&&observerFirstSeenTick>initialDamageTick&&ownerLeftTick>0&&oldSummonIds.Count>=8&&oldAttackIds.Count>0&&summonCleanupFrames>=0&&summonCleanupFrames<=180&&
                    attackCleanupFrames>=0&&attackCleanupFrames<=180&&postDisconnectDirectDamage==0&&reconnectSourceValid;
                Write(passed,"completed");state="completed";
                // 拥有端须等服务端确实看见合法新来源，避免重连两帧就退出造成假阴性。
                if(passed)File.WriteAllText(Path.Combine(session.Output,"reconnect-source-verified.signal"),"服务端已验证重连剑灵来源\n");
            }
        }
        if(initialDamage>0&&ownerLeftTick<0&&observer==null&&tick%30==0&&state!="awaiting-observer")SetState("awaiting-observer");
        if(tick%5==0)target.netUpdate=true;
        if(state!="completed"&&tick-lastReport>=20){lastReport=tick;Write(false,state);}
        if(tick>=10800&&state!="completed")Write(false,"failed-timeout");
    }
    private void Owner(Player player,NPC target)
    {
        summonsSeen=Math.Max(summonsSeen,Summons(Main.myPlayer));
        if(!session.Reconnect)
        {
            state=ownerDamage>0?"attacking":"waiting-attack";
            if(File.Exists(DisconnectRequest)&&Summons(Main.myPlayer)>0&&
                Main.projectile.Any(projectile=>projectile.active&&projectile.owner==Main.myPlayer&&projectile.ModProjectile is not LivingArmament))
            {
                activeAtDisconnect=Summons(Main.myPlayer);
                activeAttacksAtDisconnect=Main.projectile.Count(projectile=>projectile.active&&projectile.owner==Main.myPlayer&&projectile.ModProjectile is not LivingArmament);
                finished=true;Write(ownerDamage>0&&summonsSeen>=8&&activeAtDisconnect>0&&activeAttacksAtDisconnect>0,"disconnected");
                Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();return;
            }
            return;
        }
        reconnectSummons=Math.Max(reconnectSummons,Summons(Main.myPlayer));state=reconnectSummons>0?"reconnect-attacking":"reconnect-waiting";
        if(reconnectSummons>=8&&ownerDamage>0&&File.Exists(Path.Combine(session.Output,"reconnect-source-verified.signal")))
        {
            finished=true;Write(true,"completed");Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();
        }
    }
    private void Observer(NPC target)
    {
        state="observing";var owner=FindOwner();
        if(!sawDisconnect)
        {
            observerOldIds.Clear();
            foreach(var projectile in Main.projectile)
            {
                if(!projectile.active||projectile.owner==Main.myPlayer)continue;
                observerOldIds.Add(projectile.identity);
            }
            lateJoinSummons=Math.Max(lateJoinSummons,Main.projectile.Count(p=>p.active&&p.owner!=Main.myPlayer&&p.ModProjectile is LivingArmament));
            lateJoinAttacks=Math.Max(lateJoinAttacks,Main.projectile.Count(p=>p.active&&p.owner!=Main.myPlayer&&p.ModProjectile is not LivingArmament));
            if(remoteDamage>0&&lateJoinSummons>0&&lateJoinAttacks>0){state="ready-disconnect";captureLate=true;}
        }
        if(!sawDisconnect&&ownerEverSeenOrObserved()&&owner==null&&lateJoinSummons>0&&remoteDamage>0)
        {sawDisconnect=true;ownerLeftTick=tick;}
        if(owner!=null){ownerEverSeen=true;if(sawDisconnect&&!sawReconnect){sawReconnect=true;reconnectSeenTick=tick;state="reconnect-observed";}}
        if(sawReconnect)
        {
            var currentSummons=Main.projectile.Where(p=>p.active&&p.owner!=Main.myPlayer&&p.ModProjectile is LivingArmament&&!observerOldIds.Contains(p.identity)).ToArray();
            reconnectSummons=currentSummons.Length;
            if(reconnectSummons>0&&reconnectDamage>0){captureReconnect=true;state="reconnect-impact-observed";}
            if(reconnectSummons>0&&reconnectDamage>0&&capturedLate&&capturedReconnect)
            {
                bool oldGone=observerOldIds.All(identity=>!Main.projectile.Any(p=>p.active&&p.identity==identity));
                finished=true;Write(oldGone&&lateJoinSummons>0&&lateJoinAttacks>0,"completed");Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();
            }
        }
    }
    private bool ownerEverSeenOrObserved()=>ownerEverSeen||lateJoinSummons>0;
    private void Capture(GameTime time)
    {
        if(!Enabled||Main.dedServ||Main.gameMenu||finished||session.Role!="observer")return;
        try
        {
            if(captureLate&&!capturedLate){session.Capture("observer-late-join.png");capturedLate=true;captureLate=false;}
            if(captureReconnect&&!capturedReconnect){session.Capture("observer-reconnect-impact.png");capturedReconnect=true;captureReconnect=false;}
        }catch(Exception ex){Abort(ex);}
    }
    internal static void Hit(Player player,NPC target,int damage)
    {
        var fixture=current;if(fixture==null||!fixture.Enabled||damage<=0||target.ModNPC is not LivingLifecycleTestTarget)return;
        if(Main.dedServ){fixture.ServerDirectHit(player,damage);return;}
        if(fixture.session.Role=="owner"&&fixture.MainPlayer()==player.whoAmI)fixture.ownerHits++;
    }
    private void ServerDirectHit(Player player,int damage)
    {
        if(player==null||player.name!="LA_owner")return;
        if(reconnectSeenTick>=0)reconnectDirectDamage+=damage;
        else if(ownerLeftTick>=0)postDisconnectDirectDamage+=damage;
    }
    private int MainPlayer()=>Main.myPlayer;
    private void Abort(Exception exception){finished=true;session.Fail(exception);Write(false,"exception");if(!Main.dedServ)Main.instance.Exit();}
    private void Write(bool passed,string reportState)
    {
        Directory.CreateDirectory(session.Output);
        string json=JsonSerializer.Serialize(new{role=session.Role,reconnect=session.Reconnect,passed,state=reportState,tick,netMode=Main.netMode,player=Main.myPlayer,
            productionPackageSha256=session.PackageHash,ownerSoulId=session.SoulId("owner"),observerSoulId=session.SoulId("observer"),summonsSeen,ownerHits,ownerDamage,
            activeAtDisconnect,activeAttacksAtDisconnect,lateJoinSummons,lateJoinAttacks,remoteDamage,reconnectSummons,reconnectDamage,initialDamage,initialDamageTick,observerFirstSeenTick,
            lateJoinFrames=observerFirstSeenTick>=0&&initialDamageTick>=0?observerFirstSeenTick-initialDamageTick:-1,
            acceptedSpawns,livingAcceptedSpawns,spamMaximum,remoteSummonAiTicks,remoteSummonUnique,remoteOwnerActive,remoteOwnerDead,
            remoteLivingTypeCount=Main.projectile.Count(p=>p.active&&p.type==ModContent.ProjectileType<LivingArmament>()),
            remoteTypeCounts=string.Join(";",Main.projectile.Where(p=>p.active&&p.owner!=Main.myPlayer).GroupBy(p=>p.ModProjectile?.GetType().Name??p.type.ToString())
                .OrderByDescending(group=>group.Count()).Take(20).Select(group=>$"{group.Key}:{group.Count()}")),
            oldSummonCount=oldSummonIds.Count,oldAttackCount=oldAttackIds.Count,
            ownerLeftTick,reconnectSeenTick,summonCleanupFrames,attackCleanupFrames,postDisconnectDamage,postDisconnectDirectDamage,reconnectDirectDamage,reconnectIdentityReuse,reconnectSourceValid,
            oldSummonIdentities=string.Join(",",oldSummonIds.OrderBy(id=>id)),
            reconnectSummonIdentities=string.Join(",",Main.projectile.Where(p=>p.active&&p.owner==ownerSlot&&p.ModProjectile is LivingArmament).Select(p=>p.identity).OrderBy(id=>id)),
            capturedLate,capturedReconnect,
            actualClients=Main.player.Count(p=>p.active&&(p.name=="LA_owner"||p.name=="LA_observer")),naturalGameplayTested=false,fullModMultiplayerTested=session.FullModSet},
            new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        File.WriteAllText(Path.Combine(session.Output,ReportName+".json"),json);
    }
}

public class LivingLifecycleRemoteProbe : GlobalProjectile
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_LIVING_LIFECYCLE_MP")=="1";
    public override bool PreAI(Projectile projectile)
    {
        if(!Main.dedServ&&Main.netMode==NetmodeID.MultiplayerClient&&projectile.ModProjectile is LivingArmament&&
            LivingLifecycleMultiplayerCheck.CurrentRole=="observer")
            LivingLifecycleMultiplayerCheck.Observe(projectile);
        return true;
    }
}

public class LivingLifecycleTestTarget : ModNPC
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_LIVING_LIFECYCLE_MP")=="1";
    public override string Texture=>"Terraria/Images/NPC_"+NPCID.Zombie;
    public override void SetDefaults()
    {NPC.width=32;NPC.height=48;NPC.lifeMax=1000000;NPC.damage=NPC.defense=0;NPC.noGravity=NPC.noTileCollide=true;NPC.knockBackResist=0;NPC.aiStyle=-1;}
    public override bool CheckActive()=>false;
    public override void AI()=>NPC.timeLeft=750;
}

public class LivingLifecycleProbe : GlobalNPC
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_LIVING_LIFECYCLE_MP")=="1";
    public override void OnHitByItem(NPC npc,Player player,Item item,NPC.HitInfo hit,int damageDone)=>LivingLifecycleMultiplayerCheck.Hit(player,npc,damageDone);
    public override void OnHitByProjectile(NPC npc,Projectile projectile,NPC.HitInfo hit,int damageDone)=>LivingLifecycleMultiplayerCheck.Hit(Main.player[projectile.owner],npc,damageDone);
}
