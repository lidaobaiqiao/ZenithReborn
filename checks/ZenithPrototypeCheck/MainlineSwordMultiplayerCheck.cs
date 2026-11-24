using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 真实专服和双客户端：场景只移动物品、发起手掷、旁听弹体与命中，不代替生产代码发射或结算。
public class MainlineSwordMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private bool Enabled=>Environment.GetEnvironmentVariable("ZENITH_MAINLINE_SWORD_MP")=="1"&&session.Enabled;
    private bool entering,prepared,finished,worldReady,started;
    private int tick,waiting,configured=-1,lastLaunch=-1,lastReport=-60,previousLife=-1;
    private SoulItem soul;
    private static MainlineSwordMultiplayerCheck current;
    private const int CaseFrames=600,Duration=CaseFrames*9;
    private static readonly int[] Weapons=[ItemID.NightsEdge,ItemID.TrueNightsEdge,ItemID.TrueExcalibur,ItemID.TerraBlade];
    private static readonly int[] Phases=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade];
    private static readonly string[] Names=["dusk-own","dusk-support","night-own","night-support","day-own","day-support","terra-own","terra-support","terra-confluence"];
    // 同时覆盖护身弧近处与剑气远处，避免仅凭远处靶判定短弧没有伤害。
    private static readonly Vector2[] Positions=[new(150,0),new(215,0),new(180,-65),new(180,65),new(260,-95),new(260,95),new(290,0),new(65,-45),new(65,20)];
    private readonly int[] targets=Enumerable.Repeat(-1,9).ToArray();
    private readonly Case[] cases=Names.Select(name=>new Case{Name=name}).ToArray();
    private readonly HashSet<MainlineSwordPayload> seen=[];
    private Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    private int CurrentCase=>Math.Clamp(tick,0,Duration-1)/CaseFrames;
    private sealed class Case
    {
        public string Name{get;set;}="";
        public int Launches{get;set;}
        public int PrimaryHits{get;set;}
        public int DerivedHits{get;set;}
        public int SourceErrors{get;set;}
        public long DerivedDamage{get;set;}
        public long ServerLifeLossAllSources{get;set;}
        public Dictionary<string,int> Roles{get;set;}=[];
        public List<object> Sources{get;set;}=[];
        public string Screenshot{get;set;}="";
        public string ScreenshotSha256{get;set;}="";
        public int ScreenshotTick{get;set;}
    }
    private static MainlineSwordRole[] Expected(int index)=>index switch{
        0 or 1=>[MainlineSwordRole.DuskArc],
        2 or 3=>[MainlineSwordRole.NightArc,MainlineSwordRole.NightSpin],
        4 or 5=>[MainlineSwordRole.DayArc,MainlineSwordRole.DayVisual],
        6 or 7=>[MainlineSwordRole.TerraCore],
        _=>[MainlineSwordRole.TerraCore,MainlineSwordRole.TerraEcho]};
    public override void Load()
    {if(!Enabled)return;current=this;if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}}
    public override void Unload(){Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;if(current==this)current=null;}
    public override void OnWorldLoad(){if(!Enabled)return;worldReady=true;if(Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}}
    public override void OnWorldUnload()=>worldReady=false;
    private void Enter(GameTime time)
    {
        if(!Enabled||Main.dedServ||finished)return;
        try
        {
            if(prepared&&Main.gameMenu)throw new Exception("主线剑场景完成前断开连接："+Main.statusText);
            if(entering||!Main.gameMenu||Main.menuMode!=0)return;
            entering=true;session.Connect("MS_");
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
        for(int i=0;i<Weapons.Length;i++)player.inventory[10+i]=new Item(Weapons[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();prepared=true;Configure(player,0);
    }
    private void Configure(Player player,int index)
    {
        if(configured==index)return;
        foreach(var outgoing in new[]{soul.Hosts[6],soul.SupportHosts[3]})
        {int old=Array.IndexOf(Weapons,outgoing.type);if(old>=0)player.inventory[10+old]=outgoing;}
        soul.Hosts[6]=new Item(ItemID.EnchantedSword);soul.SupportHosts[3]=new Item();
        int weapon=index==8?3:index/2;
        var item=player.inventory[10+weapon];
        if(item.IsAir||item.type!=Weapons[weapon])throw new Exception("阶段物品丢失："+Names[index]);
        player.inventory[10+weapon]=new Item();
        if(index%2==0)soul.Hosts[6]=item;else soul.SupportHosts[3]=item;
        if(index==8)
        {
            // 两把真剑从隔离背包移入不同真实主槽，不复制原物品；保持四木及至少四把飞刃。
            if(player.inventory[11].type!=Weapons[1]||player.inventory[12].type!=Weapons[2])throw new Exception("合流材料缺失");
            soul.Hosts[5]=player.inventory[11];soul.Hosts[8]=player.inventory[12];player.inventory[11]=new Item();player.inventory[12]=new Item();
        }
        soul.RefreshStats();
        // 合流阶段用真断钢替换唯一铜剑，失去矿族的一格支援；该阶段不使用第四支援槽。
        if(soul.Active.Count()!=10||soul.SupportCapacity<(index==8?3:4)||soul.HostedWood.Count!=4||FlyingBladeFamily.Count(soul)<4||
            index==8&&!MainlineSwordRules.HasConfluence(soul))throw new Exception($"主线剑场景构筑条件不成立：{Names[index]} active={soul.Active.Count()} support={soul.SupportCapacity} wood={soul.HostedWood.Count} flying={FlyingBladeFamily.Count(soul)} confluence={MainlineSwordRules.HasConfluence(soul)}");
        configured=index;
        foreach(int slot in new[]{0,10,11,12,13})NetMessage.SendData(MessageID.SyncEquipment,number:player.whoAmI,number2:slot);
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
            if(clock==null){if(++waiting>7200)throw new Exception("等待目标超时");return;}
            tick=Math.Max(tick,(int)clock.ai[0]);Configure(player,CurrentCase);Observe();
            if(session.Role=="owner"&&tick<Duration)
                foreach(int offset in new[]{120,240,360,480})
                {
                    int launch=tick/CaseFrames*CaseFrames+offset;
                    if(tick<launch||lastLaunch>=launch)continue;
                    lastLaunch=launch;if(tick-launch>45)continue;
                    var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=10;hand.AimOverride=Anchor+Positions[0];
                    if(!hand.Launch(soul))throw new Exception("真实手掷失败："+Names[CurrentCase]);
                    cases[CurrentCase].Launches++;
                }
            if(tick-lastReport>=60){lastReport=tick;Write(false,"running");}
            if(tick>=Duration){finished=true;Write(Passed(),"completed");Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();}
        }
        catch(Exception ex){Abort(ex);}
    }
    private void Server()
    {
        var peers=Main.player.Where(p=>p.active&&p.name.StartsWith("MS_",StringComparison.Ordinal)).ToArray();
        bool ready=new[]{"owner","observer"}.All(r=>peers.Any(p=>p.name=="MS_"+r&&p.inventory[0].ModItem is SoulItem s&&s.SoulId==session.SoulId(r)));
        if(!started)
        {
            if(!ready){if(++waiting%60==0)Write(false,"waiting players");return;}
            for(int i=0;i<targets.Length;i++)targets[i]=NPC.NewNPC(new EntitySource_Misc("MainlineSwordMultiplayerCheck"),
                (int)(Anchor.X+Positions[i].X),(int)(Anchor.Y+Positions[i].Y),ModContent.NPCType<FlyingBladeTestTarget>());
            if(targets.Any(i=>i<0||i>=Main.maxNPCs))throw new Exception("服务器目标创建失败");started=true;
        }
        tick++;
        for(int i=0;i<targets.Length;i++)
        {
            var npc=Main.npc[targets[i]];if(!npc.active)throw new Exception("测试目标意外消失");
            npc.Center=Anchor+Positions[i];npc.velocity=Vector2.Zero;npc.ai[0]=tick;if(tick%5==0||tick>=Duration)npc.netUpdate=true;
        }
        int life=targets.Sum(i=>Main.npc[i].life);
        if(previousLife>=0&&life<previousLife)cases[CurrentCase].ServerLifeLossAllSources+=previousLife-life;
        previousLife=life;Observe();
        if(tick%30==0)Write(false,"running");
        if(tick>=Duration){finished=true;Write(Passed(),"completed");}
    }
    private bool Valid(Projectile p,int index,MainlineSwordPayload payload)
    {
        var s=p.GetGlobalProjectile<SoulSource>();bool support=index<8&&index%2==1;
        bool valid=p.owner>=0&&p.owner<Main.maxPlayers&&Main.player[p.owner].name=="MS_owner"&&s.SoulId==session.SoulId("owner")&&
            s.HostSlot>=0&&s.HostSlot<10&&s.PrimaryOrdinal==s.HostSlot&&payload.Support==support&&payload.Basis>0&&
            p.type==MainlineSwordRules.NativeType(payload.Role)&&!SoulPrimaryCombat.IsPrimary(p)&&
            p.usesLocalNPCImmunity&&p.localNPCHitCooldown==-1&&!p.usesOwnerMeleeHitCD&&!p.usesIDStaticNPCImmunity;
        if(!support)valid&=s.HostSlot==6&&s.SourceWeapon==Weapons[index==8?3:index/2];
        else valid&=s.SourceWeapon!=Weapons[index/2];
        if(payload.Role==MainlineSwordRole.DayVisual)valid&=!p.friendly&&p.damage==0;
        if(payload.Role==MainlineSwordRole.TerraEcho)valid&=!payload.Confluence.Enabled;
        return valid;
    }
    private void Observe()
    {
        // 等待阶段转换传播；旧弹体不当作新阶段结果，实际发射从第120帧开始。
        if(tick%CaseFrames<60)return;
        int index=CurrentCase;var c=cases[index];
        foreach(var p in Main.ActiveProjectiles)
        {
            if(!MainlineSwordRules.UsesNativeType(p.type))continue;
            var payload=p.GetGlobalProjectile<MainlineSwordPayload>();
            if(!Expected(index).Contains(payload.Role)||payload.Support!=(index<8&&index%2==1))continue;
            var source=p.GetGlobalProjectile<SoulSource>();
            if(p.owner<0||p.owner>=Main.maxPlayers||Main.player[p.owner].name!="MS_owner"||source.SoulId!=session.SoulId("owner"))continue;
            if(!seen.Add(payload))continue;
            string role=payload.Role.ToString();c.Roles[role]=c.Roles.GetValueOrDefault(role)+1;
            if(!Valid(p,index,payload))c.SourceErrors++;
            if(c.Sources.Count<128)c.Sources.Add(new{tick,p.owner,p.identity,p.type,role,payload.Support,payload.Basis,p.CritChance,
                source.SoulId,source.SourceWeapon,source.HostSlot,source.PrimaryOrdinal,damage=p.damage,
                payload.Confluence.Enabled,payload.Confluence.Age,payload.Confluence.Spent});
        }
    }
    internal static int BirthCase(Projectile p)=>current!=null&&current.Enabled&&p.owner==Main.myPlayer?current.CurrentCase:-1;
    internal static void Hit(Projectile p,NPC target,int damage,int birthCase)
    {
        var f=current;if(f==null||!f.Enabled||f.finished||f.session.Role!="owner"||p.owner!=Main.myPlayer||damage<=0||target.ModNPC is not FlyingBladeTestTarget)return;
        int index=birthCase>=0&&birthCase<f.cases.Length?birthCase:f.CurrentCase;var c=f.cases[index];
        if(SoulPrimaryCombat.IsPrimary(p)){c.PrimaryHits++;return;}
        if(!MainlineSwordRules.UsesNativeType(p.type))return;
        var payload=p.GetGlobalProjectile<MainlineSwordPayload>();if(!Expected(index).Contains(payload.Role))return;
        c.DerivedHits++;c.DerivedDamage+=damage;if(!f.Valid(p,index,payload))c.SourceErrors++;
    }
    private void Capture(GameTime time)
    {
        if(!Enabled||Main.dedServ||Main.gameMenu||!prepared||finished||tick>=Duration)return;
        var c=cases[CurrentCase];if(c.Screenshot.Length>0)return;
        if(!Main.projectile.Any(p=>p.active&&MainlineSwordRules.UsesNativeType(p.type)&&Expected(CurrentCase).Contains(p.GetGlobalProjectile<MainlineSwordPayload>().Role)))return;
        try
        {
            string name=session.Role+"-"+c.Name+".png";session.Capture(name);c.Screenshot=name;c.ScreenshotTick=tick;
            c.ScreenshotSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(session.Output,name)))).ToLowerInvariant();
        }
        catch(Exception ex){Abort(ex);}
    }
    private bool Passed()=>tick>=Duration&&Main.player.Count(p=>p.active&&p.name.StartsWith("MS_",StringComparison.Ordinal))>=2&&
        cases.Select((c,i)=>c.SourceErrors==0&&Expected(i).All(r=>c.Roles.GetValueOrDefault(r.ToString())>0)).All(ok=>ok)&&
        (Main.dedServ?cases.All(c=>c.ServerLifeLossAllSources>0):cases.All(c=>c.Screenshot.Length>0&&c.ScreenshotSha256.Length==64)&&
            (session.Role!="owner"||cases.All(c=>c.Launches>0&&c.PrimaryHits>0&&c.DerivedHits>0&&c.DerivedDamage>0)));
    private void Abort(Exception ex){finished=true;session.Fail(ex);Write(false,"exception");if(!Main.dedServ)Main.instance.Exit();}
    private void Write(bool passed,string state)
    {
        Directory.CreateDirectory(session.Output);
        var peers=Main.player.Where(p=>p.active).Select(p=>new{p.whoAmI,p.name,heldSoul=(p.HeldItem.ModItem as SoulItem)?.SoulId}).ToArray();
        var data=new{role=session.Role,passed,state,tick,duration=Duration,netMode=Main.netMode,player=Main.myPlayer,
            actualClients=peers.Count(p=>p.name.StartsWith("MS_",StringComparison.Ordinal)),clients=peers,cases,
            productionPackageSha256=session.PackageHash,ownerSoulId=session.SoulId("owner"),
            attribution="服务器生命差含全部伤害；衍生命中与伤害只由拥有端实际OnHitNPC记录。",
            naturalGameplayTested=false,fullModMultiplayerTested=false};
        File.WriteAllText(Path.Combine(session.Output,session.Role+".json"),JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase}));
    }
}

// 只记录拥有端真实弹体所属出生阶段和OnHitNPC，不生成弹体、不主动调用伤害。
public class MainlineSwordMultiplayerProbe : GlobalProjectile
{
    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_MAINLINE_SWORD_MP")=="1";
    public override bool InstancePerEntity=>true;
    private int birthCase=-1;
    public override void OnSpawn(Projectile p,IEntitySource source)=>birthCase=MainlineSwordMultiplayerCheck.BirthCase(p);
    public override void OnHitNPC(Projectile p,NPC target,NPC.HitInfo hit,int damageDone)=>MainlineSwordMultiplayerCheck.Hit(p,target,damageDone,birthCase);
}
