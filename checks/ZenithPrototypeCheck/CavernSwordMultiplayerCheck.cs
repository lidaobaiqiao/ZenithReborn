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

// 双剑真实多人：只移动真实装备、调用手掷、观察权威控制与引擎实际命中。
public class CavernSwordMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private bool Enabled=>Environment.GetEnvironmentVariable("ZENITH_CAVERN_SWORD_MP")=="1"&&session.Enabled;
    private bool entering,prepared,finished,worldReady,started;
    private int tick,waiting,lastLaunch=-1,configured=-1,targetIndex=-1,lastReport=-60;
    private SoulItem soul;
    private static CavernSwordMultiplayerCheck current;
    private const int Duration=2400;
    private static readonly int[] Weapons=[ItemID.BoneSword,ItemID.BloodButcherer];
    private static readonly int[] Phases=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade];
    private static readonly string[] Names=["bone-own","bone-support","blood-own","blood-support"];
    private readonly Case[] cases=Names.Select(n=>new Case{Name=n}).ToArray();
    private readonly HashSet<CavernSwordMultiplayerProbe> seen=[];
    private MonoMod.RuntimeDetour.Hook packetHook;
    private delegate void PacketOriginal(global::ZenithReborn.ZenithReborn mod,BinaryReader reader,int who);
    private static readonly FieldInfo BloodToken=typeof(CavernBloodCut).GetField("token",BindingFlags.Instance|BindingFlags.NonPublic);
    internal static Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    internal static Vector2 TargetAnchor=>Anchor+new Vector2(150,0);
    private int CurrentCase=>Math.Clamp(tick,0,Duration-1)/600;
    private NPC Target=>Main.npc.FirstOrDefault(n=>n.active&&n.ModNPC is CavernSwordMultiplayerTarget);
    private sealed class Case
    {
        public string Name{get;set;}
        public int Launches{get;set;}
        public int PrimaryHits{get;set;}
        public int BloodHits{get;set;}
        public long BloodDamage{get;set;}
        public int PrimaryObserved{get;set;}
        public int BloodObserved{get;set;}
        public int BloodActivityFrames{get;set;}
        public int NpcPackets{get;set;}
        public int NpcControlPackets{get;set;}
        public List<object> NetworkSamples{get;set;}=[];
        public int ControlFrames{get;set;}
        public int BaselineFrames{get;set;}
        public int ControlVelocityErrors{get;set;}
        public int SourceErrors{get;set;}
        public int RootOrRepeatErrors{get;set;}
        public int AcceptedControlRequests{get;set;}
        public long TargetToken{get;set;}
        public int TargetSlot{get;set;}=-1;
        public int MaximumBoneLeft{get;set;}
        public long ServerLifeLossAllSources{get;set;}
        public string Screenshot{get;set;}="";
        public string ScreenshotSha256{get;set;}="";
        public int ScreenshotTick{get;set;}
        public List<SourceSample> Sources{get;set;}=[];
        public List<object> Controls{get;set;}=[];
        public List<object> VelocitySamples{get;set;}=[];
    }
    private sealed record SourceSample(int Tick,int Owner,int Identity,int Projectile,int Weapon,int Slot,int Ordinal,string SoulId,bool Primary,int TargetSlot,long Token);
    public override void Load()
    {
        if(!Enabled)return;current=this;
        if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}
        // 只旁听现有action14，再原样交回生产处理；不调用控制或接收入口。
        packetHook=new(typeof(global::ZenithReborn.ZenithReborn).GetMethod("HandlePacket"),
            typeof(CavernSwordMultiplayerCheck).GetMethod(nameof(Packet),BindingFlags.Static|BindingFlags.NonPublic));
    }
    public override void Unload(){Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;packetHook?.Dispose();if(current==this)current=null;}
    public override void OnWorldLoad(){if(!Enabled)return;worldReady=true;if(Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}}
    public override void OnWorldUnload()=>worldReady=false;
    private void Enter(GameTime time)
    {
        if(!Enabled||Main.dedServ||finished)return;
        try
        {
            if(prepared&&Main.gameMenu)throw new Exception("双剑场景未完成就断开连接："+Main.statusText);
            if(entering||!Main.gameMenu||Main.menuMode!=0)return;
            entering=true;session.Connect("CS_");
        }
        catch(Exception ex){Abort(ex);}
    }
    private void Prepare(Player player)
    {
        soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId=session.SoulId(session.Role);soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
        for(int i=0;i<6;i++)soul.Hosts[i]=new Item(Phases[i]);
        soul.Hosts[6]=new Item(ItemID.EnchantedSword);soul.Hosts[7]=new Item(ItemID.WoodenSword);
        soul.Hosts[8]=new Item(ItemID.CopperBroadsword);soul.Hosts[9]=new Item(ItemID.BorealWoodSword);
        soul.SupportHosts[0]=new Item(ItemID.PearlwoodSword);soul.SupportHosts[1]=new Item(ItemID.PalmWoodSword);soul.SupportHosts[2]=new Item(ItemID.EnchantedSword);
        for(int i=0;i<2;i++)player.inventory[10+i]=new Item(Weapons[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();prepared=true;Configure(player,0);
    }
    private void Configure(Player player,int index)
    {
        if(configured==index)return;
        foreach(var outgoing in new[]{soul.Hosts[6],soul.SupportHosts[3]})
        {int kind=Array.IndexOf(Weapons,outgoing.type);if(kind>=0)player.inventory[10+kind]=outgoing;}
        soul.Hosts[6]=new Item(ItemID.EnchantedSword);soul.SupportHosts[3]=new Item();
        int weapon=index/2;var item=player.inventory[10+weapon];
        if(item.IsAir||item.type!=Weapons[weapon])throw new Exception("双剑真实物品丢失："+Names[index]);
        player.inventory[10+weapon]=new Item();
        if(index%2==0)soul.Hosts[6]=item;else soul.SupportHosts[3]=item;
        soul.RefreshStats();
        if(soul.Active.Count()!=10||soul.SupportCapacity<4||soul.HostedWood.Count!=4||FlyingBladeFamily.Count(soul)<6)
            throw new Exception("双剑真实十主槽/四支援组合不成立");
        configured=index;
        foreach(int slot in new[]{0,10,11})NetMessage.SendData(MessageID.SyncEquipment,number:player.whoAmI,number2:slot);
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
            var target=Target;
            if(target==null){if(++waiting>7200)throw new Exception("等待真实双端和地面目标超时");return;}
            if(target.GetGlobalNPC<CavernSwordTarget>().Token<=0)return;
            tick=Math.Max(tick,(int)target.ai[0]);Configure(player,CurrentCase);Observe(target);
            if(session.Role=="owner"&&tick<Duration)
                foreach(int offset in new[]{120,330})
                {
                    int launch=tick/600*600+offset;
                    if(tick<launch||lastLaunch>=launch)continue;
                    lastLaunch=launch;if(tick-launch>45)continue;
                    var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=10;hand.AimOverride=target.Center;
                    if(!hand.Launch(soul))throw new Exception("双剑真实手掷失败："+Names[CurrentCase]);
                    cases[CurrentCase].Launches++;
                }
            if(tick-lastReport>=60){lastReport=tick;Write(false,"running");}
            if(tick>=Duration){finished=true;Write(Passed(),"completed");Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();}
        }
        catch(Exception ex){Abort(ex);}
    }
    private void Server()
    {
        var peers=Main.player.Where(p=>p.active&&p.name.StartsWith("CS_",StringComparison.Ordinal)).ToArray();
        bool ready=new[]{"owner","observer"}.All(r=>peers.Any(p=>p.name=="CS_"+r&&p.inventory[0].ModItem is SoulItem s&&s.SoulId==session.SoulId(r)));
        if(!started)
        {
            if(!ready){if(++waiting%60==0)Write(false,"waiting players");return;}
            targetIndex=NPC.NewNPC(new EntitySource_Misc("CavernSwordMultiplayerCheck"),(int)TargetAnchor.X,(int)TargetAnchor.Y,ModContent.NPCType<CavernSwordMultiplayerTarget>());
            if(targetIndex<0||targetIndex>=Main.maxNPCs)throw new Exception("地面测试目标创建失败");
            started=true;
        }
        var target=Main.npc[targetIndex];if(!target.active)throw new Exception("四十万血目标意外消失");
        tick++;target.ai[0]=tick;if(tick%5==0||tick>=Duration)target.netUpdate=true;
        Observe(target);
        if(tick%30==0)Write(false,"running");
        if(tick>=Duration){finished=true;Write(Passed(),"completed");}
    }
    private int ExpectedWeapon(int slot,int index)=>slot>=0&&slot<6?Phases[slot]:slot switch
    {6=>index%2==0?Weapons[index/2]:ItemID.EnchantedSword,7=>ItemID.WoodenSword,8=>ItemID.CopperBroadsword,9=>ItemID.BorealWoodSword,_=>0};
    private bool ValidSource(Projectile p,int index,bool primary)
    {
        var source=p.GetGlobalProjectile<SoulSource>();int expected=ExpectedWeapon(source.HostSlot,index);
        bool valid=p.owner>=0&&p.owner<Main.maxPlayers&&Main.player[p.owner].name=="CS_owner"&&
            source.SoulId==session.SoulId("owner")&&expected>0&&source.SourceWeapon==expected&&source.PrimaryOrdinal==source.HostSlot&&
            SoulPrimaryCombat.IsPrimary(p)==primary;
        if(index%2==0)valid&=source.HostSlot==6&&source.SourceWeapon==Weapons[index/2];
        else valid&=source.SourceWeapon!=Weapons[index/2];
        return valid;
    }
    private SourceSample Sample(Projectile p,bool primary,int target,long token)
    {var s=p.GetGlobalProjectile<SoulSource>();return new(tick,p.owner,p.identity,p.type,s.SourceWeapon,s.HostSlot,s.PrimaryOrdinal,s.SoulId,primary,target,token);}
    private void Observe(NPC target)
    {
        var c=cases[CurrentCase];var state=target.GetGlobalNPC<CavernSwordTarget>();
        if(c.TargetToken==0){c.TargetToken=state.Token;c.TargetSlot=target.whoAmI;}
        if(state.Token<=0||c.TargetToken!=state.Token||c.TargetSlot!=target.whoAmI)c.RootOrRepeatErrors++;
        c.MaximumBoneLeft=Math.Max(c.MaximumBoneLeft,state.BoneLeft);
        // 在生产PostAI后采样；后续引擎重力/击退不属于骨控改动，不能拿不同更新阶段直接作差。
        var sample=(CavernSwordMultiplayerTarget)target.ModNPC;
        if(sample.PostControlLeft>0)
        {
            c.ControlFrames++;
            float baselineY=sample.PreControlY;
            if(Math.Abs(sample.PostControlX)>.001f||Math.Abs(baselineY)<.001f||Math.Abs(sample.PostControlY-baselineY)>.001f)c.ControlVelocityErrors++;
            if(c.VelocitySamples.Count<16)c.VelocitySamples.Add(new{tick,token=state.Token,boneLeft=sample.PostControlLeft,x=sample.PostControlX,y=sample.PostControlY,baselineY});
        }
        else if(Math.Abs(sample.PostControlX-.75f)<.001f&&Math.Abs(sample.PostControlY-sample.PreControlY)<.001f)c.BaselineFrames++;
        if(Main.dedServ)
        {
            var ground=(CavernSwordMultiplayerTarget)target.ModNPC;
            if(ground.PreviousLife>=0&&target.life<ground.PreviousLife)c.ServerLifeLossAllSources+=ground.PreviousLife-target.life;
            ground.PreviousLife=target.life;
        }
        bool bloodActive=false;
        foreach(var p in Main.ActiveProjectiles)
        {
            bool blood=p.ModProjectile is CavernBloodCut;
            bool primary=SoulPrimaryCombat.IsPrimary(p);
            if(!blood&&!primary)continue;
            // 自身case只关心提供剑的主攻；支援case则关心所有合法真实主槽。
            var source=p.GetGlobalProjectile<SoulSource>();
            if(primary&&CurrentCase%2==0&&source.SourceWeapon!=Weapons[CurrentCase/2])continue;
            if(blood&&CurrentCase<2)continue;
            var probe=p.GetGlobalProjectile<CavernSwordMultiplayerProbe>();
            if(blood)bloodActive=true;
            if(!seen.Add(probe))continue;
            if(primary)c.PrimaryObserved++;else c.BloodObserved++;
            long token=blood?(long)BloodToken.GetValue(p.ModProjectile):state.Token;
            if(!ValidSource(p,CurrentCase,primary)||blood&&((int)p.ai[0]!=target.whoAmI||(int)p.ai[1]!=target.netID||token!=state.Token||!p.usesLocalNPCImmunity||p.localNPCHitCooldown!=-1))c.SourceErrors++;
            if(c.Sources.Count<64)c.Sources.Add(Sample(p,primary,blood?(int)p.ai[0]:target.whoAmI,token));
        }
        if(bloodActive)c.BloodActivityFrames++;
    }
    internal static void NpcPacket(NPC npc,bool sending)
    {
        var f=current;if(f==null||!f.Enabled||npc.ModNPC is not CavernSwordMultiplayerTarget)return;
        var c=f.cases[f.CurrentCase];var state=npc.GetGlobalNPC<CavernSwordTarget>();c.NpcPackets++;
        if(state.BoneLeft>0)c.NpcControlPackets++;
        if(state.BoneLeft>0||c.NetworkSamples.Count<12)c.NetworkSamples.Add(new{tick=f.tick,sending,token=state.Token,left=state.BoneLeft,resistance=state.BoneResistanceLeft,npc.netSpam});
    }
    private static void Packet(PacketOriginal original,global::ZenithReborn.ZenithReborn mod,BinaryReader reader,int who)
    {
        var f=current;long position=reader.BaseStream.Position;int identity=-1,index=-1,netId=0;long token=0;
        try
        {if(reader.ReadByte()==14){identity=reader.ReadInt32();index=reader.ReadInt16();netId=reader.ReadInt32();token=reader.ReadInt64();}}
        finally{reader.BaseStream.Position=position;}
        int before=index>=0&&index<Main.maxNPCs?Main.npc[index].GetGlobalNPC<CavernSwordTarget>().BoneLeft:-1;
        float beforeY=index>=0&&index<Main.maxNPCs?Main.npc[index].velocity.Y:0;
        original(mod,reader,who);
        if(f==null||!f.Enabled||Main.netMode!=NetmodeID.Server||identity<0||index<0||index>=Main.maxNPCs)return;
        var target=Main.npc[index];var state=target.GetGlobalNPC<CavernSwordTarget>();
        if(before!=0||state.BoneLeft<=0)return;
        var c=f.cases[f.CurrentCase];var p=Main.projectile.FirstOrDefault(p=>p.active&&p.owner==who&&p.identity==identity&&SoulPrimaryCombat.IsPrimary(p));
        c.AcceptedControlRequests++;
        bool sourceValid=p!=null&&f.ValidSource(p,f.CurrentCase,true);
        if(f.CurrentCase>=2||target.ModNPC is not CavernSwordMultiplayerTarget||state.Token!=token||target.netID!=netId||!sourceValid)c.SourceErrors++;
        c.Controls.Add(new{tick=f.tick,who,identity,index,netId,token,boneLeft=state.BoneLeft,x=target.velocity.X,y=target.velocity.Y,beforeY,sourceValid});
        if(p!=null)c.Sources.Add(f.Sample(p,true,index,token));
    }
    internal static int BirthCase(Projectile p)=>current!=null&&current.Enabled&&p.owner==Main.myPlayer?current.CurrentCase:-1;
    internal static void Hit(Projectile p,NPC target,int damage,CavernSwordMultiplayerProbe probe)
    {
        var f=current;if(f==null||!f.Enabled||f.finished||f.session.Role!="owner"||p.owner!=Main.myPlayer||damage<=0||target.ModNPC is not CavernSwordMultiplayerTarget)return;
        int index=probe.BirthCase>=0?probe.BirthCase:f.CurrentCase;var c=f.cases[index];
        if(p.ModProjectile is CavernBloodCut)
        {
            c.BloodHits++;c.BloodDamage+=damage;probe.BloodHits++;
            if(probe.BloodHits!=1||(int)p.ai[0]!=target.whoAmI||WoodCombat.Root(target).whoAmI!=target.whoAmI||
                (long)BloodToken.GetValue(p.ModProjectile)!=target.GetGlobalNPC<CavernSwordTarget>().Token)c.RootOrRepeatErrors++;
            if(!f.ValidSource(p,index,false))c.SourceErrors++;
        }
        else if(SoulPrimaryCombat.IsPrimary(p)&&f.ValidSource(p,index,true))c.PrimaryHits++;
    }
    private void Capture(GameTime time)
    {
        if(!Enabled||Main.dedServ||Main.gameMenu||!prepared||finished||tick>=Duration)return;
        var c=cases[CurrentCase];if(c.Screenshot.Length>0)return;
        var target=Target;if(target==null)return;
        bool effect=CurrentCase<2?target.GetGlobalNPC<CavernSwordTarget>().BoneLeft>0:Main.projectile.Any(p=>p.active&&p.ModProjectile is CavernBloodCut);
        if(!effect)return;
        try
        {
            string name=session.Role+"-"+c.Name+".png";session.Capture(name);c.Screenshot=name;c.ScreenshotTick=tick;
            c.ScreenshotSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(session.Output,name)))).ToLowerInvariant();
        }
        catch(Exception ex){Abort(ex);}
    }
    private bool Passed()=>tick>=Duration&&Main.player.Count(p=>p.active&&p.name.StartsWith("CS_",StringComparison.Ordinal))>=2&&
        cases.All(c=>c.TargetToken>0&&c.SourceErrors==0&&c.RootOrRepeatErrors==0&&c.PrimaryObserved>0)&&
        cases.Take(2).All(c=>c.ControlFrames>0&&c.BaselineFrames>0&&c.ControlVelocityErrors==0)&&
        cases.Skip(2).All(c=>c.BloodObserved>0&&c.BloodActivityFrames>0)&&
        (Main.dedServ?cases.Take(2).All(c=>c.AcceptedControlRequests>0)&&cases.All(c=>c.ServerLifeLossAllSources>0):
            cases.All(c=>c.Screenshot.Length>0&&c.ScreenshotSha256.Length==64)&&
            (session.Role!="owner"||cases.All(c=>c.Launches>0&&c.PrimaryHits>0)&&cases.Skip(2).All(c=>c.BloodHits>0&&c.BloodDamage>0)));
    private void Abort(Exception ex){finished=true;session.Fail(ex);Write(false,"exception");if(!Main.dedServ)Main.instance.Exit();}
    private void Write(bool passed,string state)
    {
        Directory.CreateDirectory(session.Output);
        var peers=Main.player.Where(p=>p.active).Select(p=>new{p.whoAmI,p.name,heldSoul=(p.HeldItem.ModItem as SoulItem)?.SoulId}).ToArray();
        string json=JsonSerializer.Serialize(new{role=session.Role,passed,state,tick,duration=Duration,netMode=Main.netMode,
            player=Main.myPlayer,worldReady=Main.dedServ?worldReady:!Main.gameMenu,
            cavernSwordSetup=true,actualClients=peers.Count(p=>p.name.StartsWith("CS_",StringComparison.Ordinal)),clients=peers,cases,
            captured=cases.Count(c=>c.Screenshot.Length>0),productionPackageSha256=session.PackageHash,
            ownerSoulId=session.SoulId("owner"),observerSoulId=session.SoulId("observer"),
            damageAttribution="ServerLifeLossAllSources是服务器全部来源生命差；BloodDamage只来自拥有端实际OnHitNPC。",
            naturalGameplayTested=false,fullModMultiplayerTested=false},new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        File.WriteAllText(Path.Combine(session.Output,session.Role+".json"),json);
    }
}

