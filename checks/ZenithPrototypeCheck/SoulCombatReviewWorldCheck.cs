using System.Security.Cryptography;
using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using MonoMod.RuntimeDetour;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 正常完成和切换中止都走图形世界的实际更新和战斗提示；准备与瞄准由隔离夹具控制。
public sealed class SoulCombatReviewWorldCheck : ModSystem
{
    private enum Phase { Loading, Ready, Opening, Fighting, Showing, Concurrent, Interrupted, Finished }
    private readonly int[] weapons = [ItemID.IronBroadsword, ItemID.LightsBane];
    private readonly List<WorldSample> samples = [];
    private readonly List<HudPanel> drawnPanels = [];
    private readonly Dictionary<string,HudPanel> hud = [];
    private Phase phase;
    private bool entering, capturedSummary, blockedByMinimap;
    private int acceptedClicks;
    private Hook startButtonHook, hudDrawHook;
    private Player player;
    private SoulItem soul;
    private SoulCombatReview review;
    private NPC target;
    private Vector2 anchor;
    private int index, attacks, clearedOutsideTargets;
    private ulong phaseAt, fightingAt, firstHitAt;
    private string Output => Environment.GetEnvironmentVariable("ZENITH_COMBAT_REVIEW_WORLD") ?? "";
    private bool Enabled => Output.Length>0 && Main.SavePath.Contains("-combat-review",StringComparison.OrdinalIgnoreCase) &&
        Main.SavePath.Contains("soul-flight-world-profile",StringComparison.OrdinalIgnoreCase);

    private sealed record WorldSample(int Weapon,int Attacks,ulong StartedAt,ulong FirstHitAt,ulong FinishedAt,SoulCombatReviewResult Result);
    private sealed record HudPanel(string Title,string Detail,int X,int Y,int Width,int Height,bool Warning)
    {
        public Rectangle Bounds => new(X,Y,Width,Height);
    }
    private delegate bool ActionOriginal<TGlyph>(Rectangle bounds,string label,Color color,bool enabled,TGlyph glyph);
    private delegate void HudOriginal(Rectangle bounds,string title,string detail,bool warning);

    public override void Load()
    {
        if(Main.dedServ)return;
        Main.OnPreDraw+=BeforeDraw;
        Main.OnPostDraw+=AfterDraw;
    }

    public override void Unload()
    {
        Main.OnPreDraw-=BeforeDraw;
        Main.OnPostDraw-=AfterDraw;
        startButtonHook?.Dispose();
        hudDrawHook?.Dispose();
    }

    private void BeforeDraw(GameTime time)
    {
        if(!Enabled || phase==Phase.Finished)return;
        drawnPanels.Clear();
        try
        {
            if(Main.gameMenu)
            {
                if(!entering && Main.menuMode==0)EnterWorld();
                return;
            }
        }
        catch(Exception error){Fail(error);}
    }

    private void EnterWorld()
    {
        entering=true;
        Main.LoadPlayers();Main.LoadWorlds();
        var character=Main.PlayerList.FirstOrDefault(file=>file.Name=="测试" && !file.IsCloudSave);
        var world=Main.WorldList.FirstOrDefault(file=>Path.GetFileNameWithoutExtension(file.Path)=="测试" && !file.IsCloudSave);
        string directory=Path.GetFullPath(Main.SavePath).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        bool InProfile(string path)=>Path.GetFullPath(path).StartsWith(directory,StringComparison.OrdinalIgnoreCase);
        if(character==null || world==null || !InProfile(character.Path) || !InProfile(world.Path))
            throw new InvalidOperationException("没有找到专用隔离角色或世界副本");
        character.SetAsActive();world.SetAsActive();Main.autoSave=false;Main.netMode=NetmodeID.SinglePlayer;
        Main.menuMode=10;WorldGen.playWorld();
    }

