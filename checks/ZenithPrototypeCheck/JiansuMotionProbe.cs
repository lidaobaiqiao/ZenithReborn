using System.Collections;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria.GameInput;
using Terraria;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 先独立统计正常世界图层，计时结束后才读回纹理。等间隔回放只推进剑宿的游戏时间。
public sealed partial class JiansuWorldRenderCheck
{
    private bool TestMotion => Environment.GetEnvironmentVariable("ZENITH_JIANSU_MOTION") == "1";
    private readonly Stopwatch idleWatch = new();
    private int frames, activeFrames;
    private double clockStart;
    private static double MotionClock
    {
        get => (double)typeof(SoulUI).GetField("jClock",Hidden).GetValue(null);
        set => typeof(SoulUI).GetField("jClock",Hidden).SetValue(null,value);
    }

    private void MeasureAndCaptureMotion()
    {
        var pp = Main.graphics.GraphicsDevice.PresentationParameters;
        if (!idleWatch.IsRunning)
        {
            if (requestedWidth == 1920 && (pp.BackBufferWidth != 1920 || pp.BackBufferHeight != 1080))
                throw new InvalidOperationException($"帧率要求真实 1920×1080，当前 {pp.BackBufferWidth}×{pp.BackBufferHeight}");
            clockStart = MotionClock;
            idleWatch.Start();
            return;
        }
        frames++;
        if (Main.instance.IsActive && !Main.gamePaused) activeFrames++;
        if (idleWatch.Elapsed.TotalSeconds < 10) return;
        idleWatch.Stop();
        double elapsedSeconds = idleWatch.Elapsed.TotalSeconds;
        double gameSeconds = MotionClock-clockStart;
        if (requestedWidth==1920 && (gameSeconds<9 || activeFrames<frames*.95))
            throw new InvalidOperationException($"静置时窗口失焦或游戏暂停，活动帧 {activeFrames}/{frames}，游戏时间 {gameSeconds}");
        var series = ReplayMotion();
        string stem = $"B1-{requestedWidth}x{requestedHeight}";
        File.WriteAllText(Path.Combine(output, stem+".json"), JsonSerializer.Serialize(new
        {
            passed = true, actualGpu=true, actualWorld=true, actualProductionUi=true, requestedWidth, requestedHeight,
            actualWidth=pp.BackBufferWidth, actualHeight=pp.BackBufferHeight, uiScale=Main.UIScale,
            frames, activeFrames, elapsedSeconds, gameSeconds, fps=Math.Round(frames/elapsedSeconds,2),
            method="OnPostDraw idle interval before any frame readback; series sampled separately in game time",
            series, testedPackageSha256=Hash(Path.Combine(saveRoot,"Mods","ZenithReborn.tmod"))
        },new JsonSerializerOptions {WriteIndented=true}));
        finished=true;
        Main.instance.Exit();
    }