// 让正常NPC调度和生产GlobalNPC.PostAI执行，保留真实可击退、重力与碰撞标志。
public class CavernSwordMultiplayerTarget : ModNPC
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_CAVERN_SWORD_MP")=="1";
    public override string Texture=>"Terraria/Images/NPC_"+NPCID.Zombie;
    internal int PreviousLife=-1;
    internal float PreControlY=.25f;
    internal float PostControlX,PostControlY;
    internal int PostControlLeft;
    public override void SetDefaults()
    {NPC.width=80;NPC.height=96;NPC.lifeMax=1000000;NPC.damage=0;NPC.defense=0;NPC.knockBackResist=1;NPC.noGravity=false;NPC.noTileCollide=false;NPC.aiStyle=-1;}
    public override void OnSpawn(IEntitySource source)
    {if(Main.netMode!=NetmodeID.MultiplayerClient){NPC.life=400000;NPC.netUpdate=true;}}
    public override void AI()
    {
        NPC.Center=CavernSwordMultiplayerCheck.TargetAnchor;NPC.velocity=new Vector2(.75f,.25f);NPC.timeLeft=750;
    }
    public override void PostAI()=>PreControlY=NPC.velocity.Y;
}

// 每个实际弹体生命周期独立记录，不调用任何生产命中或伤害入口。
public class CavernSwordMultiplayerProbe : GlobalProjectile
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_CAVERN_SWORD_MP")=="1";
    public override bool InstancePerEntity=>true;
    internal int BirthCase=-1,BloodHits;
    public override void OnSpawn(Projectile p,IEntitySource source)=>BirthCase=CavernSwordMultiplayerCheck.BirthCase(p);
    public override void OnHitNPC(Projectile p,NPC target,NPC.HitInfo hit,int damageDone)=>CavernSwordMultiplayerCheck.Hit(p,target,damageDone,this);
}

// 后置于生产GlobalNPC，记录控制刚执行完的速度与实际发送/接收状态，不修改NPC。
public class CavernSwordControlProbe : GlobalNPC
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_CAVERN_SWORD_MP")=="1";
    public override void PostAI(NPC npc)
    {
        if(npc.ModNPC is not CavernSwordMultiplayerTarget sample)return;
        sample.PostControlX=npc.velocity.X;sample.PostControlY=npc.velocity.Y;
        sample.PostControlLeft=npc.GetGlobalNPC<CavernSwordTarget>().BoneLeft;
    }
    public override void SendExtraAI(NPC npc,BitWriter bits,BinaryWriter writer)=>CavernSwordMultiplayerCheck.NpcPacket(npc,true);
    public override void ReceiveExtraAI(NPC npc,BitReader bits,BinaryReader reader)=>CavernSwordMultiplayerCheck.NpcPacket(npc,false);
}
