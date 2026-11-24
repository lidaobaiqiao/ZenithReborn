using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 具名单剑真实多人场景：服务器同步战斗时钟，统计拥有端实际来源，旁观角色自己的弹体不计入。
public class EarlySwordMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private bool Enabled=>Environment.GetEnvironmentVariable("ZENITH_EARLY_SWORD_MP")=="1"&&session.Enabled;
    private bool entering,prepared,finished,worldReady,started;
    private int tick,waitingTicks,lastLaunchTick=-1,configured=-1,lastReportTick=-60;
    private SoulItem soul;
    private static EarlySwordMultiplayerCheck current;
    private static bool AntlionOnly=>Environment.GetEnvironmentVariable("ZENITH_ANTLION_ONLY_MP")=="1";
    private static bool MuramasaOnly=>Environment.GetEnvironmentVariable("ZENITH_MURAMASA_ONLY_MP")=="1";
    private static bool LightsBaneOnly=>Environment.GetEnvironmentVariable("ZENITH_LIGHTS_BANE_ONLY_MP")=="1";
    private static bool PhaseOnly=>Environment.GetEnvironmentVariable("ZENITH_PHASE_SWORD_MP")=="1";
    private static string FalconBreakerMode=>Environment.GetEnvironmentVariable("ZENITH_FALCON_BREAKER_MP")??"";
    private static bool FalconBreakerOnly=>FalconBreakerMode is "flying" or "entity";
    private static string SequenceMode=>Environment.GetEnvironmentVariable("ZENITH_SEQUENCE_BLADE_MP")??"";
    private static bool SequenceOnly=>SequenceMode is "flying" or "entity";
    private static string ColdMode=>Environment.GetEnvironmentVariable("ZENITH_COLD_SWORD_MP")??"";
    private static bool ColdOnly=>ColdMode is "flying" or "entity";
    private static bool EntityMode=>FalconBreakerMode=="entity"||SequenceMode=="entity"||ColdMode=="entity";
    private static int Duration=>Weapons.Length*1000;
    private static readonly int[] Weapons=ColdOnly?[ItemID.Frostbrand,ItemID.IceSickle]:
        SequenceOnly?[ItemID.Cutlass,ItemID.Keybrand]:FalconBreakerOnly?[ItemID.FalconBlade,ItemID.BreakerBlade]:PhaseOnly?[ItemID.GreenPhaseblade,ItemID.PurplePhasesaber]:LightsBaneOnly?[ItemID.LightsBane]:MuramasaOnly?[ItemID.Muramasa]:AntlionOnly?[ItemID.AntlionClaw]:
        [ItemID.CactusSword,ItemID.IceBlade,ItemID.BladeofGrass,ItemID.FieryGreatsword,ItemID.AntlionClaw];
    private static readonly int[] FlyingHosts=SequenceOnly||ColdOnly?[ItemID.PsychoKnife,ItemID.Bladetongue,ItemID.Flymeal,ItemID.DD2SquireDemonSword,ItemID.AntlionClaw,ItemID.CandyCaneSword]:
        FalconBreakerOnly||PhaseOnly?[ItemID.Cutlass,ItemID.PsychoKnife,ItemID.Keybrand,ItemID.Bladetongue,ItemID.Flymeal,ItemID.DD2SquireDemonSword]:
        [ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade];
    private static readonly string[] Names=ColdOnly?["frostbrand-own","frostbrand-support","ice-sickle-own","ice-sickle-support"]:
        SequenceOnly?["cutlass-own","cutlass-support","keybrand-own","keybrand-support"]:
        FalconBreakerOnly?["falcon-own","falcon-support","breaker-own","breaker-support"]:
        PhaseOnly?["meteor-own","meteor-support","crystal-own","crystal-support"]:LightsBaneOnly?["lights-bane-own","lights-bane-support"]:
        MuramasaOnly?["muramasa-own","muramasa-support"]:AntlionOnly?["antlion-own","antlion-support"]:
        ["cactus-own","cactus-support","ice-own","ice-support","grass-own","grass-support","volcano-own","volcano-support","antlion-own","antlion-support"];
    private static readonly Vector2[] Positions=[new(150,0),new(215,0),new(180,-65),new(180,65),new(260,-95),new(260,95),new(290,0)];
    private readonly int[] targets=Enumerable.Repeat(-1,7).ToArray();
    private readonly Case[] cases=Names.Select(n=>new Case{Name=n}).ToArray();
    // 引擎会重用Projectile容器，元数据监测必须按每次SetDefaults产生的载荷实例记一次。
    private readonly HashSet<EarlySwordPayload> validated=[];
    private readonly HashSet<SoulSource> validatedFlashes=[];
    private bool serverDamaged;
    private long serverLifeLoss;
    private int previousTotalLife=-1,metadataErrors;
    private Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    private sealed class Case
    {
        public string Name {get;set;}
        public int ActivityFrames {get;set;}
        public int ObservedProjectiles {get;set;}
        public int SourceErrors {get;set;}
        public int EarlyHits {get;set;}
        public int Launches {get;set;}
        public int GrassPositiveHits {get;set;}
        public int GrassNegativeHits {get;set;}
        public int VolcanoFlashFrames {get;set;}
        public int VolcanoFlashes {get;set;}
        public long PrimaryDamage {get;set;}
        public long EarlyDamage {get;set;}
        public long OtherDerivedDamage {get;set;}
        public string Screenshot {get;set;}="";
        public int ScreenshotTick {get;set;}
        public string ScreenshotSha256 {get;set;}="";
        public string PackageSha256 {get;set;}="";
        public List<SourceSample> Sources {get;set;}=[];
        public List<FlashSample> FlashSources {get;set;}=[];
        public HashSet<int> PrimaryTargets {get;set;}=[];
    }
    private sealed record SourceSample(int Owner,int Identity,int Projectile,int SourceWeapon,int HostSlot,int PrimaryOrdinal,string SoulId,int Crit,int Cooldown,float Ai0,float Ai1,float Ai2);
    private sealed record FlashSample(int Owner,int Identity,int Projectile,int SourceWeapon,int HostSlot,int PrimaryOrdinal,string SoulId,int Damage,bool Friendly,bool Hostile);
    private int CurrentCase=>CaseAt(tick);
    private static int CaseAt(int frame)
    {frame=Math.Clamp(frame,0,Duration-1);return frame/1000*2+(frame%1000>=480?1:0);}
    public override void Load()
    {
        if(!Enabled)return;current=this;
        if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}
    }
    public override void Unload(){Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;if(current==this)current=null;}
    public override void OnWorldLoad()
    {
        if(!Enabled)return;worldReady=true;
        if(Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}
    }
    public override void OnWorldUnload()=>worldReady=false;
    private void Enter(GameTime time)
    {
        if(!Enabled||Main.dedServ||finished)return;
        try
        {
            if(prepared&&Main.gameMenu){finished=true;Write(false,"disconnected before completion");throw new Exception("四剑战斗完成前已断开连接："+Main.statusText);}
            if(entering||!Main.gameMenu||Main.menuMode!=0)return;
            entering=true;session.Connect("ES_");
        }
        catch(Exception ex){session.Fail(ex);Main.instance.Exit();}
    }
    private void Prepare(Player player)
    {
        soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId=session.SoulId(session.Role);soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
        for(int i=0;i<6;i++)soul.Hosts[i]=new Item(FlyingHosts[i]);
        soul.Hosts[6]=new Item(ItemID.BoneSword);soul.Hosts[7]=new Item(ItemID.WoodenSword);
        soul.Hosts[8]=new Item(ItemID.CopperBroadsword);soul.Hosts[9]=new Item(ItemID.BorealWoodSword);
        soul.SupportHosts[0]=new Item(ItemID.PearlwoodSword);soul.SupportHosts[1]=new Item(ItemID.PalmWoodSword);soul.SupportHosts[2]=new Item(ItemID.EnchantedSword);
        // 实际物品保存在隔离背包，换阶段移动同一对象；禁止主槽和支援同时各造一份。
        for(int i=0;i<Weapons.Length;i++)player.inventory[10+i]=new Item(Weapons[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();prepared=true;
        Configure(player,0);SyncGear(player);
    }
    private void Configure(Player player,int index)
    {
        if(configured==index)return;
        foreach(var outgoing in new[]{soul.Hosts[6],soul.SupportHosts[3]})
        {
            int old=Array.IndexOf(Weapons,outgoing.type);
            if(old>=0)player.inventory[10+old]=outgoing;
        }
        soul.Hosts[6]=new Item(ItemID.BoneSword);soul.SupportHosts[3]=new Item();
        int kind=index/2;Item item=player.inventory[10+kind];
        if(item.IsAir||item.type!=Weapons[kind])throw new Exception("阶段物品真实对象丢失："+Names[index]);
        player.inventory[10+kind]=new Item();
        if(index%2==0)soul.Hosts[6]=item;else soul.SupportHosts[3]=item;
        soul.RefreshStats();
        if(soul.SupportCapacity<4||soul.HostedWood.Count!=4||FlyingBladeFamily.Count(soul)<6)
            throw new Exception("真实槽位组合未达到四支援/四木/六飞刃："+Names[index]);
        configured=index;SyncGear(player);
    }
    private static void SyncGear(Player player)
    {
        NetMessage.SendData(MessageID.SyncEquipment,number:player.whoAmI,number2:0);
        for(int i=10;i<10+Weapons.Length;i++)NetMessage.SendData(MessageID.SyncEquipment,number:player.whoAmI,number2:i);
        NetMessage.SendData(MessageID.PlayerControls,number:player.whoAmI);
    }
    public override void PostUpdateEverything()
    {
        if(!Enabled||finished||(Main.dedServ?!worldReady:Main.gameMenu))return;
        try
        {
            if(Main.dedServ){Server();return;}
            var player=Main.LocalPlayer;Main.hideUI=true;Main.mapStyle=0;Main.mapFullscreen=false;Main.playerInventory=false;
            player.Center=Anchor;player.velocity=Vector2.Zero;player.immune=true;player.immuneTime=60;player.statLife=player.statLifeMax2;
            if(!prepared)Prepare(player);
            NPC clock=Main.npc.FirstOrDefault(n=>n.active&&n.ModNPC is FlyingBladeTestTarget);
            if(clock==null)
            {
                if(++waitingTicks%60==0)Write(false,"waiting ready targets");
                if(waitingTicks>7200)throw new Exception("等待服务器真实双端装备及目标超时");return;
            }
            tick=Math.Max(tick,(int)clock.ai[0]);Configure(player,CurrentCase);Observe();
            if(session.Role=="owner"&&tick<Duration)
            {
                int[] launches=[120,180,240,300,600,660,720,780];
                foreach(int launch in launches)
                {
                    int absolute=tick/1000*1000+launch;
                    if(tick<absolute||lastLaunchTick>=absolute)continue;
                    // 网络时钟跳跃时只补当前最近到达的节点，不把过期一整段场景的发射堆在一起。
                    if(tick-absolute>45){lastLaunchTick=absolute;continue;}
                    Launch(player);
                    cases[CurrentCase].Launches++;
                    lastLaunchTick=absolute;
                }
            }
            if(tick-lastReportTick>=60){lastReportTick=tick;Write(false,"running");}
            if(tick>=Duration)
            {
                finished=true;Write(Passed(),"completed");Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();
            }
        }
        catch(Exception ex){finished=true;session.Fail(ex);Write(false,"exception");if(!Main.dedServ)Main.instance.Exit();}
    }

    private void Launch(Player player)
    {
        int aimIndex=SequenceOnly&&CurrentCase<2?cases[CurrentCase].Launches%2:0;
        Vector2 aim=Anchor+TargetOffset(aimIndex);
        if(EntityMode)
        {
            Vector2 adjustment=aim-Main.MouseWorld;
            Main.mouseX+=(int)MathF.Round(adjustment.X);Main.mouseY+=(int)MathF.Round(adjustment.Y);
            int slot=soul.EmitBlade(player,soul.Hosts[6],6,1);
            if(slot<0||slot>=Main.maxProjectiles||Main.projectile[slot].ModProjectile is not SoulBlade)
                throw new Exception("实体剑未生成："+Names[CurrentCase]);
            return;
        }
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=10;hand.AimOverride=aim;
        if(!hand.Launch(soul))throw new Exception("真实手掷未生成："+Names[CurrentCase]);
    }

    private Vector2 TargetOffset(int index)
    {
        if(ColdOnly)
        {
            // 寒霜剑两路分别穿过一座靶；镰刀内外圈另设两种距离。
            if(index==0)return new(142,0);
            if(index<=2)return CurrentCase<2?new(239,index==1?-30:30):new(166+(index-1)*24,index==1?-30:28);
            return new(440+index*24,-80);
        }
        if(!SequenceOnly)return Positions[index];
        // 双向靶仍在连斩射程内，防止两次不同准星都只打到前排同一个靶。
        if(CurrentCase<2&&index<2)return new(index==0?80:-80,0);
        if(CurrentCase>=2&&index==0)return new(150,0);
        return new(440+index*24,-80);
    }
    private void Server()
    {
        var peers=Main.player.Where(p=>p.active&&p.name.StartsWith("ES_",StringComparison.Ordinal)).ToArray();
        bool ready=peers.Length>=2&&new[]{"owner","observer"}.All(role=>peers.Any(p=>p.name=="ES_"+role&&p.inventory[0].ModItem is SoulItem s&&s.SoulId==session.SoulId(role)));
        if(!started)
        {
            if(!ready){if(++waitingTicks%60==0)Write(false,"waiting ready players");return;}
            for(int i=0;i<targets.Length;i++)
                targets[i]=NPC.NewNPC(new EntitySource_Misc("EarlySwordMultiplayerCheck"),(int)(Anchor.X+TargetOffset(i).X),(int)(Anchor.Y+TargetOffset(i).Y),ModContent.NPCType<FlyingBladeTestTarget>());
            if(targets.Any(i=>i<0||i>=Main.maxNPCs))throw new Exception("服务器七目标创建失败");
            started=true;
        }
        tick++;
        foreach(int i in Enumerable.Range(0,targets.Length))
        {
            NPC npc=Main.npc[targets[i]];if(!npc.active)throw new Exception("百万生命目标意外消失");
            if(SequenceOnly&&CurrentCase>=2)npc.life=Math.Min(npc.life,npc.lifeMax/2);
            npc.Center=Anchor+TargetOffset(i);npc.velocity=Vector2.Zero;npc.noGravity=true;npc.noTileCollide=true;npc.knockBackResist=0;
            npc.ai[0]=tick;if(tick%10==0||tick>=Duration)npc.netUpdate=true;
        }
        int life=targets.Sum(i=>Main.npc[i].life);
        if(previousTotalLife>=0&&life<previousTotalLife){serverDamaged=true;serverLifeLoss+=previousTotalLife-life;}
        previousTotalLife=life;Observe();
        if(tick%30==0)Write(false,"running");
        if(tick>=Duration){finished=true;Write(Passed(),"completed");}
    }
    private static int PayloadCase(Projectile p,EarlySwordKind kind)
    {
        int provider=PhaseOnly?Array.FindIndex(Weapons,type=>EarlySwordRules.ForItem(type).Kind==kind):Array.IndexOf(Weapons,EarlySwordRules.For(kind).Type);
        if(provider<0)return -1;
        var source=p.GetGlobalProjectile<SoulSource>();return provider*2+(source.SourceWeapon==Weapons[provider]?0:1);
    }
    private void Observe()
    {
        var active=new HashSet<int>();
        var visibleFlashes=new HashSet<int>();
        foreach(var projectile in Main.ActiveProjectiles)
        {
            if(projectile.ModProjectile is EarlyVolcanoFlash)
            {
                int provider=Array.IndexOf(Weapons,ItemID.FieryGreatsword);
                if(provider<0||projectile.owner<0||projectile.owner>=Main.maxPlayers||Main.player[projectile.owner].name!="ES_owner")continue;
                var flashSource=projectile.GetGlobalProjectile<SoulSource>();
                int flashIndex=provider*2+(flashSource.SourceWeapon==ItemID.FieryGreatsword?0:1);
                visibleFlashes.Add(flashIndex);
                if(!validatedFlashes.Add(flashSource))continue;
                var flashEntry=cases[flashIndex];flashEntry.VolcanoFlashes++;
                int flashSlot=flashSource.HostSlot;int flashExpected=flashSlot>=0&&flashSlot<6?FlyingHosts[flashSlot]:flashSlot switch{6=>flashIndex%2==0?ItemID.FieryGreatsword:ItemID.BoneSword,7=>ItemID.WoodenSword,8=>ItemID.CopperBroadsword,9=>ItemID.BorealWoodSword,_=>0};
                bool flashValid=flashSource.SoulId==session.SoulId("owner")&&flashSlot>=0&&flashSlot<10&&flashSource.PrimaryOrdinal==flashSlot&&
                    flashSource.SourceWeapon==flashExpected&&flashExpected>0&&projectile.damage==0&&!projectile.friendly&&!projectile.hostile;
                if(flashIndex%2==0)flashValid&=flashSlot==6&&flashExpected==ItemID.FieryGreatsword;else flashValid&=flashExpected!=ItemID.FieryGreatsword;
                if(!flashValid){flashEntry.SourceErrors++;metadataErrors++;}
                if(flashEntry.FlashSources.Count<8)flashEntry.FlashSources.Add(new(projectile.owner,projectile.identity,projectile.type,
                    flashSource.SourceWeapon,flashSlot,flashSource.PrimaryOrdinal,flashSource.SoulId,projectile.damage,projectile.friendly,projectile.hostile));
                continue;
            }
            var payload=projectile.GetGlobalProjectile<EarlySwordPayload>();if(payload.Kind==EarlySwordKind.None)continue;
            // 旁观角色也持有同一测试构筑；只将拥有端真实发射归入拥有端的场景证据。
            if(projectile.owner<0||projectile.owner>=Main.maxPlayers||Main.player[projectile.owner].name!="ES_owner")continue;
            int index=PayloadCase(projectile,payload.Kind);if(index<0)continue;active.Add(index);
            if(!validated.Add(payload))continue;
            var entry=cases[index];entry.ObservedProjectiles++;var source=projectile.GetGlobalProjectile<SoulSource>();
            entry.PackageSha256=session.PackageHash;
            if(entry.Sources.Count<8)entry.Sources.Add(new(projectile.owner,projectile.identity,projectile.type,source.SourceWeapon,source.HostSlot,source.PrimaryOrdinal,source.SoulId,projectile.CritChance,projectile.localNPCHitCooldown,projectile.ai[0],projectile.ai[1],projectile.ai[2]));
            int slot=source.HostSlot;int expected=slot>=0&&slot<6?FlyingHosts[slot]:slot switch{6=>index%2==0?Weapons[index/2]:ItemID.BoneSword,7=>ItemID.WoodenSword,8=>ItemID.CopperBroadsword,9=>ItemID.BorealWoodSword,_=>0};
            bool valid=projectile.owner>=0&&projectile.owner<Main.maxPlayers&&Main.player[projectile.owner].name=="ES_owner"&&
                source.SoulId==session.SoulId("owner")&&slot>=0&&slot<10&&source.PrimaryOrdinal==slot&&source.SourceWeapon==expected&&expected>0&&
                !SoulPrimaryCombat.IsPrimary(projectile)&&projectile.usesLocalNPCImmunity&&projectile.localNPCHitCooldown==-1;
            if(index%2==0)valid&=slot==6&&source.SourceWeapon==Weapons[index/2];else valid&=source.SourceWeapon!=Weapons[index/2];
            if(PhaseOnly)valid&=projectile.ModProjectile is PhaseSwordCut&&projectile.ai[2]==Weapons[index/2];
            if(!valid){entry.SourceErrors++;metadataErrors++;}
        }
        foreach(int index in active)cases[index].ActivityFrames++;
        foreach(int index in visibleFlashes)cases[index].VolcanoFlashFrames++;
    }
    private void Capture(GameTime time)
    {
        if(!Enabled||Main.dedServ||Main.gameMenu||!prepared||finished||tick>=Duration)return;
        int index=CurrentCase;if(cases[index].Screenshot.Length>0)return;
        bool volcano=Weapons[index/2]==ItemID.FieryGreatsword;
        if(!Main.projectile.Any(p=>p.active&&p.owner>=0&&p.owner<Main.maxPlayers&&Main.player[p.owner].name=="ES_owner"&&
            (volcano?p.ModProjectile is EarlyVolcanoFlash&&
                (p.GetGlobalProjectile<SoulSource>().SourceWeapon==ItemID.FieryGreatsword)==(index%2==0):
                p.GetGlobalProjectile<EarlySwordPayload>().Kind!=EarlySwordKind.None&&PayloadCase(p,p.GetGlobalProjectile<EarlySwordPayload>().Kind)==index&&
                    (!MuramasaOnly || p.ModProjectile is EarlyMuramasaCross cross && cross.CanDamage()==true)&&
                    (!LightsBaneOnly || p.ModProjectile is EarlyLightsBaneAmbush ambush && ambush.CanDamage()==true)&&
                    (!PhaseOnly || p.ModProjectile is PhaseSwordCut phase && phase.CanDamage()==true)&&
                    (!(FalconBreakerOnly||SequenceOnly||ColdOnly) || p.ModProjectile.CanDamage()==true))))return;
        try
        {
            string path=session.Role+"-"+Names[index]+".png";session.Capture(path);cases[index].Screenshot=path;cases[index].ScreenshotTick=tick;
            cases[index].ScreenshotSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(session.Output,path)))).ToLowerInvariant();
        }
        catch(Exception ex){session.Fail(ex);finished=true;Write(false,"capture exception");Main.instance.Exit();}
    }
    internal static int BirthCase(Projectile projectile)=>current!=null&&current.Enabled&&current.session.Role=="owner"&&projectile.owner==Main.myPlayer?current.CurrentCase:-1;
    internal static void RecordHit(Projectile projectile,NPC target,int damage,int birthCase)
    {
        var fixture=current;if(fixture==null||!fixture.Enabled||fixture.finished||fixture.session.Role!="owner"||damage<=0||projectile.owner!=Main.myPlayer||target.ModNPC is not FlyingBladeTestTarget)return;
        var source=projectile.GetGlobalProjectile<SoulSource>();if(source.SoulId!=fixture.session.SoulId("owner"))return;
        var kind=projectile.GetGlobalProjectile<EarlySwordPayload>().Kind;
        if(kind!=EarlySwordKind.None)
        {
            int index=PayloadCase(projectile,kind);if(index<0)return;
            fixture.cases[index].EarlyHits++;fixture.cases[index].EarlyDamage+=damage;
            if(kind==EarlySwordKind.Grass)
            {if(projectile.ai[0]>0)fixture.cases[index].GrassPositiveHits++;else if(projectile.ai[0]<0)fixture.cases[index].GrassNegativeHits++;}
        }
        else
        {
            int index=birthCase>=0&&birthCase<Names.Length?birthCase:fixture.CurrentCase;
            if(SoulPrimaryCombat.IsPrimary(projectile))
            {
                fixture.cases[index].PrimaryDamage+=damage;
                if(SequenceOnly)fixture.cases[index].PrimaryTargets.Add(target.whoAmI);
            }
            else fixture.cases[index].OtherDerivedDamage+=damage;
        }
    }
    private bool Passed()=>Main.player.Count(p=>p.active&&p.name.StartsWith("ES_",StringComparison.Ordinal))>=2&&
        metadataErrors==0&&cases.Select((c,i)=>Weapons[i/2]==ItemID.FieryGreatsword?
            c.VolcanoFlashFrames>0&&c.VolcanoFlashes>0:c.ActivityFrames>0&&c.ObservedProjectiles>0).All(v=>v)&&
        (session.Role=="server"?serverDamaged:cases.All(c=>c.Screenshot.Length>0)&&(session.Role!="owner"||cases.All(c=>c.EarlyHits>0&&c.EarlyDamage>0)));
    private void Write(bool passed,string state)
    {
        Directory.CreateDirectory(session.Output);
        var peers=Main.player.Where(p=>p.active).Select(p=>new{p.whoAmI,p.name,heldSoul=(p.HeldItem.ModItem as SoulItem)?.SoulId}).ToArray();
        string json=JsonSerializer.Serialize(new{role=session.Role,passed,state,tick,netMode=Main.netMode,player=Main.myPlayer,
            earlySwordSetup=true,duration=Duration,worldReady=Main.dedServ?worldReady:!Main.gameMenu,connectedPlayers=peers.Length,
            actualClients=peers.Count(p=>p.name.StartsWith("ES_",StringComparison.Ordinal)),clients=peers,
            primaryOrganization=EntityMode?"entity-sword":"flying-blade",
            metadataErrors,serverDamaged,serverLifeLoss,cases,captured=cases.Count(c=>c.Screenshot.Length>0),screenAvailable=!Main.dedServ,
            productionPackageSha256=session.PackageHash,ownerSoulId=session.SoulId("owner"),observerSoulId=session.SoulId("observer"),
            sources=Main.player.Where(p=>p.active).Select(p=>new{p.name,p.selectedItem,souls=p.inventory.Select(i=>i.ModItem).OfType<SoulItem>().Select(s=>new{s.SoulId,s.Attached,wood=s.HostedWood.Count,support=s.SupportCapacity,flying=FlyingBladeFamily.Count(s)}).ToArray()}).ToArray(),
            targets=Main.npc.Where(n=>n.active&&n.ModNPC is FlyingBladeTestTarget).Select(n=>new{n.whoAmI,n.life,n.lifeMax,n.defense}).ToArray(),
            naturalGameplayTested=false,damageAttribution="服务器生命损失包含全部真实战斗来源；分项伤害仅为拥有端实际OnHitNPC记录。"},new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        File.WriteAllText(Path.Combine(session.Output,session.Role+".json"),json);
        File.AppendAllText(Path.Combine(session.Output,session.Role+"-timeline.jsonl"),json.Replace("\r","").Replace("\n","")+"\n");
    }
}

// 观察真正发生的生产命中，不调用命中入口、不补造服务器伤害，也不给旁观端生成弹体。
public class EarlySwordMultiplayerProbe : GlobalProjectile
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_EARLY_SWORD_MP")=="1";
    public override bool InstancePerEntity=>true;
    private int birthCase=-1;
    public override void OnSpawn(Projectile projectile,IEntitySource source)=>birthCase=EarlySwordMultiplayerCheck.BirthCase(projectile);
    public override void OnHitNPC(Projectile projectile,NPC target,NPC.HitInfo hit,int damageDone)=>EarlySwordMultiplayerCheck.RecordHit(projectile,target,damageDone,birthCase);
}
