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

    private bool measuringInteractions;
    private readonly List<object> interactionRates = [];
    private readonly Stopwatch interactionWatch = new();
    private int interactionFrames, focusedFrames, changes, lastSlot = -1;
    private object heldDrag, returnEvidence;
    private Vector2 dragAnchor, selectA, selectB;
    private double idleSeconds, idleGameSeconds, interactionClock;
    private static readonly System.Reflection.FieldInfo DragField = typeof(SoulUI).GetField("jiansuDrag", Hidden);
    private static readonly System.Reflection.FieldInfo FocusField = typeof(SoulUI).GetField("jTrackFocus", Hidden);

    // 在真实 Draw 的前后接入模拟输入。保留两帧之间的按住状态，避免物理鼠标松开覆盖模拟拖动。
    private void DriveInteraction()
    {
        if (!measuringInteractions) return;
        var pp = Main.graphics.GraphicsDevice.PresentationParameters;
        void Input(Vector2 at, bool down, bool press) =>
            JiansuArrangementProbe.Input(at, pp.BackBufferWidth, pp.BackBufferHeight, down, press);
        if (!interactionWatch.IsRunning)
        {
            var nodes = JiansuArrangementProbe.Nodes(soul);
            dragAnchor = selectA = nodes[0];
            selectB = nodes[15];
            interactionClock = MotionClock;
            interactionWatch.Start();
        }
        float seconds = (float)interactionWatch.Elapsed.TotalSeconds;
        if (interactionRates.Count == 0)
        {
            if (heldDrag == null) Input(dragAnchor,true,true);
            else DragField.SetValue(null,heldDrag);
            Input(dragAnchor + new Vector2(68 * MathF.Sin(seconds*4), 50 + 15*MathF.Cos(seconds*4)),true,false);
        }
        else
        {
            int id = (int)(seconds / .4f) % 2 == 0 ? 0 : 15;
            if (id == lastSlot) return;
            Vector2 at = id == 0 ? selectA : selectB;
            Input(at,true,true);
            Input(at,false,false);
            if ((int)FocusField.GetValue(null) != id) throw new InvalidOperationException("选星计帧未切到目标星");
            lastSlot = id;
            changes++;
        }
    }

    private bool FinishInteractionFrame()
    {
        if (!interactionWatch.IsRunning) return false;
        bool dragging = interactionRates.Count == 0;
        if (dragging)
        {
            heldDrag = DragField.GetValue(null);
            if (heldDrag?.GetType().GetProperty("Moving").GetValue(heldDrag) is not true)
                throw new InvalidOperationException("计帧期间没有实际拖起剑星");
            DragField.SetValue(null,null);
        }
        interactionFrames++;
        if (Main.instance.IsActive && !Main.gamePaused) focusedFrames++;
        double seconds = interactionWatch.Elapsed.TotalSeconds;
        if (seconds < 10) return false;
        double advanced = MotionClock - interactionClock;
        if (advanced < 9 || focusedFrames < interactionFrames*.95 || !dragging && changes < 20)
            throw new InvalidOperationException($"拖拽={dragging}，活动帧 {focusedFrames}/{interactionFrames}，游戏时间 {advanced}，选星 {changes}");
        interactionRates.Add(new { action = dragging ? "drag" : "selection", seconds, frames=interactionFrames,
            activeFrames=focusedFrames, gameSeconds=advanced, selectionChanges=changes, fps=Math.Round(interactionFrames/seconds,2) });
        interactionWatch.Reset();
        heldDrag = null;
        interactionFrames = focusedFrames = 0;
        return interactionRates.Count == 2;
    }

    private void MeasureAndCaptureMotion()
    {
        var pp = Main.graphics.GraphicsDevice.PresentationParameters;
        if (measuringInteractions)
        {
            if (FinishInteractionFrame()) WriteMotionReport();
            return;
        }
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
        if (gameSeconds<9 || activeFrames<frames*.95)
            throw new InvalidOperationException($"静置时窗口失焦或游戏暂停，活动帧 {activeFrames}/{frames}，游戏时间 {gameSeconds}");
        idleSeconds = elapsedSeconds;
        idleGameSeconds = gameSeconds;
        measuringInteractions = true;
    }

    private void WriteMotionReport()
    {
        var pp = Main.graphics.GraphicsDevice.PresentationParameters;
        double elapsedSeconds = idleSeconds, gameSeconds = idleGameSeconds;
        measuringInteractions = false;
        typeof(SoulUI).GetMethod("ResetJiansuInput", Hidden).Invoke(null,null);
        typeof(SoulUI).GetMethod("ClearJMotion", Hidden).Invoke(null,null);
        var capturedSeries = ReplayMotion();
        string stem = $"B1-{requestedWidth}x{requestedHeight}";
        File.WriteAllText(Path.Combine(output, stem+".json"), JsonSerializer.Serialize(new
        {
            passed = true, actualGpu=true, actualWorld=true, actualProductionUi=true, requestedWidth, requestedHeight,
            actualWidth=pp.BackBufferWidth, actualHeight=pp.BackBufferHeight, uiScale=Main.UIScale,
            frames, activeFrames, elapsedSeconds, gameSeconds, fps=Math.Round(frames/elapsedSeconds,2),
            method="OnPostDraw idle, drag and selection intervals before readback; series sampled separately in game time",
            interactionRates, returnEvidence, series=capturedSeries, testedPackageSha256=Hash(Path.Combine(saveRoot,"Mods","ZenithReborn.tmod"))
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
        void Away() => Move(new(670,2));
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

        Rectangle[] Buttons(string name) => (Rectangle[])typeof(SoulUI).GetProperty(name,Hidden).GetValue(null);
        void Preset(int index) => Tap(Buttons("JiansuPresetButtons")[index].Center.ToVector2());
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
        Preset(1);
        Series("07-北斗飞位",60);
        nodes=JiansuArrangementProbe.Nodes(soul);
        var destination=nodes[1]+new Vector2(9,0);
        Move(nodes[0],true,true,true);
        Series("08-拖起尾迹与让位",30,i=>Move(Vector2.Lerp(nodes[0],destination,i/7f),true,false,true));
        Move(destination,false,false,true);
        Away();
        Series("09-落位回弹",50);
        Preset(0);
        Series("10-同心环飞位",60);
        var filters=Buttons("JiansuLibraryFilters");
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
        Tap(filters[2].Center.ToVector2());
        if ((int)Field("jiansuLibraryFilter") != 2) throw new InvalidOperationException("取回前没有切到已在阵中");
        Click("JReturnButton"); Away();
        int bag = Array.IndexOf(Main.LocalPlayer.inventory,item);
        if (bag < 0 || (int)Field("jiansuLibraryFilter") != 0) throw new InvalidOperationException("取回未显示真实背包行");
        var flight = Field("jFlight");
        var endpoint = (Vector2)flight.GetType().GetProperty("End").GetValue(flight);
        int scroll = (int)Field("jiansuLibraryScroll");
        Vector2 expected = Row(bag,true);
        expected.X = (int)typeof(SoulUI).GetProperty("JLibraryIconX",Hidden).GetValue(null);
        if (scroll != (int)Field("jiansuLibraryScroll") || expected != endpoint ||
            !ReferenceEquals(flight.GetType().GetProperty("Item").GetValue(flight),item))
            throw new InvalidOperationException("取回流星与可见名牌图标中心不吻合");
        returnEvidence = new { bag, scroll, fromFilter=2, finalFilter=0, endX=endpoint.X,endY=endpoint.Y,rowX=expected.X,rowY=expected.Y };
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
        Set("feedbackUntil",0UL);
        Row(13); // 保证暂停位与撤销提示同时可见。
        Away();
        Series("19-换位后两秒与收回",330);
        if (!((string)Field("jHint")).Contains("Ctrl+Z") || (bool)typeof(SoulUI).GetMethod("Available",Hidden).Invoke(null,[soul,13]))
            throw new InvalidOperationException("暂停位或撤销提示不符合预期");
        if (Field("jCompare")!=null) throw new InvalidOperationException("换位对比未收回");
        if (typeof(SoulUI).GetMethod("UndoJiansuLayout",Hidden).Invoke(null,[soul]) is not true ||
            !JiansuArrangementProbe.SameNodes(nodes,JiansuArrangementProbe.Nodes(soul)))
            throw new InvalidOperationException("换位撤销未恢复两个剑位");
        Wait(.5f); Wait(.5f);
        Preset(2);
        Series("20-剑锋成轨",65);
        Preset(0); Wait(.5f); Wait(.5f);
        nodes=JiansuArrangementProbe.Nodes(soul);
        Move(nodes[2],true,true,true);
        Vector2 near=nodes[11]-new Vector2(0,105);
        Move(near,true,false,true);
        Move(near,false,false,true); Away();
        Series("21-同族成轨依次点亮",65);
        Preset(3); Away();
        Series("23-归位与尾迹",60);
        Preset(1);
        Series("24-阵型中断转向",60,i=>{ if(i==2) Preset(2); });
        Click("JMotionButton"); Away();
        if ((bool)Field("jAnimate")) throw new InvalidOperationException("动效开关未关闭");
        Series("22-关闭动效静止对照",100);
        if (Directory.GetFiles(Path.Combine(output,$"{w}x{h}","22-关闭动效静止对照"),"*.png").Select(Hash).Distinct().Count()!=1)
            throw new InvalidOperationException("关闭动效后画面仍变化");
        Click("JMotionButton");
        Preset(0); Wait(.5f); Wait(.5f);
        var named = soul.ItemAt(0);
        named.SetNameOverride("铜短剑铜短剑铜短剑铜短剑铜短剑铜短剑铜短剑");
        Tap(JiansuArrangementProbe.Nodes(soul)[0],true); Away();
        Series("25-二十一字剑名与朱砂印",260);
        named.ClearNameOverride();
        return series.OrderBy(s=>s.ToString(),StringComparer.Ordinal).ToList();
    }
}