    private void AfterDraw(GameTime time)
    {
        if(!Enabled || phase==Phase.Finished)return;
        try
        {
            if(phase==Phase.Fighting && index==0 && Main.GameUpdateCount-fightingAt>=5)
                CaptureHud("waiting", "实战记录 · 等待首击");
            if(phase==Phase.Fighting && index==1 && firstHitAt>0 &&
                Main.GameUpdateCount-firstHitAt>=SoulCombatReview.DurationFrames/2)
                CaptureHud("battle", "实战记录 · 记录中");
            if(phase==Phase.Ready && index==1)
                CaptureHud("completed", "实战记录 · 已完成");
            if(phase==Phase.Showing && !capturedSummary && Main.GameUpdateCount-phaseAt>=25)
            {
                if(drawnPanels.Count>0)throw new InvalidOperationException("魂域面板打开时不应显示战斗提示");
                MultiplayerFixtureSession.CaptureBackBuffer(Path.Combine(Output,"combat-review-summary.png"));
                capturedSummary=true;
            }
            if(phase==Phase.Concurrent && !hud.ContainsKey("concurrent"))CaptureConcurrent();
            if(phase==Phase.Interrupted && CaptureHud("interrupted", "实战记录 · 已结束"))WriteReport();
        }
        catch(Exception error){Fail(error);}
    }

    private bool CaptureHud(string image, string title)
    {
        if(hud.ContainsKey(image))return false;
        var panel=drawnPanels.FirstOrDefault(item=>item.Title==title);
        if(panel==null)return false;
        if(panel.X<0 || panel.Y<0 || panel.Bounds.Right>Main.screenWidth || panel.Bounds.Bottom>Main.screenHeight)
            throw new InvalidOperationException("战斗提示超出屏幕："+title);
        hud.Add(image,panel);
        MultiplayerFixtureSession.CaptureBackBuffer(Path.Combine(Output,$"combat-review-{image}.png"));
        return true;
    }

    private void CaptureConcurrent()
    {
        var trial=drawnPanels.FirstOrDefault(panel=>panel.Title.StartsWith("生存试炼",StringComparison.Ordinal));
        var current=drawnPanels.FirstOrDefault(panel=>panel.Title=="实战记录 · 等待首击");
        if(trial==null || current==null)return;
        if(Main.mapStyle!=1 || Main.miniMapWidth==0)throw new InvalidOperationException("同屏试炼场景未绘制原版小地图");
        var map=new Rectangle(Main.miniMapX,Main.miniMapY,Main.miniMapWidth,Main.miniMapHeight);
        blockedByMinimap=trial.Bounds.Intersects(map) || current.Bounds.Intersects(map);
        if(trial.Bounds.Bottom>=current.Bounds.Top || blockedByMinimap)
            throw new InvalidOperationException($"战斗提示覆盖彼此或小地图：试炼{trial.Bounds}；记录{current.Bounds}；地图{map}");
        hud.Add("survival",trial);
        CaptureHud("concurrent",current.Title);
    }

    private void WriteReport()
    {
        var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")))).ToLowerInvariant();
        // 世界更新尾部可能晚一帧才观察到结算，采样边界由隔离检查精确断言。
        bool passed=acceptedClicks==3 && samples.Count==2 && samples.All(sample=>sample.Attacks>0 && sample.Result.PrimaryDamage>0 &&
            sample.FinishedAt-sample.FirstHitAt is >=SoulCombatReview.DurationFrames and <=SoulCombatReview.DurationFrames+1 &&
            sample.Result.HitSeconds is >0 and <=SoulCombatReview.DurationSeconds &&
            sample.Result.TargetTypes.SequenceEqual([(int)NPCID.Zombie]) && sample.Result.Lines.All(line=>line.Slot==0 && line.Weapon==sample.Weapon)) &&
            samples[1].Result.DerivedDamage>0 && review.Recent(soul).Select(result=>result.Build[0].Weapon).SequenceEqual(weapons.Reverse()) &&
            hud.Count==6 && !blockedByMinimap && hud["waiting"].Detail.Contains("45 秒") && hud["battle"].Detail.Contains("10 秒") &&
            hud["interrupted"].Warning && hud["interrupted"].Detail.Contains("切换");
        File.WriteAllText(Path.Combine(Output,"world.json"),JsonSerializer.Serialize(new {passed,testedPackageSha256=hash,
            actualRenderedWorld=true,simulatedStartClicks=acceptedClicks,scriptedAttacks=true,naturalGameplay=false,
            viewport=new{width=Main.screenWidth,height=Main.screenHeight},loadedMods=ModLoader.Mods.Select(mod=>mod.Name).ToArray(),
            blockedByMinimap,clearedOutsideTargets,hud,samples},new JsonSerializerOptions{WriteIndented=true}));
        phase=Phase.Finished;Environment.ExitCode=passed?0:1;Main.instance.Exit();
    }

