using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SwingCheck
{
    internal static bool Recording, NormalizeTraits;
    internal static int Tick;
    internal static List<(int tick,int remaining,int duration,int host,int damage)> Trace=[];
    private static (Player,SoulItem) Setup(int count)
    {
        foreach(var p in Main.projectile)p.active=false;
        Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;
        var player=new Player{whoAmI=0,active=true,direction=1,position=new(1000,1000)};
        Main.player[0]=player;player.ResetEffects();
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Kills=SoulProgress.All;soul.Cores=63;
        // 独行解除态为4把、走PostItemCheck均匀分布，不再与原版每挥3把重合。
        // 本套检查验证的是原生时钟契约，统一固定到削弱档（3把），让发射经过原版ItemCheck发射点。
        soul.LegacyReleased&=~(1<<(int)SoulCurse.Solitude);
        soul.Seals|=SoulCurses.Destroyer;
        for(int i=0;i<count;i++)soul.Hosts[i]=new Item(SoulProgress.ZenithWeapons[i]);
        soul.RefreshStats();player.inventory[0]=soul.Item;
        return(player,soul);
    }

    private static List<(int tick,int remaining,int duration,int host,int damage)> Trial(bool soulMode,float speed,int prefix,int count=10)
    {
        var (player,soul)=Setup(count);
        if(!soulMode)player.inventory[0]=new Item(ItemID.Zenith);
        if(prefix!=0)player.inventory[0].Prefix(prefix);
        player.GetAttackSpeed(DamageClass.Melee)=speed;
        player.controlUseItem=true;player.releaseUseItem=true;
        Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);
        Main.mouseX=1240;Main.mouseY=1040;Main.screenPosition=Vector2.Zero;
        Main.screenWidth=1920;Main.screenHeight=1080;
        Trace=[];Recording=NormalizeTraits=true;
        try{for(Tick=0;Tick<150;Tick++)player.ItemCheck();}
        finally{Recording=NormalizeTraits=false;}
        return Trace.ToList();
    }

    // 真运行时验证：关掉归一化，让 SoulItem.UseSpeedMultiplier 的倍率真正进入原版 ItemCheck。
    // 用单剑配置，SoulPlayer.Cycle(1) 不会推高 Flow，保证两次试验只有 Flow 这一个变量不同。
    internal static (int AnimationMax, int Shots) HookTrial(int kills, float flow)
    {
        var (player, soul) = Setup(1);
        soul.Kills = kills; soul.RefreshStats();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(SoulPlayer).GetField("Flow", flags).SetValue(player.GetModPlayer<SoulPlayer>(), flow);
        return (RecordRealClock(player), Trace.Count);
    }

    internal static object TrackTrial(bool near, out int animation, out int[] ticks, out (int Host, int Damage)[] attacks)
    {
        var (player, soul) = Setup(2);
        soul.Hosts[0] = new Item(ItemID.CopperShortsword);
        soul.Hosts[1] = new Item(ItemID.SilverShortsword);
        JiansuTrackCheck.Place(soul, 0, new(500, 300));
        JiansuTrackCheck.Place(soul, 1, new(near ? 680 : 1050, 300));
        soul.RefreshStats();
        float speed = soul.UseSpeedMultiplier(player);
        animation = RecordRealClock(player);
        ticks = Trace.Select(shot => shot.tick).ToArray();
        attacks = Trace.Select(shot => (shot.host, shot.damage)).ToArray();
        return new { animation, speed, ticks, attacks = Trace.Select(shot => new { shot.host, shot.damage }).ToArray() };
    }

    private static int RecordRealClock(Player player)
    {
        player.GetAttackSpeed(DamageClass.Melee) = 1f;
        player.controlUseItem = player.releaseUseItem = true;
        Main.GameViewMatrix ??= new Terraria.Graphics.SpriteViewMatrix(null);
        Main.mouseX = 1240; Main.mouseY = 1040; Main.screenPosition = Vector2.Zero;
        Main.screenWidth = 1920; Main.screenHeight = 1080;
        Trace = []; Recording = true; NormalizeTraits = false;
        int max = 0;
        try
        {
            for (Tick = 0; Tick < 150; Tick++)
            {
                player.ItemCheck();
                if (max == 0 && player.itemAnimation > 0) max = player.itemAnimationMax;
            }
        }
        finally { Recording = false; }
        return max;
    }

    internal static void Run(Action<bool,string> check)
    {
        var reports=new List<object>();
        foreach(float speed in new[]{1f,1.5f,100f})foreach(int prefix in new[]{0,(int)PrefixID.Legendary})
        {
            var native=Trial(false,speed,prefix);var soul=Trial(true,speed,prefix);
            check(native.Count>0 && native.Select(x=>(x.tick,x.remaining,x.duration)).SequenceEqual(soul.Select(x=>(x.tick,x.remaining,x.duration))),
                "Actual native ItemCheck shot ticks and animation timers match Zenith under equal prefix and speed modifiers");
            check(soul.Select(x=>x.host).SequenceEqual(Enumerable.Range(0,soul.Count).Select(i=>SoulProgress.ZenithWeapons[i%10])),
                "Native firing clock preserves independent host rotation and crosses the ten-host boundary");
            check(soul.GroupBy(x=>x.tick).All(g=>g.Count()==1),"A vanilla firing opportunity emits one actual blade, never a batch");
            if(speed==1 && prefix==0)
                check(soul.Take(6).Select(x=>x.tick).SequenceEqual(new[]{0,10,20,30,40,50}),
                    "Unmodified Zenith releases at 0/10/20 and reuses at frame 30");
            reports.Add(new{speed,prefix,native=native.Select(x=>new{x.tick,x.remaining,x.duration}),soul=soul.Select(x=>new{x.tick,x.remaining,x.duration,x.host})});
        }
        foreach(int count in new[]{1,2,3,5})
        {
            var trace=Trial(true,1,0,count);
            check(trace.Take(Math.Min(3,count)).Select(x=>x.host).Distinct().Count()==Math.Min(3,count),"Sparse loadout does not repeat its hosts within a gesture");
            check(trace.Take(6).Select(x=>x.host).SequenceEqual(Enumerable.Range(0,Math.Min(6,trace.Count)).Select(i=>SoulProgress.ZenithWeapons[i%count])),
                "Spare nodes remain empty and next animation resumes host rotation");
            if(count<3)check(!trace.Any(x=>x.tick%30>=count*10),"Missing hosts leave native shot opportunities empty");
        }
        foreach(string reason in new[]{"switch","death","loadout","unattached","edit"})
        {
            var (player,soul)=Setup(10);player.itemAnimationMax=player.itemAnimation=30;soul.UseAnimation(player);
            if(reason=="switch")player.inventory[0]=new Item(ItemID.IronBroadsword);
            if(reason=="death")player.dead=true;
            if(reason=="loadout")soul.Hosts[0].TurnToAir();
            if(reason=="unattached")soul.Attached=false;
            if(reason=="edit")SoulUI.Toggle(soul);
            player.GetModPlayer<SoulSwingPlayer>().FireHost();
            check(!Main.projectile.Any(p=>p.active && p.ModProjectile is SoulBlade),"Firing is cancelled on "+reason);
            if(reason=="edit")SoulUI.Toggle(soul);
        }
        foreach(bool server in new[]{false,true})
        {
            var (player,soul)=Setup(10);Main.myPlayer=1;Main.netMode=server?NetmodeID.Server:NetmodeID.SinglePlayer;
            player.itemAnimation=player.itemAnimationMax=30;soul.UseAnimation(player);player.GetModPlayer<SoulSwingPlayer>().FireHost();
            check(!Main.projectile.Any(p=>p.active && p.ModProjectile is SoulBlade),"Only the owning client creates blades");
        }
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var (p2,s2)=Setup(10);s2.Item.Prefix(PrefixID.Legendary);int useTime=s2.Item.useTime,animation=s2.Item.useAnimation;
        s2.RefreshStats();check(s2.Item.useTime==useTime && s2.Item.useAnimation==animation,"Inventory refresh preserves prefix timing");
        int[] themed=WoodTypes.Types.Concat(SoulProgress.ZenithWeapons).Concat(HardOreTypes.Types).Distinct().ToArray();
        check(themed.Select(SoulVisuals.Tint).Distinct().Count()==themed.Length,"Existing per-sword palette is retained");
        // 真实时钟同时验证起步压速、机械进度单调恢复，以及三组齐后Flow才加速。
        int mechanical=SoulProgress.Destroyer|SoulProgress.Retinazer|SoulProgress.Spazmatism|SoulProgress.Prime;
        var startClock=HookTrial(0,0f);
        var startFlowClock=HookTrial(0,1f);
        var oneMechClock=HookTrial(SoulProgress.Destroyer,0f);
        var twoMechClock=HookTrial(SoulProgress.Destroyer|SoulProgress.Retinazer|SoulProgress.Spazmatism,0f);
        var releasedClock=HookTrial(mechanical,0f);
        var fullFlowClock=HookTrial(mechanical,1f);
        check(new[]{startClock.AnimationMax,oneMechClock.AnimationMax,twoMechClock.AnimationMax,releasedClock.AnimationMax,fullFlowClock.AnimationMax}.All(x=>x>0),
            "Every monotonic cadence trial started a real item animation");
        check(startClock.AnimationMax>oneMechClock.AnimationMax&&oneMechClock.AnimationMax>twoMechClock.AnimationMax&&
            twoMechClock.AnimationMax>releasedClock.AnimationMax&&releasedClock.AnimationMax>fullFlowClock.AnimationMax,
            "Real ItemCheck animation time shortens monotonically from the slow start through mechanical recovery and full flow");
        check(startClock.AnimationMax==startFlowClock.AnimationMax,
            "Flow neither speeds nor slows the native clock before all three mechanical groups are recorded");
        string report=Environment.GetEnvironmentVariable("ZENITH_CHECK_REPORT");
        System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(report),"native-cadence.json"),JsonSerializer.Serialize(reports,new JsonSerializerOptions{WriteIndented=true}));
        foreach(var p in Main.projectile)p.active=false;
    }
}

public class NativeCadenceProbe : GlobalProjectile
{
    public override void OnSpawn(Projectile projectile,IEntitySource source)
    {
        if(!SwingCheck.Recording || projectile.owner!=0 || projectile.type!=ProjectileID.FinalFractal && projectile.ModProjectile is not SoulBlade)return;
        var p=Main.player[0];SwingCheck.Trace.Add((SwingCheck.Tick,p.itemAnimation,p.itemAnimationMax,(int)projectile.ai[0],projectile.damage));
    }
}

public class NativeCadenceTraits : GlobalItem
{
    // 对照试验专用：把剑魂自身保留的机械/木质/支援攻速修正归一化掉，只比原版时钟。
    // NormalizeTraits 为 false 时返回 1，让真实倍率进入 ItemCheck（见 HookTrial）。
    public override float UseSpeedMultiplier(Item item,Player player)=>SwingCheck.NormalizeTraits && item.ModItem is SoulItem soul?1/soul.UseSpeedMultiplier(player):1;
}
