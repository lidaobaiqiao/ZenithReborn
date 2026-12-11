using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 三进程联机夹具：使用真实专用服务器和两个图形客户端；只在专属隔离目录启用。
// 所有世界/人物均来自旧隔离档，自动操作不作为自然游玩或玩家手感证据。
public class FlyingBladeMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private string Role=>session.Role;
    private string Output=>session.Output;
    private bool Mixed=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_MIXED")=="1";
    private bool Prehard=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_PREHARD")=="1";
    private bool WoodSpecial=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_WOOD_SPECIAL")=="1";
    private bool BirthCurse=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_BIRTH_CURSE")=="1";
    private bool Enabled=>Environment.GetEnvironmentVariable("ZENITH_JIANSU_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_ENVIRONMENT_DISCOVERY_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_PRECISION_TRIAL_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_GAUNTLET_TRIAL_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_SURVIVAL_TRIAL_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_EARLY_SWORD_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_CAVERN_SWORD_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_FLYING_CONTRACTS_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_FLYING_LIFECYCLE_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_LIVING_LIFECYCLE_MP")!="1"&&Environment.GetEnvironmentVariable("ZENITH_MAINLINE_SWORD_MP")!="1"&&session.Enabled;
    private bool entering,prepared,finished,serverWorld,serverDamaged;
    private int tick,waitingTicks,target=-1,hits,bursts,remoteImpacts,captured,lastCapture,holyFrames,oreFrames,environmentLayers;
    private SoulItem soul;
    private int guardMaximum,guardBlocked,dotSnapshots;
    private float dotForgeBonus,spamMaximum;
    private int acceptedSpawns;
    private int beamFrames,beeFrames,rotSettlements,rotDirectHits,rotDirectDamage,remoteBondHits,pendingRot=-1;
    private float rotBudgetConsumed;
    private readonly Dictionary<int,int> rotDamages=[],otherServerDamages=[],remoteDamages=[];
    private readonly record struct BurstSample(int Owner,int Source,int Identity,int Tier,float X,float Y);
    private readonly HashSet<FlyingBladeMarkBurst> observedBursts=[];
    private readonly List<BurstSample> burstSnapshots=[];
    private readonly List<int> burstCaptureAges=[];
    private readonly record struct BirthSample(int owner,int identity,int host,float x,float y,bool disabled);
    // identity仅在同一拥有者的活动弹幕中唯一，回收槽后会复用；生命周期监测必须以实际弹体实例为键。
    private readonly Dictionary<FlyingBladeShot,BirthSample> birthSnapshots=[];
    private int birthChanges;
    private static void CountDamage(Dictionary<int,int> counts,int damage)=>counts[damage]=counts.GetValueOrDefault(damage)+1;
    private static FlyingBladeMultiplayerCheck current;
    private MonoMod.RuntimeDetour.Hook consumeHook,strikeHook,packetHook;
    private int woodPackets,bondPackets,markPackets;
    private delegate void PacketOriginal(global::ZenithReborn.ZenithReborn mod,System.IO.BinaryReader reader,int who);
    private delegate void ConsumeOriginal(NPC npc,int player,string soul,float amount);
    private delegate int StrikeOriginal(NPC npc,NPC.HitInfo hit,bool fromNet,bool noPlayerInteraction);
    private Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    private string RunSoulId(string role)=>session.SoulId(role);
    public override void Load()
    {
        if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}
        if(!Enabled||!WoodSpecial)return;
        current=this;var flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
        consumeHook=new(typeof(WoodCombat).GetMethod(nameof(WoodCombat.ConsumeOwnDot)),typeof(FlyingBladeMultiplayerCheck).GetMethod(nameof(Consume),flags));
        strikeHook=new(typeof(NPC).GetMethod(nameof(NPC.StrikeNPC),[typeof(NPC.HitInfo),typeof(bool),typeof(bool)]),typeof(FlyingBladeMultiplayerCheck).GetMethod(nameof(Strike),flags));
        packetHook=new(typeof(global::ZenithReborn.ZenithReborn).GetMethod("HandlePacket"),typeof(FlyingBladeMultiplayerCheck).GetMethod(nameof(Packet),flags));
    }
    public override void Unload(){Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;consumeHook?.Dispose();strikeHook?.Dispose();packetHook?.Dispose();current=null;}
    private static void Packet(PacketOriginal original,global::ZenithReborn.ZenithReborn mod,System.IO.BinaryReader reader,int who)
    {
        // 只统计真实到达的帧，复位读取位置后交还生产处理，不代替任何服务器校验。
        long position=reader.BaseStream.Position;byte action=reader.ReadByte();reader.BaseStream.Position=position;
        if(current!=null&&Main.netMode==NetmodeID.Server)
        {if(action==3)current.woodPackets++;else if(action==12)current.bondPackets++;else if(action==13)current.markPackets++;}
        original(mod,reader,who);
    }
    private static void Consume(ConsumeOriginal original,NPC npc,int player,string soul,float amount)
    {
        float before=WoodCombat.OwnDotBudget(npc,player,soul);original(npc,player,soul,amount);
        var fixture=current;
        if(fixture==null||Main.netMode!=NetmodeID.Server||soul!=fixture.RunSoulId("owner"))return;
        float consumed=before-WoodCombat.OwnDotBudget(npc,player,soul);
        if(consumed<=0)return;
        fixture.rotSettlements++;fixture.rotBudgetConsumed+=consumed;fixture.pendingRot=npc.whoAmI;
    }
    private static int Strike(StrikeOriginal original,NPC npc,NPC.HitInfo hit,bool fromNet,bool noPlayerInteraction)
    {
        var fixture=current;bool tracked=fixture!=null&&Main.netMode==NetmodeID.Server&&fixture.pendingRot==npc.whoAmI;
        if(tracked)fixture.pendingRot=-1;
        bool remote=fixture!=null&&Main.netMode==NetmodeID.MultiplayerClient&&fromNet&&npc.ModNPC is FlyingBladeTestTarget&&
            hit.DamageType==new NPC.HitInfo().DamageType&&!hit.Crit&&hit.HitDirection==0&&hit.Knockback==0;
        int before=npc.life,result=original(npc,hit,fromNet,noPlayerInteraction);
        if(tracked&&npc.life<before)
        {fixture.rotDirectHits++;fixture.rotDirectDamage+=before-npc.life;CountDamage(fixture.rotDamages,hit.Damage);}
        else if(fixture!=null&&Main.netMode==NetmodeID.Server&&!fromNet&&npc.ModNPC is FlyingBladeTestTarget&&npc.life<before)
            CountDamage(fixture.otherServerDamages,hit.Damage);
        if(remote&&npc.life<before){fixture.remoteBondHits++;CountDamage(fixture.remoteDamages,hit.Damage);}
        return result;
    }
    private void Capture(GameTime time)
    {
        if(!Enabled||Role=="server"||Main.gameMenu||captured>=3||tick-lastCapture<90)return;
        var burst=Array.Find(Main.projectile,p=>p.active&&p.ModProjectile is FlyingBladeMarkBurst {Age:>=5 and <=9});
        if(burst?.ModProjectile is not FlyingBladeMarkBurst visual)return;
        burstCaptureAges.Add(visual.Age);
        session.Capture($"{Role}-combat-{captured++}.png");lastCapture=tick;
    }
    public override void OnWorldLoad(){serverWorld=true;if(Enabled&&Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}}
    public override void OnWorldUnload()=>serverWorld=false;
    private void Enter(GameTime time)
    {
        if(Enabled&&prepared&&!finished&&Main.gameMenu)
        {
            finished=true;Write(false,"disconnected before completion");
            File.WriteAllText(Path.Combine(Output,Role+"-failure.txt"),"战斗结束前返回菜单："+Main.statusText);Main.instance.Exit();return;
        }
        if(!Enabled||Role=="server"||entering||!Main.gameMenu||Main.menuMode!=0)return;
        entering=true;Directory.CreateDirectory(Output);
        try
        {
            session.Connect("FB_");
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(Output,Role+"-failure.txt"),ex.ToString());Main.instance.Exit();}
    }
    public override void PostUpdateEverything()
    {
        if(!Enabled||finished||(Main.dedServ?!serverWorld:Main.gameMenu))return;
        try
        {
            if(BirthCurse)
                foreach(var projectile in Main.ActiveProjectiles)
                    if(projectile.ModProjectile is FlyingBladeShot blade)
                    {
                        var birth=blade.Birth;var sample=new BirthSample(projectile.owner,projectile.identity,blade.HostType,birth.Offset.X,birth.Offset.Y,birth.ThinbladeDisabled);
                        if(birthSnapshots.TryGetValue(blade,out var previous)){if(previous!=sample)birthChanges++;}
                        else birthSnapshots.Add(blade,sample);
                    }
            ObserveBursts();
            if(Role=="server"){tick++;Server();return;}
            Player player=Main.LocalPlayer;
            // 隔离截图关闭小地图与界面遮挡，使目标、刀刃和爆发能在画面中直接核对。
            Main.hideUI=true;Main.mapStyle=0;Main.mapFullscreen=false;Main.playerInventory=false;
            player.Center=Anchor;player.velocity=Vector2.Zero;player.immune=true;player.immuneTime=60;player.statLife=player.statLifeMax2;
            if(!prepared)
            {
                prepared=true;soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
                soul.SoulId=RunSoulId(Role);
                soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
                if(BirthCurse)soul.Seals&=~(SoulCurses.Brain|SoulCurses.Cultist|SoulCurses.Bee|SoulCurses.Flower|SoulCurses.Temple);
                for(int i=0;i<10;i++)soul.Hosts[i]=new Item(FlyingBladeFamily.Weapons[i]);
                if(Mixed)
                {
                    soul.Hosts[6]=new Item(ItemID.WoodenSword);soul.Hosts[7]=new Item(ItemID.CopperShortsword);
                    soul.Hosts[8]=new Item(ItemID.Starfury);soul.Hosts[9]=new Item(ItemID.IceBlade);
                    soul.EnvironmentCollection|=EnvironmentRules.Bit(SwordEnvironment.Caverns);
                    soul.SetEnvironmentDomain(SwordEnvironment.Caverns);
                }
                if(Prehard)
                {
                    soul.Hosts[6]=new Item(ItemID.IronBroadsword);soul.Hosts[7]=new Item(ItemID.SilverBroadsword);
                    soul.Hosts[8]=new Item(ItemID.Starfury);soul.Hosts[9]=new Item(ItemID.TungstenBroadsword);
                    soul.SupportHosts[0]=new Item(ItemID.RichMahoganySword);soul.SupportHosts[1]=new Item(ItemID.AshWoodSword);
                }
                if(WoodSpecial)
                {
                    // 真实可达的六飞刃＋六木组合；已取得矿石圆满开放两奖励位，不伪造支援容量。
                    int[] mains=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,
                        ItemID.BeeKeeper,ItemID.LightsBane,ItemID.NightsEdge,ItemID.WoodenSword,ItemID.CopperBroadsword];
                    for(int i=0;i<10;i++)soul.Hosts[i]=new Item(mains[i]);
                    soul.OreCollectionMask=OreFamily.AllMaterials;
                    soul.ForestHosts[0]=new Item(ItemID.BorealWoodSword);soul.ForestHosts[1]=new Item(ItemID.PearlwoodSword);
                    int[] supports=[ItemID.PalmWoodSword,ItemID.RichMahoganySword,ItemID.EbonwoodSword,ItemID.EnchantedSword];
                    for(int i=0;i<supports.Length;i++)soul.SupportHosts[i]=new Item(supports[i]);
                    // 偏锋未解除时百炼只认真实前四主槽；铜剑放第三索引，不能用后槽伪造矿石联动。
                    if(BirthCurse)(soul.Hosts[3],soul.Hosts[9])=(soul.Hosts[9],soul.Hosts[3]);
                }
                player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
                NetMessage.SendData(MessageID.SyncEquipment,number:Main.myPlayer,number2:0);
                NetMessage.SendData(MessageID.PlayerControls,number:Main.myPlayer);
            }
            NPC npc=Main.npc.FirstOrDefault(n=>n.active&&n.ModNPC is FlyingBladeTestTarget);
            // 服务器必须收到两端本轮真实装备后才生成目标；连接名出现还不代表客户端已完成世界加载。
            if(tick==0&&npc==null)
            {
                waitingTicks++;if(waitingTicks%60==0)Write(false,"waiting ready target");
                if(waitingTicks>=7200){finished=true;Write(false,"peer timeout");Main.instance.Exit();}
                return;
            }
            tick++;
            if(Role=="owner"&&npc!=null&&tick>150&&tick%45==0&&tick<750)
            {
                var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=Mixed?10:5;hand.AimOverride=npc.Center;hand.Launch(soul);
            }
            foreach(Projectile projectile in Main.ActiveProjectiles)
            {
                if(projectile.ModProjectile is HolyHeavenStar)holyFrames++;
                if(projectile.ModProjectile is OreFlyingSword)oreFrames++;
                if(projectile.type==ProjectileID.EnchantedBeam)beamFrames++;
                if(projectile.type==ProjectileID.Bee)beeFrames++;
                if(projectile.ModProjectile is FlyingBladeShot blade)
                {
                    if(blade.DebugState.Contains("phase=Rotate"))hits++;
                    if(Role=="observer"&&blade.ImpactSerial>0)remoteImpacts++;
                }
            }
            if(npc!=null&&soul!=null)
                environmentLayers=Math.Max(environmentLayers,npc.GetGlobalNPC<EnvironmentTarget>().Find(player.whoAmI,soul.SoulId)?.Rock??0);
            if(Prehard&&npc!=null)
            {
                ObserveWood(npc);
                var guard=player.GetModPlayer<PrehardOrePlayer>();guardMaximum=Math.Max(guardMaximum,guard.State.GuardAmount);
                if(Role=="owner"&&guard.State.GuardAmount>0&&guardBlocked==0)
                {
                    // 走实际受伤入口验证护盾；输入只作用本夹具的隔离玩家。
                    player.immune=false;player.immuneTime=0;Array.Clear(player.hurtCooldowns);
                    player.Hurt(Terraria.DataStructures.PlayerDeathReason.ByNPC(npc.whoAmI),30,1,dodgeable:false,knockback:0);
                    guardBlocked=Math.Max(guardBlocked,guard.LastGuardBlocked);
                }
            }
            if(tick%60==0)Write(false,"running");
            if(tick>=900)
            {
                bool mixedPassed=!Mixed||holyFrames>0&&oreFrames>0&&(Role!="owner"||environmentLayers>0&&soul.YujianCharge>0);
                mixedPassed&=!Prehard||dotForgeBonus>0&&dotSnapshots>0&&(Role!="owner"||guardMaximum>0&&guardBlocked>0);
                mixedPassed&=!WoodSpecial||beamFrames>0&&beeFrames>0&&remoteBondHits>0;
                mixedPassed&=!BirthCurse||BirthPassed();
                finished=true;Write(hits>0&&captured>0&&(Role!="observer"||remoteImpacts>0)&&mixedPassed,"completed");
                Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();
            }
        }
        catch(Exception ex)
        {
            finished=true;Directory.CreateDirectory(Output);File.WriteAllText(Path.Combine(Output,Role+"-failure.txt"),ex.ToString());
            if(!Main.dedServ)Main.instance.Exit();
        }
    }
    private void ObserveBursts()
    {
        foreach(Projectile projectile in Main.ActiveProjectiles)
        {
            if(projectile.ModProjectile is not FlyingBladeMarkBurst visual)continue;
            if(projectile.owner!=Main.maxPlayers||visual.SourcePlayer<0||visual.SourcePlayer>=Main.maxPlayers||
                projectile.damage!=0||visual.CanDamage()!=false)
                throw new InvalidOperationException("印记表现弹幕编号归属、来源或伤害不符");
            bursts++;
            // 容器和网络编号可以复用，逐 ModProjectile 实例统计，保留同编号的后续真实出生。
            if(observedBursts.Add(visual))
                burstSnapshots.Add(new(projectile.owner,visual.SourcePlayer,projectile.identity,(int)projectile.ai[1],projectile.Center.X,projectile.Center.Y));
        }
    }
    private void Server()
    {
        spamMaximum=Math.Max(spamMaximum,Netplay.Clients.Max(c=>c.SpamProjectile));
        acceptedSpawns=Main.player.Where(p=>p.active).Sum(p=>p.GetModPlayer<SoulProjectileTraffic>().Accepted);
        var players=Main.player.Where(p=>p.active&&p.name.StartsWith("FB_")).ToArray();
        bool ready=players.Length>=2&&players.All(p=>p.inventory[0].ModItem is SoulItem s&&s.SoulId==RunSoulId(p.name[3..]));
        if(!ready){if(tick%60==0)Write(serverDamaged,"waiting ready players="+players.Length);return;}
        if(target<0)
        {
            target=NPC.NewNPC(new Terraria.DataStructures.EntitySource_Misc("FlyingMultiplayerCheck"),(int)Anchor.X+150,(int)Anchor.Y,ModContent.NPCType<FlyingBladeTestTarget>());
        }
        NPC npc=Main.npc[target];npc.Center=Anchor+new Vector2(150,0);npc.velocity=Vector2.Zero;
        npc.noGravity=true;npc.noTileCollide=true;npc.knockBackResist=0;
        if(npc.life<1000000)serverDamaged=true;
        if(Prehard)ObserveWood(npc);
        bool woodPassed=!WoodSpecial||rotSettlements>0&&rotBudgetConsumed>0&&rotDirectHits>0&&rotDirectDamage>0;
        woodPassed&=!BirthCurse||BirthPassed();
        if(tick%30==0){npc.netUpdate=true;Write(serverDamaged&&woodPassed,"running life="+npc.life);}
    }
    private void ObserveWood(NPC npc)
    {
        foreach(var state in npc.GetGlobalNPC<WoodCombat>().Contributions.Values.Where(s=>s.Soul==RunSoulId("owner")))
        {
            dotForgeBonus=Math.Max(dotForgeBonus,state.ForgeBonus);
            if(state.Time[3]>0&&state.Time[6]>0)dotSnapshots++;
        }
    }
    private void Write(bool passed,string state)
    {
        if(Role=="server"&&WoodSpecial)passed&=rotSettlements>0&&rotBudgetConsumed>0&&rotDirectHits>0&&rotDirectDamage>0;
        if(BirthCurse)passed&=BirthPassed();
        int expectedBurstTier=Mixed?1:2;
        passed&=burstSnapshots.Count>0&&burstSnapshots.All(burst=>burst.Tier==expectedBurstTier);
        Directory.CreateDirectory(Output);
        string report=JsonSerializer.Serialize(new {
            role=Role,passed,state,tick,netMode=Main.netMode,player=Main.myPlayer,hits,bursts,remoteImpacts,captured,
            burstSnapshots=burstSnapshots.ToArray(),burstCaptureAges,expectedBurstTier,
            mixedFamilySetup=Mixed,holyFrames,oreFrames,environmentLayers,charge=soul?.YujianCharge??0,
            prehardOreSetup=Prehard,guardMaximum,guardBlocked,dotSnapshots,dotForgeBonus,spamMaximum,acceptedSpawns,
            woodSpecialSetup=WoodSpecial,beamFrames,beeFrames,rotSettlements,rotBudgetConsumed,rotDirectHits,rotDirectDamage,remoteBondHits,
            woodPackets,bondPackets,markPackets,
            rotDamages,otherServerDamages,remoteDamages,
            birthCurseSetup=BirthCurse,birthChanges,birthSnapshots=birthSnapshots.Values.ToArray(),
            worldReady=Main.dedServ?serverWorld:!Main.gameMenu,connectedPlayers=Main.player.Count(p=>p.active),
            targets=Main.npc.Where(n=>n.active&&n.ModNPC is FlyingBladeTestTarget).Select(n=>new {n.life,valid=HardOrePlayer.ValidTarget(n),layers=n.GetGlobalNPC<FlyingBladeMarks>().Ledger.Display(Main.GameUpdateCount).Layers}).ToArray(),
            sources=Main.player.Where(p=>p.active).Select(p=>new {p.name,p.selectedItem,heldSoul=(p.HeldItem.ModItem as SoulItem)?.SoulId,
                souls=p.inventory.Select(i=>i.ModItem).OfType<SoulItem>().Select(s=>new{s.SoulId,s.Attached,count=FlyingBladeFamily.Count(s),wood=s.HostedWood.Count,support=s.SupportCapacity}).ToArray()}).ToArray(),
            blades=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).Take(5).Select(p=>new{p.owner,p.identity,p.damage,id=((FlyingBladeShot)p.ModProjectile).SoulId,tier=((FlyingBladeShot)p.ModProjectile).MarkTier}).ToArray(),
            productionPackageSha256=session.PackageHash,
            naturalGameplayTested=false
        },new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(Path.Combine(Output,Role+".json"),report);
        File.AppendAllText(Path.Combine(Output,Role+"-timeline.jsonl"),report.Replace("\r","").Replace("\n","")+"\n");
    }
    private bool BirthPassed()=>birthChanges==0&&birthSnapshots.Count>=80&&
        birthSnapshots.Values.Any(b=>b.disabled)&&birthSnapshots.Values.Any(b=>!b.disabled)&&
        birthSnapshots.Values.All(b=>float.IsFinite(b.x)&&float.IsFinite(b.y)&&new Vector2(b.x,b.y).Length()>0&&
            new Vector2(b.x,b.y).Length()<=SoulDeviation.MaxOffsetAt(CurseStage.Cursed));
}

// 固定生命上限必须存在于两端的类型定义中，不能只在服务器改原版 NPC 的 lifeMax。
public class FlyingBladeTestTarget : ModNPC
{
    public override string Texture=>"Terraria/Images/NPC_"+NPCID.Zombie;
    public override void SetDefaults()
    {
        NPC.width=32;NPC.height=48;NPC.lifeMax=1000000;NPC.damage=0;NPC.defense=0;
        NPC.noGravity=true;NPC.noTileCollide=true;NPC.knockBackResist=0;NPC.aiStyle=-1;
    }
}