    public override void PreUpdateProjectiles()
    {
        if(!Enabled || phase!=Phase.Fighting)return;
        // 固定目标对照只保留夹具僵尸，隔离自然刷新的敌人以免影响两场同类对照。
        foreach(var npc in Main.npc)
        {
            if(!npc.active || npc.friendly || ReferenceEquals(npc,target))continue;
            npc.active=false;
            clearedOutsideTargets++;
        }
    }

    public override void PostUpdateEverything()
    {
        if(!Enabled || Main.gameMenu || phase==Phase.Finished)return;
        try
        {
            if(phase==Phase.Loading)PrepareWorld();
            ulong now=Main.GameUpdateCount;
            player.Center=anchor;player.velocity=Vector2.Zero;player.immune=true;player.immuneTime=60;
            target.Center=anchor+new Vector2(180,0);target.velocity=Vector2.Zero;
            if(phase==Phase.Ready && now-phaseAt>=40)OpenRecording();
            else if(phase==Phase.Opening && review.IsRunning(soul))
            {phase=index<weapons.Length?Phase.Fighting:Phase.Concurrent;fightingAt=phaseAt=now;}
            else if(phase==Phase.Opening && now-phaseAt>240)
                throw new InvalidOperationException("实战记录的开始按钮未接收隔离模拟点击");
            else if(phase==Phase.Fighting)Fight(now);
            else if(phase==Phase.Showing && capturedSummary)StartConcurrentTrial();
            else if(phase==Phase.Concurrent && hud.ContainsKey("concurrent"))
            {phase=Phase.Interrupted;phaseAt=now;player.selectedItem=1;}
            else if(phase is (Phase.Concurrent or Phase.Interrupted) && now-phaseAt>240)
                throw new InvalidOperationException("未能在真实界面层捕获同屏试炼或中止提示");
        }
        catch(Exception error){Fail(error);}
    }

    private void PrepareWorld()
    {
        var button=typeof(SoulUI).GetMethod("InfoAction",BindingFlags.Static|BindingFlags.NonPublic);
        var click=GetType().GetMethod(nameof(ClickStart),BindingFlags.Instance|BindingFlags.NonPublic);
        startButtonHook=new Hook(button,click.MakeGenericMethod(button.GetParameters()[4].ParameterType),this);
        hudDrawHook=new Hook(typeof(SoulBattleHud).GetMethod("DrawPanel",BindingFlags.Static|BindingFlags.NonPublic),
            GetType().GetMethod(nameof(ReadHud),BindingFlags.Instance|BindingFlags.NonPublic),this);
        Main.dayTime=true;Main.time=27000;Main.hideUI=false;Main.mapStyle=0;Main.UIScale=1;
        player=Main.LocalPlayer;anchor=player.Center-new Vector2(0,224);
        soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Kills=SoulProgress.Eye|SoulProgress.Evil|SoulProgress.Skeleton;soul.Cores=3;soul.Seals=SoulCurses.All;
        player.inventory[0]=soul.Item;player.selectedItem=0;
        review=player.GetModPlayer<SoulCombatReview>();
        int slot=NPC.NewNPC(new EntitySource_Misc("CombatReviewWorldCheck"),(int)anchor.X+180,(int)anchor.Y,NPCID.Zombie);
        if(slot>=Main.maxNPCs)throw new InvalidOperationException("未能创建隔离场景的真实敌人");
        target=Main.npc[slot];target.life=target.lifeMax=100000;target.noGravity=true;target.noTileCollide=true;target.knockBackResist=0;
        phase=Phase.Ready;phaseAt=Main.GameUpdateCount;
    }