    private List<object> ReplayMotion()
    {
        var series = new List<object>();
        int w=requestedWidth,h=requestedHeight;
        var device=Main.graphics.GraphicsDevice;
        object Field(string name) => typeof(SoulUI).GetField(name,Hidden).GetValue(null);
        void Set(string name,object value) => typeof(SoulUI).GetField(name,Hidden).SetValue(null,value);
        Rectangle Button(string name) => (Rectangle)typeof(SoulUI).GetProperty(name,Hidden).GetValue(null);
        void Move(Vector2 point,bool held=false,bool press=false,bool sky=false) =>
            JiansuArrangementProbe.Input(point,w,h,held,press,sky);
        void Tap(Vector2 p,bool sky=false) { Move(p,true,true,sky); Move(p,false,false,sky); }
        void Click(string name) => Tap(Button(name).Center.ToVector2());
        void Away() => Move(new(650,48));
        void Render(string path=null) => CaptureAtRequestedSize(device,path);
        void Wait(float seconds) { MotionClock+=seconds; Render(); }
        void Series(string key,int ms,Action<int> input=null)
        {
            string dir=Path.Combine(output,$"{w}x{h}",key);
            Directory.CreateDirectory(dir);
            var hashes=new List<string>();
            double start=MotionClock;
            for (int i=0;i<8;i++)
            {
                MotionClock=start+i*ms/1000d;
                input?.Invoke(i);
                string path=Path.Combine(dir,$"{key}-{i:00}-{i*ms:00000}ms.png");
                Render(path);
                hashes.Add(Hash(path));
            }
            series.Add(new { key,intervalMs=ms,frames=hashes.Count,distinct=hashes.Distinct().Count(),hashes });
        }
        Vector2 Row(int id,bool bag=false)
        {
            object stars=typeof(SoulUI).GetMethod("JiansuSlots",Hidden).Invoke(null,[soul,false]);
            object Prop(object x,string key) => x.GetType().GetProperty(key).GetValue(x);
            for (int pass=0;pass<2;pass++)
            {
                var shelf=typeof(SoulUI).GetMethod("ReadJiansuLibrary",Hidden).Invoke(null,[stars,Main.LocalPlayer]);
                foreach (object row in (IEnumerable)Prop(shelf,"Rows"))
                {
                    object entry=Prop(row,"Entry");
                    if (bag ? (int)Prop(entry,"BackpackSlot")!=id :
                        Prop(entry,"Slot") is not { } slot || (int)Prop(slot,"Id")!=id) continue;
                    var box=(Rectangle)Prop(row,"Bounds");
                    var list=Button("JiansuLibraryList");
                    if (list.Contains(box)) return box.Center.ToVector2();
                    Set("jiansuLibraryScroll",Math.Clamp((int)Prop(shelf,"Scroll")+box.Center.Y-list.Center.Y,0,(int)Prop(shelf,"Limit")));
                    break;
                }
            }
            throw new InvalidOperationException($"未找到名牌 {id}，背包 {bag}");
        }

        // 窄窗口的虚拟画布很高，补足真实背包行，让首行确实滚出可见区。
        if (w == 640)
            for (int i=12;i<38;i++) Main.LocalPlayer.inventory[i]=new Item(Terraria.ID.ItemID.WoodenSword);
        Away();
        Render();
        var nodes=JiansuArrangementProbe.Nodes(soul);
        Series("01-静夜星野呼吸宿环墨气",1000);
        Move(Row(0));
        Series("02-剑库悬停星芒涟漪成轨",55);
        Away(); Wait(.3f);
        int wheel=PlayerInput.ScrollWheelDelta;
        try { PlayerInput.ScrollWheelDelta=-3600; Move(new(167,400)); }
        finally { PlayerInput.ScrollWheelDelta=wheel; }
        int bottom=(int)Field("jiansuLibraryScroll");
        Move(nodes[0],sky:true);
        Series("03-天幕反向定位与滚动",50);
        if (bottom <= 0 || (int)Field("jiansuLibraryScroll")>=bottom) throw new InvalidOperationException("天幕未将名牌滚入视野");
        Tap(nodes[15],true); Away();
        Series("04-金丝引线标题读数分节",150);
        Tap(nodes[0],true); Away();
        Series("05-改选退场与星云换色",170);
        Move(nodes[2],sky:true);
        Series("06-固定与临时焦点",55);
        if ((int)Field("jTrackFocus")!=0 || (int)Field("jLastHover")!=2)
            throw new InvalidOperationException("固定焦点被悬停覆盖");
        Away();
        Tap(new(450,97));
        Series("07-北斗飞位",60);
        nodes=JiansuArrangementProbe.Nodes(soul);
        var destination=nodes[1]+new Vector2(9,0);
        Move(nodes[0],true,true,true);
        Series("08-拖起尾迹与让位",30,i=>Move(Vector2.Lerp(nodes[0],destination,i/7f),true,false,true));
        Move(destination,false,false,true);
        Away();
        Series("09-落位回弹",50);
        Tap(new(396,97));
        Series("10-同心环飞位",60);
        var filters=(Rectangle[])Field("JiansuLibraryFilters");
        Click("JHostModeButton"); Tap(filters[1].Center.ToVector2());
        Vector2 origin=Row(4,true), end=new(1150,780);
        var item=Main.LocalPlayer.inventory[4];
        Move(origin,true,true);
        Move(end,true,false,true); Render();
        Move(end,false,false,true);
        if (!ReferenceEquals(item,soul.ItemAt(12))) throw new InvalidOperationException("寄宿未落位");
        Away();
        Series("11-寄宿流星",110);
        Series("12-落点双环与迸开",70);
        Series("13-寄宿后引线与详情",145);
        Click("JReturnButton"); Away();
        if (!soul.ItemAt(12).IsAir) throw new InvalidOperationException("取回失败");
        Series("14-取回剑库与行亮起",85);
        Tap(filters[1].Center.ToVector2());
        origin=Row(1,true);
        var incoming=Main.LocalPlayer.inventory[1];
        nodes=JiansuArrangementProbe.Nodes(soul);
        Move(origin,true,true);
        Move(nodes[0],true,false,true);
        Render();
        Move(nodes[0],false,false,true); Away();
        if (!ReferenceEquals(incoming,soul.ItemAt(0))) throw new InvalidOperationException("交换失败");
        Series("15-交换并排对比与收回",340);
        Tap(filters[0].Center.ToVector2());
        if (Main.ActiveWorldFileData?.Name!="测试" || SoulDifficulty.Instance.Applied || SoulDifficulty.Legendary)
            throw new InvalidOperationException("仅在隔离普通世界演示恢复");
        Click("JDifficultyButton"); Click("JArrangeModeButton"); Away();
        if (!soul.LegendaryOn) throw new InvalidOperationException("传奇位未激活");
        Series("16-恢复与新星亮起",80);
        Click("JDifficultyButton"); Click("JArrangeModeButton"); Away();
        if (soul.LegendaryOn) throw new InvalidOperationException("传奇位未暂停");
        Series("17-暂停压暗",35);
        Click("JArrangeModeButton");
        nodes=JiansuArrangementProbe.Nodes(soul);
        var keys=Main.keyState;
        try
        {
            Main.keyState=new KeyboardState(Keys.LeftShift);
            Move(nodes[0],true,true,true);
            Move(nodes[2],true,false,true);
            Series("18-排布换位预览",55);
            Move(nodes[2],false,false,true); Away();
        }
        finally { Main.keyState=keys; }
        var swapped=JiansuArrangementProbe.Nodes(soul);
        if (Vector2.Distance(swapped[0],nodes[2])>1 || Vector2.Distance(swapped[2],nodes[0])>1)
            throw new InvalidOperationException("换位未同时提交");
        Series("19-换位后两秒与收回",330);
        if (Field("jCompare")!=null) throw new InvalidOperationException("换位对比未收回");
        if (typeof(SoulUI).GetMethod("UndoJiansuLayout",Hidden).Invoke(null,[soul]) is not true ||
            !JiansuArrangementProbe.SameNodes(nodes,JiansuArrangementProbe.Nodes(soul)))
            throw new InvalidOperationException("换位撤销未恢复两个剑位");
        Wait(.5f); Wait(.5f);
        Tap(new(512,97));
        Series("20-剑锋成轨",65);
        Tap(new(396,97)); Wait(.5f); Wait(.5f);
        nodes=JiansuArrangementProbe.Nodes(soul);
        Move(nodes[2],true,true,true);
        Vector2 near=nodes[11]-new Vector2(0,105);
        Move(near,true,false,true);
        Move(near,false,false,true); Away();
        Series("21-同族成轨依次点亮",65);
        Tap(new(566,97)); Away();
        Series("23-归位与尾迹",60);
        Tap(new(450,97));
        Series("24-阵型中断转向",60,i=>{ if(i==2) Tap(new(512,97)); });
        Click("JMotionButton"); Away();
        if ((bool)Field("jAnimate")) throw new InvalidOperationException("动效开关未关闭");
        Series("22-关闭动效静止对照",100);
        if (Directory.GetFiles(Path.Combine(output,$"{w}x{h}","22-关闭动效静止对照"),"*.png").Select(Hash).Distinct().Count()!=1)
            throw new InvalidOperationException("关闭动效后画面仍变化");
        Click("JMotionButton");
        return series.OrderBy(s=>s.ToString(),StringComparer.Ordinal).ToList();
    }
}
