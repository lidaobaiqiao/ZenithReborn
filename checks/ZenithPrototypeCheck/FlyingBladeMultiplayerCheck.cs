using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 三进程联机夹具：使用真实专用服务器和两个图形客户端；只在专属隔离目录启用。
// 所有世界/人物均来自旧隔离档，自动操作不作为自然游玩或玩家手感证据。
public class FlyingBladeMultiplayerCheck : ModSystem
{
    private string Role=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_ROLE")??"";
    private string Output=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_OUTPUT")??"";
    private bool Enabled=>Role.Length>0&&Output.Length>0&&Main.SavePath.Contains("flying-mp-",StringComparison.OrdinalIgnoreCase);
    private bool entering,prepared,finished,serverWorld;
    private int tick,waitingTicks,target=-1,hits,bursts,remoteImpacts,captured,lastCapture;
    private SoulItem soul;
    private Vector2 Anchor=>new(Main.spawnTileX*16,Main.spawnTileY*16-160);
    public override void Load(){if(!Main.dedServ){Main.OnPreDraw+=Enter;Main.OnPostDraw+=Capture;}}
    public override void Unload(){Main.OnPreDraw-=Enter;Main.OnPostDraw-=Capture;}
    private void Capture(GameTime time)
    {
        if(!Enabled||Role=="server"||Main.gameMenu||captured>=3||tick-lastCapture<90||
            !Main.projectile.Any(p=>p.active&&p.ModProjectile is FlyingBladeMarkBurst))return;
        var device=Main.graphics.GraphicsDevice;var size=device.PresentationParameters;
        var pixels=new Color[size.BackBufferWidth*size.BackBufferHeight];device.GetBackBufferData(pixels);
        using var texture=new Texture2D(device,size.BackBufferWidth,size.BackBufferHeight);texture.SetData(pixels);
        using var png=File.Create(Path.Combine(Output,$"{Role}-combat-{captured++}.png"));
        texture.SaveAsPng(png,texture.Width,texture.Height);lastCapture=tick;
    }
    public override void OnWorldLoad(){serverWorld=true;if(Enabled&&Main.dedServ){Netplay.UseUPNP=false;Netplay.SaveOnServerExit=false;}}
    public override void OnWorldUnload()=>serverWorld=false;
    private void Enter(GameTime time)
    {
        if(!Enabled||Role=="server"||entering||!Main.gameMenu||Main.menuMode!=0)return;
        entering=true;Directory.CreateDirectory(Output);
        try
        {
            Main.LoadPlayers();var file=Main.PlayerList.FirstOrDefault();
            if(file==null)throw new Exception("隔离玩家文件不存在");
            file.SetAsActive();Main.ActivePlayerFileData.Player.name="FB_"+Role;Main.autoSave=false;
            Netplay.ListenPort=7795;Netplay.SetRemoteIP("127.0.0.1");
            Main.netMode=NetmodeID.MultiplayerClient;Main.menuMode=14;Netplay.StartTcpClient();
            File.WriteAllText(Path.Combine(Output,Role+"-entry.txt"),"已由引擎请求TCP连接\n");
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(Output,Role+"-failure.txt"),ex.ToString());Main.instance.Exit();}
    }
    public override void PostUpdateEverything()
    {
        if(!Enabled||finished||(Main.dedServ?!serverWorld:Main.gameMenu))return;
        try
        {
            if(Role=="server"){tick++;Server();return;}
            Player player=Main.LocalPlayer;
            // 隔离截图关闭小地图与界面遮挡，使目标、刀刃和爆发能在画面中直接核对。
            Main.hideUI=true;Main.mapStyle=0;Main.mapFullscreen=false;Main.playerInventory=false;
            player.Center=Anchor;player.velocity=Vector2.Zero;player.immune=true;player.immuneTime=60;player.statLife=player.statLifeMax2;
            // 图形客户端加载耗时不同；双方真正入场后才开始十五秒战斗计时。
            if(tick==0&&Main.player.Count(p=>p.active&&p.name.StartsWith("FB_"))<2)
            {
                waitingTicks++;if(waitingTicks%60==0)Write(false,"waiting peer");
                if(waitingTicks>=7200){finished=true;Write(false,"peer timeout");Main.instance.Exit();}
                return;
            }
            tick++;
            if(!prepared)
            {
                prepared=true;soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
                soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;
                for(int i=0;i<10;i++)soul.Hosts[i]=new Item(FlyingBladeFamily.Weapons[i]);
                player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
                NetMessage.SendData(MessageID.SyncEquipment,number:Main.myPlayer,number2:0);
                NetMessage.SendData(MessageID.PlayerControls,number:Main.myPlayer);
            }
            NPC npc=Main.npc.FirstOrDefault(n=>n.active&&n.ModNPC is FlyingBladeTestTarget);
            if(Role=="owner"&&npc!=null&&tick>150&&tick%45==0&&tick<750)
            {
                var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=5;hand.AimOverride=npc.Center;hand.Launch(soul);
            }
            foreach(Projectile projectile in Main.ActiveProjectiles)
            {
                if(projectile.ModProjectile is FlyingBladeMarkBurst)bursts++;
                if(projectile.ModProjectile is FlyingBladeShot blade)
                {
                    if(blade.DebugState.Contains("phase=Rotate"))hits++;
                    if(Role=="observer"&&blade.ImpactSerial>0)remoteImpacts++;
                }
            }
            if(tick%60==0)Write(false,"running");
            if(tick>=900)
            {
                finished=true;Write(hits>0&&bursts>0&&captured>0&&(Role!="observer"||remoteImpacts>0),"completed");
                Netplay.Disconnect=true;Main.autoSave=false;Main.instance.Exit();
            }
        }
        catch(Exception ex)
        {
            finished=true;Directory.CreateDirectory(Output);File.WriteAllText(Path.Combine(Output,Role+"-failure.txt"),ex.ToString());
            if(!Main.dedServ)Main.instance.Exit();
        }
    }
    private void Server()
    {
        var players=Main.player.Where(p=>p.active&&p.name.StartsWith("FB_")).ToArray();
        if(players.Length<2){if(tick%60==0)Write(false,"waiting players="+players.Length);return;}
        if(target<0)
        {
            target=NPC.NewNPC(new Terraria.DataStructures.EntitySource_Misc("FlyingMultiplayerCheck"),(int)Anchor.X+150,(int)Anchor.Y,ModContent.NPCType<FlyingBladeTestTarget>());
        }
        NPC npc=Main.npc[target];npc.Center=Anchor+new Vector2(150,0);npc.velocity=Vector2.Zero;
        npc.noGravity=true;npc.noTileCollide=true;npc.knockBackResist=0;
        if(tick%30==0){npc.netUpdate=true;Write(npc.life<1000000,"running life="+npc.life);}
    }
    private void Write(bool passed,string state)
    {
        Directory.CreateDirectory(Output);
        string report=JsonSerializer.Serialize(new {
            role=Role,passed,state,tick,netMode=Main.netMode,player=Main.myPlayer,hits,bursts,remoteImpacts,captured,
            worldReady=Main.dedServ?serverWorld:!Main.gameMenu,connectedPlayers=Main.player.Count(p=>p.active),
            targets=Main.npc.Where(n=>n.active&&n.ModNPC is FlyingBladeTestTarget).Select(n=>new {n.life,valid=HardOrePlayer.ValidTarget(n),layers=n.GetGlobalNPC<FlyingBladeMarks>().Ledger.Display(Main.GameUpdateCount).Layers}).ToArray(),
            sources=Main.player.Where(p=>p.active).Select(p=>new {p.name,souls=p.inventory.Select(i=>i.ModItem).OfType<SoulItem>().Select(s=>new{s.SoulId,s.Attached,count=FlyingBladeFamily.Count(s)}).ToArray()}).ToArray(),
            blades=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).Take(5).Select(p=>new{p.owner,p.identity,p.damage,id=((FlyingBladeShot)p.ModProjectile).SoulId,tier=((FlyingBladeShot)p.ModProjectile).MarkTier}).ToArray(),
            productionPackageSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")))).ToLowerInvariant(),
            naturalGameplayTested=false
        },new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(Path.Combine(Output,Role+".json"),report);
        File.AppendAllText(Path.Combine(Output,Role+"-timeline.jsonl"),report.Replace("\r","").Replace("\n","")+"\n");
    }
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