    private void ReadHud(HudOriginal original,Rectangle bounds,string title,string detail,bool warning)
    {
        original(bounds,title,detail,warning);
        drawnPanels.Add(new(title,detail,bounds.X,bounds.Y,bounds.Width,bounds.Height,warning));
    }

    private void StartConcurrentTrial()
    {
        soul.AwakeningMemory=true;
        Main.mapEnabled=true;Main.mapStyle=1;Main.MapScale=1;
        if(!player.GetModPlayer<SoulSurvivalTrial>().Begin(soul))throw new InvalidOperationException("无法启动同屏生存试炼");
        phase=Phase.Opening;phaseAt=Main.GameUpdateCount;
    }

    private bool ClickStart<TGlyph>(ActionOriginal<TGlyph> original,Rectangle bounds,string label,Color color,bool enabled,TGlyph glyph)
    {
        if(phase!=Phase.Opening || !enabled || label!="开始记录并返回战斗" || acceptedClicks!=index)
            return original(bounds,label,color,enabled,glyph);
        var mouse=(Main.mouseX,Main.mouseY,Main.mouseLeft,Main.mouseLeftRelease);
        try
        {
            // 背景输入屏蔽已经结束，在实际按钮读取鼠标的这一帧注入点击。
            (Main.mouseX,Main.mouseY,Main.mouseLeft,Main.mouseLeftRelease)=(bounds.Center.X,bounds.Center.Y,true,true);
            bool clicked=original(bounds,label,color,enabled,glyph);
            if(clicked)acceptedClicks++;
            return clicked;
        }
        finally{(Main.mouseX,Main.mouseY,Main.mouseLeft,Main.mouseLeftRelease)=mouse;}
    }

    private void OpenRecording()
    {
        soul.Hosts[0]=new Item(weapons[index]);soul.RefreshStats();
        target.life=target.lifeMax;target.defense=0;
        attacks=0;firstHitAt=0;
        SoulUI.DomainMode=true;SoulUI.Open(soul);SoulUI.SelectPage(SoulUIPages.CombatReview);
        phase=Phase.Opening;phaseAt=Main.GameUpdateCount;
    }

    private void Fight(ulong now)
    {
        if(!review.IsRunning(soul))
        {
            var result=review.Recent(soul).FirstOrDefault();
            if(firstHitAt==0 || result==null || result.Build[0].Weapon!=weapons[index])
                throw new InvalidOperationException("实战记录未按预期完成："+review.Status(soul));
            samples.Add(new(weapons[index],attacks,fightingAt,firstHitAt,now,result));
            foreach(var projectile in Main.projectile.Where(p=>p.active && p.owner==player.whoAmI).ToArray())projectile.Kill();
            index++;
            phaseAt=now;
            if(index<weapons.Length){phase=Phase.Ready;return;}
            SoulUI.Open(soul);SoulUI.SelectPage(SoulUIPages.CombatReview);phase=Phase.Showing;
            return;
        }
        if(firstHitAt==0 && review.Status(soul).StartsWith("记录中",StringComparison.Ordinal))firstHitAt=now;
        if(firstHitAt==0 && now-fightingAt>180)throw new InvalidOperationException("生产弹体没有命中隔离目标");
        if((now-fightingAt)%60!=0)return;
        Vector2 adjustment=target.Center-Main.MouseWorld;
        Main.mouseX+=(int)MathF.Round(adjustment.X);Main.mouseY+=(int)MathF.Round(adjustment.Y);
        int slot=soul.EmitBlade(player,soul.Hosts[0],0,1);
        if(slot>=0 && slot<Main.maxProjectiles)attacks++;
    }

    private void Fail(Exception error)
    {
        phase=Phase.Finished;
        File.WriteAllText(Path.Combine(Output,"error.txt"),error.ToString());
        Environment.ExitCode=1;Main.instance.Exit();
    }
}
