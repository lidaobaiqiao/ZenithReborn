using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace ZenithReborn;

// 天幕只绘制布局、装饰和来源于可见剑位的星轨，不执行战斗或交互规则。
public partial class SoulUI
{
    private static int jTrackFocus = -1;
    private const string JMansions = "角亢氐房心尾箕斗牛女虚危室壁奎娄胃昴毕觜参井鬼柳星张翼轸";
    private static readonly Color JStarlight = new(233, 226, 208);
    private static readonly (Vector2 Position, float Opacity, bool Flare)[] JStars = CreateJiansuStars();

    // 设计天幕中点投影到画布后的位置。宽屏左右留白不同，宿环和阵型行都要以它为心；
    // 旧三栏和紧凑布局下它与原来的左右中点数值相同。
    private static Vector2 JSkyCenter =>
        (jView.Project(new Vector2(SoulJiansuPlacement.SkyLeft, SoulJiansuPlacement.SkyTop)) +
         jView.Project(new Vector2(SoulJiansuPlacement.SkyRight, SoulJiansuPlacement.SkyBottom))) * .5f;

    // 每一宿当前落在哪一档半径偏移（先留在环上，再向内退，最后才向外）。剑星转过来要避让时短促过渡，不在几档之间硬跳。
    private static readonly int[] JMansionOffsets = [-22, -60, -92, 14];
    private static readonly float[] jMansionFrom = new float[JMansions.Length], jMansionTo = new float[JMansions.Length],
        jMansionAt = new float[JMansions.Length];
    private static float JMansionOffset(int i) =>
        jMansionFrom[i] + (jMansionTo[i] - jMansionFrom[i]) * (jAnimate ? JOut(JElapsed(jMansionAt[i], .16f)) : 1);

    // 每一宿此刻的明暗。四档都被挡住时没有落脚点：留在原档淡出，等有解了再淡回来，不在被挡的那一档上硬显示。
    // jMansionLightAt 初值 -1 表示还没定过明暗，第一次出现时直接亮，不播淡入。
    private static readonly bool[] jMansionLight = new bool[JMansions.Length];
    private static readonly float[] jMansionLightFrom = new float[JMansions.Length],
        jMansionLightAt = Enumerable.Repeat(-1f, JMansions.Length).ToArray();
    private static float JMansionLight(int i) =>
        jMansionLightFrom[i] + ((jMansionLight[i] ? 1 : 0) - jMansionLightFrom[i]) * (jAnimate ? JOut(JElapsed(jMansionLightAt[i], .16f)) : 1);

    private static (Vector2, float, bool)[] CreateJiansuStars()
    {
        var random = new Random(11);
        var stars = new (Vector2, float, bool)[386];
        for (int i = 0; i < stars.Length; i++)
            stars[i] = (new(random.Next(12, SoulJiansuPlacement.Width - 12), random.Next(JTop + 12, SoulJiansuPlacement.SkyBottom - 12)),
                .12f + .48f * random.NextSingle(), random.NextSingle() > .965f);
        return stars;
    }

    private static JiansuLink[] jSkyFrameLinks = [];

    private static void DrawJiansuBackdrop(JiansuSlot[] slots, JiansuLink[] tracks)
    {
        bool wide = SoulJiansuPlacement.WideSky;
        DrawJiansuSkyLayers(slots, tracks, wide);
        DrawJiansuMansions(slots);
        DrawSkyVignette(wide);
    }

    // 书页和剑阵使用同一片星野：共享实时星云、星点、粒子与降级绘制，不画剑阵的刻度、星位与连线。
    private static void DrawJiansuBookSky(SoulItem soul)
    {
        DrawJiansuSkyLayers(JiansuSlots(soul), [], true);
        DrawSkyVignette(true);
    }

    private static void DrawJiansuSkyLayers(JiansuSlot[] slots, JiansuLink[] tracks, bool wide)
    {
        jSkyFrameLinks = tracks ?? [];
        if (TryDrawDynamicSky(slots, wide)) return;
        jSkyRoute = "static";
        DrawStaticSky(slots, wide);
    }

    private static void DrawStaticSky(JiansuSlot[] slots, bool wide)
    {
        jSkyTexture ??= MakeJiansuBackdrop(Main.graphics.GraphicsDevice);
        float drift = MathF.Sin(JNow * MathHelper.TwoPi / 26) * JAmbient;
        Vector2 parallax = jAnimate && jPointer.X>=0
            ? Vector2.Clamp(jPointer.ToVector2()/new Vector2(JWidth,JHeight)*2-Vector2.One,-Vector2.One,Vector2.One)
            : Vector2.Zero;
        float density = JUnit(slots.Length/28f);
        bool edgeToEdge = JObserving || wide;
        int top = edgeToEdge ? 0 : JTop, bottom = edgeToEdge ? JHeight : JBottom;
        var area = new Rectangle((int)(5*drift-parallax.X*2)-10,top-6-(int)(parallax.Y*2),JWidth+20,bottom-top+12);
        Main.spriteBatch.Draw(jSkyTexture,area,Color.White*(1-.19f*density));
        if (jCloud.A > 0 && !JObserving)
            JBox(0, top, JWidth, bottom - top, jCloud * .022f);
        for (int i=0; i<JStars.Length; i++)
        {
            var star = JStars[i];
            Vector2 p = new(star.Position.X * JWidth / 1920, top + (star.Position.Y-JTop)*(bottom-top)/976);
            p -= parallax*(star.Flare ? 5 : 3);
            float wave = JWave(i,4,9);
            Color tint = (i%4==0 ? JStarlight : new Color(173,204,240)) *
                (star.Opacity * (1+wave*.38f)*(1-density*.23f));
            if (star.Flare)
            {
                JHalo(p,14,tint*.52f);
                JLine(p.X-4,p.Y,p.X+4,p.Y,tint*.8f,.85f);
                JLine(p.X,p.Y-5,p.X,p.Y+5,tint*.8f,.85f);
                JSolid(p,1.4f,tint);
            }
            else JSolid(p,.72f+i%3*.21f,tint);
        }
    }

    private static void DrawJiansuMansions(JiansuSlot[] slots)
    {
        float radiusScale = Math.Min((JRight - JLeft - 80) / 872f, (JBottom - JTop) / 976f);
        // 这一帧实际画出来的阵型行和星象入口。寄宿模式下两者都换成「空位」按钮，没画出来就不必给它们让路。
        // 避让循环二十多宿 × 四档，矩形每帧只在这里取一次。
        Rectangle[] presets = jiansuHosting ? [] : JiansuPresetButtons;
        Rectangle legend = jiansuHosting ? default : JLegendButton;
        Rectangle legendOpen = !jiansuHosting && JHover(legend) ? JLegendBounds : default;
        for (int i = 0; i < JMansions.Length; i++)
        {
            Vector2 unit = JDirection(-MathHelper.PiOver2 + MathHelper.TwoPi * (i / (float)JMansions.Length + (jAnimate ? JNow : jFrozenRing) / 300));
            float radius = 436*radiusScale;
            bool cardinal = i%7==0;
            JLine(JCenter+unit*(radius-(cardinal ? 14 : 6)),JCenter+unit*radius,JGold*.42f);
            if (cardinal) JDiamond(JCenter+unit*(radius+5),3,JPale*.75f);
            Vector2 tangent = new(-unit.Y,unit.X);
            JLine(JCenter+unit*radius-tangent*16,JCenter+unit*radius+tangent*16,JGold*.18f);
            // 先留在环上，再向内退。向外只会在内侧都被挡住时尝试，并避开顶部操作。
            int found = -1;
            foreach (int offset in JMansionOffsets)
                if (!JMansionBlocked(JCenter + unit * (radius + offset), slots, presets, legend, legendOpen)) { found = offset; break; }
            bool shown = found >= 0;
            if (shown && jMansionTo[i] != found)
            {
                // 换到另一档时从当前进度接着走，第一次显示直接落位。宿名不再整字硬跳。
                bool first = jMansionAt[i] == 0;
                jMansionFrom[i] = first ? found : JMansionOffset(i);
                jMansionTo[i] = found;
                jMansionAt[i] = first ? JNow - 1 : JNow;
            }
            if (jMansionLight[i] != shown)
            {
                bool fresh = jMansionLightAt[i] < 0;
                jMansionLightFrom[i] = fresh ? (shown ? 1 : 0) : JMansionLight(i);
                jMansionLightAt[i] = JNow;
                jMansionLight[i] = shown;
            }
            float light = JMansionLight(i);
            if (light <= .01f) continue;
            Vector2 mark = JCenter + unit * (radius + JMansionOffset(i));
            JText(jKai, JMansions[i].ToString(), mark.X, mark.Y, JCompact ? 13 : JAux, JGold * (.88f * light), .5f);
        }
    }

    // 这一宿落在 mark 处会不会压到东西。阵型行和星象入口的矩形由调用方按这一帧的实际布局传进来，
    // 这里不再自己取：原来每读一次都要重新量字、建数组。
    private static bool JMansionBlocked(Vector2 mark, JiansuSlot[] slots, Rectangle[] presets, Rectangle legend, Rectangle legendOpen)
    {
        foreach (var slot in slots)
        {
            Vector2 delta = mark - jView.Project(slot.Position);
            if (Math.Abs(delta.X) > 48 || delta.Y < -38 || delta.Y > 55) continue;
            return true;
        }
        // 观星只画星空和剑星，页签、按钮、剑珠和剑籍都没有画出，不再为它们留空。
        if (JObserving) return false;
        float size = JCompact ? 13 : JAux;
        var glyph = new Rectangle((int)(mark.X - size), (int)(mark.Y - size * .85f), (int)(size * 2), (int)(size * 1.7f));
        bool Hit(Rectangle area) => area.Width > 0 && glyph.Intersects(area);
        if (Hit(jBookmarkRect)) return true;
        // 拖动期间剑籍不画，宿名不必再给它的位置让路；取消拖动后照旧。
        if (jCodex != null && JIdle && Hit(JCodexVeil)) return true;
        if (Hit(new Rectangle(8, 6, 220, 56))) return true;
        for (int i = 0; i < JTabNames.Length; i++)
            if (Hit(JTabBounds(i))) return true;
        if (Hit(JMoreButton) || Hit(JGearButton) || Hit(JArrangeModeButton) || Hit(JHostModeButton) || Hit(JCloseButton))
            return true;
        if (jMoreOpen || jGearOpen)
            for (int i = 0; i < 4; i++)
                if (Hit(JMenuRow(i))) return true;
        // 宽屏阵型行的命中框就是文字和选中线所在的位置，图例贴着星象入口展开，三处读同一份矩形。
        foreach (var button in presets)
            if (Hit(button)) return true;
        if (Hit(legend) || Hit(legendOpen)) return true;
        // 帮助浮层展开时宿名也让开。
        if (jHelpOpen && Hit(JHelpPanel)) return true;
        return false;
    }

    // 宽屏图例：贴着星象入口正下方展开，不盖住阵型选项。
    private static Rectangle JLegendBounds => new(JLegendButton.X, JLegendButton.Bottom, 124, 24 * 6 + 14);

    private static void DrawSkyVignette(bool wide)
    {
        if (JObserving) return;
        if (wide)
        {
            for (int i = 0; i < 16; i++)
                JBox(i * 5, 0, 5, JHeight, JNight * (.42f * (1 - i / 16f)));
            return;
        }
        for (int i=0; i<32; i++)
        {
            float alpha = .55f*(1-JMove(i/31f));
            JBox(JLeft-64+i*4,JTop,4,JBottom-JTop,JNight*alpha);
            JBox(JRight+60-i*4,JTop,4,JBottom-JTop,JNight*alpha);
        }
        JBox(0,JTop,JLeft-64,JBottom-JTop,JNight*.55f);
        JBox(JRight+64,JTop,JWidth-JRight-64,JBottom-JTop,JNight*.55f);
        float size = Math.Max(5, 2.7f/JPixelScale);
        JDiamond(new(JLeft,JCenter.Y),size,JGold);
        JDiamond(new(JRight,JCenter.Y),size,JGold);
    }

    // 一次只让半数星点起伏。两组交替，使用当前的游戏相位而非重置循环。
    private static float JWave(int id, float min, float max)
    {
        if (!jAnimate) return 0;
        float cycle = JNow / MathHelper.Lerp(min,max,JNoisePoint(id,23)) + JNoisePoint(id,71);
        float window = (JNow / 12 + (id&1)) % 2;
        float weight = JUnit(Math.Min(window,1-window)*5);
        return MathF.Sin(MathHelper.TwoPi * cycle)*weight*JAmbient;
    }

    private static Texture2D MakeJiansuBackdrop(GraphicsDevice device)
    {
        // 一次烘焙银河、尘埃遮蔽和远星。使用同一条弯曲的星带控制云气与星群密度。
        const int width=960, height=540;
        var pixels = new Color[width*height];
        var random = new Random(1927);
        static float Axis(float u) => .84f-.77f*u+.082f*MathF.Sin(8*u+1.7f);
        for (int x=0;x<width;x++)
        {
            float u=x/(float)width, axis=Axis(u);
            for (int y=0;y<height;y++)
            {
                float v=y/(float)height;
                float warp=JNoise(u*7,v*5)-.5f;
                float d=v-axis+warp*.19f;
                float grain=JNoise(u*87,v*58)*.18f+JNoise(u*218,v*132)*.10f;
                float cloud=JNoise(u*13+2*warp,v*9+2)*.43f+JNoise(u*37,v*21)*.29f+grain;
                float lane=d+.082f*(JNoise(u*28,v*12)-.5f)+.025f;
                float dust=1-.83f/(1+lane*lane*1350);
                float light=cloud*cloud*dust/(1+d*d*34);
                float edge=JUnit(1-MathF.Abs(u-.5f)*1.7f);
                float violet=JNoise(u*4,v*3);
                float veil=(.3f+edge)*(.45f+cloud)/(1+d*d*6);
                float shimmer=random.NextSingle()*1.8f;
                pixels[y*width+x]=new Color(
                    (int)(3+veil*(5+violet*7)+light*(36+violet*38)+shimmer),
                    (int)(6+veil*11+light*(90-violet*37)+shimmer),
                    (int)(14+veil*24+light*98+shimmer));
            }
        }
        for (int i=0;i<22000;i++)
        {
            float u=random.NextSingle();
            float v=i<2400 ? random.NextSingle() :
                Axis(u)+(random.NextSingle()+random.NextSingle()+random.NextSingle()-1.5f)*.23f;
            if (v<0 || v>=1) continue;
            int index=(int)(v*height)*width+(int)(u*width);
            float strength=random.NextSingle();
            float alpha=(.016f+.29f*strength*strength*strength*strength) * (.22f+.85f*JNoise(u*23,v*14));
            pixels[index]=Color.Lerp(pixels[index],i%6==0 ? JStarlight : new Color(166,204,251),alpha);
        }
        var texture=new Texture2D(device,width,height);
        texture.SetData(pixels);
        return texture;
    }

    private static float JNoise(float x, float y)
    {
        int px = (int)x, py = (int)y;
        float u = MathHelper.SmoothStep(0, 1, x - px), v = MathHelper.SmoothStep(0, 1, y - py);
        return MathHelper.Lerp(MathHelper.Lerp(JNoisePoint(px, py), JNoisePoint(px + 1, py), u),
            MathHelper.Lerp(JNoisePoint(px, py + 1), JNoisePoint(px + 1, py + 1), u), v);
    }

    private static float JNoisePoint(int x, int y)
    {
        uint seed = unchecked((uint)(x * 19349663 ^ y * 83492791 ^ 7));
        seed = unchecked((seed ^ (seed >> 15)) * 2246822519u);
        return (seed & 65535) / 65535f;
    }

    // 只记录真实剑魂上见过的暂停物品。初次打开、换入新剑、拖动副本均不触发亮起。
    private sealed class JStarState
    {
        public string Soul;
        public int Slot;
        public bool Unlocked;
        public double LitAt = double.NegativeInfinity;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Item, JStarState> jStarStates = new();
    private static double JNewStarAge(Item item) =>
        jStarStates.TryGetValue(item, out var state) ? jClock - state.LitAt : double.PositiveInfinity;

    private static void UpdateJiansuUnlocks(SoulItem soul, JiansuSlot[] stars)
    {
        foreach (var star in stars)
        {
            var state = jStarStates.GetValue(star.Item, static _ => new JStarState());
            if (state.Soul != soul.SoulId || state.Slot != star.Id || !star.Unlocked)
                state.LitAt = double.NegativeInfinity;
            else if (!state.Unlocked) state.LitAt = jAnimate ? jClock : double.NegativeInfinity;
            state.Soul = soul.SoulId;
            state.Slot = star.Id;
            state.Unlocked = star.Unlocked;
        }
        if (jiansuLibraryFilter == 3 && stars.All(star => star.Unlocked))
            jiansuLibraryFilter = jiansuLibraryScroll = 0;
    }

    private static void DrawJiansuSky(JiansuSlot[] stars, JiansuLink[] tracks, JiansuSlot focus, JiansuSlot hovered, SoulJiansuPreset preset, List<JiansuIcon> icons)
    {
        DrawJSegments(tracks);
        foreach (var star in stars)
        {
            var n = jNodes[star.Id];
            if (!star.Unlocked || n.Yielding || n.Trail.Count < 2) continue;
            Vector2 last = jView.Project(n.Trail.Peek().Point);
            foreach (var sample in n.Trail)
            {
                Vector2 next = jView.Project(sample.Point);
                float w = 1-JElapsed(sample.Time,.19f);
                JLine(last,next,JInk*(.66f*w),w*5);
                last = next;
            }
        }
        if (!JObserving) DrawJiansuLockedSeats(editing, stars);
        Span<Rectangle> labels = stackalloc Rectangle[stars.Length];
        for (int i = 0; i < stars.Length; i++)
        {
            var star = stars[i];
            if (JInFlight(star.Id)) continue;
            bool codexStar = jCodex?.Slot == star.Id && jiansuHostDrag == null && jiansuDrag is not { Moving: true };
            // 宽屏的「主要焦点」只认统一算出的 jFocusId；紧凑和旧三栏沿用选中槽与剑籍的判断。
            labels[i] = DrawJiansuStar(star, SoulJiansuPlacement.WideSky ? jFocusId == star.Id : jTrackFocus == star.Id && focus?.Id == star.Id || codexStar,
                hovered?.Id == star.Id, icons, labels[..i], stars);
        }

        if (JObserving) return;
        if (!jiansuHosting)
        {
            if (JCompact)
            {
                for (int i = 0; i < JiansuPresetNames.Length; i++)
                    JCompactTab(JiansuPresetButtons[i], JiansuPresetNames[i], i == (int)preset);
            }
            else DrawJWidePresets(preset);
        }
        else DrawJiansuTarget();
        if (!SoulJiansuPlacement.WideSky) DrawJiansuLegend();
        if (JCompact || SoulJiansuPlacement.WideSky) return;
        float motto = 26f, mottoStep = 32f;
        float mottoTop = JCenter.Y - mottoStep * 4f;
        JVertical(jKai, "列剑为宿，聚星成阵", 348, mottoTop, motto, mottoStep, JInk * .92f);
        JSeal(340, (int)(mottoTop + mottoStep * 8f + 8), "宿", 18);
    }

    private static void DrawJWidePresets(SoulJiansuPreset preset)
    {
        if (!SoulJiansuPlacement.WideSky) JText(jBody, "阵型", 324, 98, JAux, JGold);
        else
        {
            // 星象入口紧挨阵型行右侧，用小星盘图形承载；图例贴着入口展开。
            Rectangle entry = JLegendButton;
            bool over = JHover(entry);
            Vector2 chart = new(entry.X + 13, JPresetText - 2);
            Color edge = over ? JJade : JGold * .8f;
            JRing(chart, 7, edge, 16);
            JSolid(chart, 2.6f, over ? JJade : JPale);
            JLine(chart.X - 10, chart.Y, chart.X - 8, chart.Y, edge);
            JLine(chart.X + 8, chart.Y, chart.X + 10, chart.Y, edge);
            JLine(chart.X, chart.Y - 10, chart.X, chart.Y - 8, edge);
            JLine(chart.X, chart.Y + 8, chart.X, chart.Y + 10, edge);
            JText(jBody, "星象", entry.X + 26, JPresetText, JAux, over ? JJade : JGold);
            if (over) DrawJiansuLegend();
        }
        if (SoulJiansuPlacement.WideSky) DrawJPresetRow(preset);
        else
        {
            for (int i = 0; i < JiansuPresetNames.Length; i++)
            {
                string label = JiansuPresetNames[i];
                float width = JMeasure(jBody, label, JRead);
                float x = JiansuPresetButtons[i].Center.X - width * .5f;
                bool active = i == (int)preset;
                JText(jBody, label, x, 98, JRead, JHover(JiansuPresetButtons[i]) ? JJade : active ? JInk : JPaper);
                if (active) JActiveTab(JiansuPresetButtons[i].Center.X, 112);
                if (i < JiansuPresetNames.Length - 1) JText(jBody, "·", JiansuPresetButtons[i].Right + 1, 98, JAux, JAsh);
            }
        }
    }

    // 宽屏阵型行：命中框、文字、选中短线和分隔都读同一份布局。归位是动作，不显示选中线。
    private static void DrawJPresetRow(SoulJiansuPreset preset)
    {
        var row = JPresetRow();
        for (int i = 0; i < row.Length; i++)
        {
            JPresetOption option = row[i];
            bool over = JHover(option.Bounds);
            if (i > 0)
            {
                float middle = (row[i - 1].Bounds.Right + option.Bounds.X) * .5f;
                if (option.Action) JLine(middle, JPresetText - 13, middle, JPresetLine, JGold * .38f);
                else JText(jBody, "·", middle, JPresetText, JAux, JAsh, .5f);
            }
            bool active = !option.Action && i == (int)preset;
            JText(jBody, option.Label, option.Bounds.X + JPresetPad, JPresetText, JRead,
                over ? JJade : option.Action ? JPale : active ? JInk : JPaper);
            if (active) JActiveTab(option.Bounds.Center.X, JPresetLine);
        }
    }

    // 职分暂时只是一套轮廓。按现有槽号投影，不写入剑魂、网络数据或战斗判定。
    private enum JShape { Fate, Strike, Grace, Fortune }
    private static JShape ShapeOf(JiansuSlot star) => star.Role switch
    {
        JiansuRole.Main when star.Ordinal == 0 => JShape.Fate,
        JiansuRole.Main => JShape.Strike,
        JiansuRole.Support => JShape.Grace,
        _ => JShape.Fortune
    };

    private static Texture2D jDisk, jSpike;

    // 一次生成抗锯齿实心蒙版。四芒星的四条尖角共享同一中心和内切方形。
    private static Texture2D MakeJShape(bool spike)
    {
        const int side = 128;
        var pixels = new Color[side * side];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float u = MathF.Abs(x - 63.5f), v = MathF.Abs(y - 63.5f);
                float d = spike ? Math.Max(u,v) + 2.35f * Math.Min(u,v) : MathF.Sqrt(u*u + v*v);
                pixels[y*side+x] = Color.White * Math.Clamp((63.5f-d) / (spike ? 3.5f : 1.6f), 0, 1);
            }
        var texture = new Texture2D(Main.graphics.GraphicsDevice, side, side);
        texture.SetData(pixels);
        return texture;
    }

    private static void JSolid(Vector2 at, float radius, Color color, bool spike = false)
    {
        Texture2D shape = spike ? (jSpike ??= MakeJShape(true)) : (jDisk ??= MakeJShape(false));
        Main.spriteBatch.Draw(shape, at, null, color, 0, new Vector2(64), radius / 62f, SpriteEffects.None, 0);
    }

    private static void DrawStarBody(Vector2 at, JShape shape, float radius, Color rim, Color fill, bool legend = false)
    {
        bool spike = shape == JShape.Strike;
        if (shape == JShape.Fate) JRing(at, radius * 1.28f, rim, legend ? 24 : 64);
        if (shape == JShape.Fortune)
            for (int i = 0; i < 4; i++)
                JSolid(at + JDirection(i * MathHelper.PiOver2) * radius * 1.35f, radius * (legend ? .29f : .15f), rim);
        JSolid(at, radius, rim, spike);
        if (!legend) JSolid(at, radius - (spike ? 3.6f : 1.25f), fill, spike);
    }

    // 熄灭的星：只留星体轮廓和一点冷灰余光，星心压暗，不给图标垫灰底。
    private static void DrawJExtinguished(Vector2 at, JShape shape, float face, float extent, float fade)
    {
        if (shape == JShape.Fate) JRing(at, extent, Color.Lerp(JMuted, JInk, .2f) * (.6f * fade), 64);
        JHalo(at, (int)(extent * 1.7f), new Color(150, 162, 178) * (.12f * fade));
        DrawStarBody(at, shape, face, Color.Lerp(JMuted, JInk, .25f) * (.62f * fade), JNight * (.78f * fade));
    }

    // 压在图标上的暂停符垫一层墨底，双竖才看得清。
    private static void DrawPauseMark(Vector2 at, float size, bool backing = false)
    {
        if (backing) JSolid(at, size * .78f, JNight * .82f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 center = at + new Vector2(side * size * .32f, 0);
            Vector2 end = new(0, size * .72f);
            JLine(center - end, center + end, JPale, size * .38f);
        }
    }

    private static void DrawJiansuLegend()
    {
        string[] names = ["命星", "杀星", "吉星", "福星", "暂停", "未解锁"];
        ReadOnlySpan<float> sizes = [5.2f, 8, 3.6f, 4.7f];
        bool wide = SoulJiansuPlacement.WideSky;
        if (wide) JBox(JLegendBounds.X, JLegendBounds.Y, JLegendBounds.Width, JLegendBounds.Height, JNight * .94f);
        for (int i = 0; i < names.Length; i++)
        {
            float scale = JCompact ? JCompactSize / 14 : 1;
            Vector2 p = wide ? new(JLegendBounds.X + 20, JLegendBounds.Y + 19 + 24 * i)
                : JCompact ? new(JLeft + 55 + i * 148, JBottom - 46) : new(JRight - 86, 92 + 24 * i);
            if (i < 4) DrawStarBody(p, (JShape)i, sizes[i]*scale, i == 0 ? JJade : i == 3 ? JPale : JMuted, JNight, true);
            else if (i == 4) DrawPauseMark(p, 6.5f*scale);
            else JRing(p, 6*scale, JMuted * .75f, 14, true);
            JText(jBody, names[i], p.X + 16*scale, p.Y, (JCompact ? 12 : JAux)*scale, JPaper);
        }
    }

    private static void DrawJiansuLockedSeats(SoulItem soul, JiansuSlot[] stars)
    {
        var available = soul.SlotAvailability;
        int target = JiansuTargetSlot(soul);
        var occupied = stars.Select(star => star.Position).ToList();
        foreach (int id in soul.VisibleSlotIds)
        {
            if (!soul.ItemAt(id).IsAir ||
                !SoulJiansuLayout.Describe(id, out var role, out int ordinal)) continue;
            Vector2 anchor = SoulJiansuLayout.CanvasPosition(soul, id, role, ordinal);
            Vector2 point = SoulJiansuPlacement.Place(anchor, occupied);
            occupied.Add(point);
            if (!available.IsOpen(id)) JRing(jView.Project(point), 18 * jView.IconScale, JMuted * (jiansuHosting || JShowNames ? .55f : .19f), 28, true);
            else if (jiansuHosting && id == target && LibraryItems(Main.LocalPlayer).Any(index => JCanFill(soul,id,Main.LocalPlayer.inventory[index]))) JDiamond(jView.Project(point), 5, JGold);
        }
    }

    // grow 小于 1 时剑位正在恢复：光冕和光芒从星心向外长出来。
    private static void DrawJStarlight(Vector2 p,JShape shape,float unit,Color tint,float alpha,float grow = 1)
    {
        float core = unit*(shape switch { JShape.Fate=>9, JShape.Grace=>4.4f, JShape.Fortune=>6, _=>5.6f });
        Color white = new Color(245,250,255)*alpha;
        JHalo(p,(int)(core*9),tint*(.94f*alpha));
        JHalo(p,(int)(core*4.3f),white);
        if (shape==JShape.Strike)
        {
            // 杀星只在四个方向出长而细的尖芒，斜向不再出芒，轮廓和命星分开。
            for (int i=0;i<4;i++)
            {
                Vector2 d=JDirection(i*MathHelper.PiOver2);
                float length=unit*46*grow;
                for (int k=0;k<8;k++)
                {
                    float t=k/8f;
                    JLine(p+d*(length*t),p+d*(length*((k+1)/8f)),white*(1-t),unit*(1-t)*2.6f+.45f);
                }
            }
            JSolid(p,core*2.65f*Math.Max(.4f,grow),white*.92f,true);
        }
        if (shape==JShape.Fate)
        {
            // 命星是圆心加光冕：外层柔光、一圈光冕，只留四道很短的十字光芒，不再拉长星芒。
            JHalo(p,(int)(unit*52),tint*(.22f*alpha));
            if (grow > .2f) JRing(p,unit*13*grow,white*(.5f*alpha),48);
            for (int i=0;i<4;i++)
            {
                Vector2 d=JDirection(i*MathHelper.PiOver2);
                float length=unit*15*grow, start=core*1.6f;
                for (int k=0;k<5;k++)
                {
                    float t=k/5f;
                    JLine(p+d*(start+length*t),p+d*(start+length*((k+1)/5f)),white*(.7f*(1-t)),unit*(1-t)*1.5f+.45f);
                }
            }
            JRing(p,unit*22,JPale*(alpha*.65f),48,true);
        }
        if (shape==JShape.Fortune)
            for (int i=0;i<4;i++)
            {
                Vector2 moon=p+JDirection(i*MathHelper.PiOver2+.4f+(jAnimate ? JNow*.11f : 0))*unit*16;
                JHalo(moon,(int)(unit*10),JPale*alpha);
                JSolid(moon,unit*2.25f,JInk*alpha);
            }
        JSolid(p,core*1.35f,tint*(alpha*.52f));
        JSolid(p,core,white);
    }

    private static Rectangle DrawJiansuStar(JiansuSlot star, bool selectedStar, bool hovered,
        List<JiansuIcon> icons, ReadOnlySpan<Rectangle> labels, JiansuSlot[] stars)
    {
        Vector2 p = jView.Project(star.Position);
        float unit = jView.IconScale;
        JShape shape = ShapeOf(star);
        float face = (shape switch { JShape.Fate => 26, JShape.Strike => 34, JShape.Grace => 17, _ => 21 }) * unit;
        float size = (shape switch { JShape.Fate => 42, JShape.Strike => 32, JShape.Grace => 28, _ => 34 }) * unit;
        float extent = shape switch { JShape.Fate => face * 1.28f, JShape.Fortune => face * 1.5f, _ => face };
        Color tint = JFamilyColor(star.Family);
        var n = jNodes[star.Id];
        float active = n.Active.Value;
        float wave = .14f * JWave(star.Id,6,12) * active;
        float halo = (1 + wave) * (1 + .3f*n.Hover.Value + .5f*n.Lift.Value);
        float fade = .3f + .7f*active;
        float selected = n.Yielding || JObserving ? 0 : n.Selected.Value * active;
        float bright = JObserving ? 1 : 1 - n.Contrast.Value;
        float reveal = JObserving ? 0 : n.Label.Value;
        if (active>0 && !n.Yielding)
        {
            JHalo(p, (int)(86*unit*halo*(1+.42f*selected)), tint*(active*(1+wave)*(.60f+.40f*selected)*bright));
            if (selected>0) JHalo(p,(int)(100*unit),new Color(197,255,241)*selected);
        }
        Color rim = Color.Lerp(Color.Lerp(JMuted,JInk,.52f),Color.White,selected)*fade*bright;
        Color baseFill = Color.Lerp(JNight,shape==JShape.Strike ? JCinnabar : JMuted,.24f+.11f*n.Hover.Value);
        Color fill = Color.Lerp(baseFill,new Color(229,255,247),selected*.94f)*fade*bright;
        float unlock = jAnimate ? JUnit((float)JNewStarAge(star.Item)/.50f) : 1;
        if (unlock<1) JRing(p,extent,JMuted*(1-unlock),32,true);
        if (SoulJiansuPlacement.WideSky && star.Unlocked)
        {
            // 选中后仍以星芒为主体，武器图标只在星心慢慢显现。
            float keep = Math.Max(.82f, 1f - reveal * .12f);
            DrawJStarlight(p, shape, unit * (1 + wave * .32f), tint, bright * keep * unlock * (n.Yielding ? .32f : 1), unlock);
            if (reveal > .02f && !JObserving)
                icons.Add(new(star.Item, p, face * .42f, Color.White * (fade * bright * reveal), Star: true));
        }
        else
        {
            bool paused = !star.Unlocked, late = paused && SoulJiansuPlacement.WideSky;
            if (star.Unlocked && reveal<1)
                DrawJStarlight(p,shape,unit*(1+wave*.32f),tint,bright*(1-reveal)*unlock*(n.Yielding ? .32f : 1));
            if (!star.Unlocked || reveal>.001f)
            {
                float body = star.Unlocked ? reveal : 1;
                if (late)
                    // 暂停的剑位像熄灭的星：留一圈冷灰余光和压暗的星心，不再垫灰色实心底。
                    DrawJExtinguished(p, shape, face, extent, fade * bright);
                else DrawStarBody(p,shape,face,rim*((.3f+.7f*unlock)*body),fill*body);
                if (selected > .01f)
                {
                    JHalo(p,(int)(extent*1.55f),Color.White*selected);
                    if (shape == JShape.Fate) JRing(p,extent-2,Color.White*selected,64);
                }
                if (!JObserving)
                {
                    // 宽屏的暂停符由最后的图标批次压在图标上画；紧凑和旧三栏仍画在星体右下。
                    icons.Add(new(star.Item,p,size*(1+.15f*n.Lift.Value),Color.White*(fade*bright*body*(star.Unlocked ? 1 : late ? .38f : .45f)),
                        Paused: late, PauseSize: Math.Max(6f, face * .42f), Star: true));
                    if (paused && !late)
                        DrawPauseMark(p + new Vector2(face * .62f, -face * .15f), Math.Max(3.2f, face * .16f));
                }
            }
        }
        float burst = jFlight is {Returning:false} f && f.Slot==star.Id ? JFlightAge-JFlightTime : 100;
        float age = Math.Min((float)JNewStarAge(star.Item),burst);
        if (star.Unlocked && !n.Yielding)
        {
            if (!selectedStar && hovered) JRipple(p,extent,JNow-n.Ripple,.33f);
            JRipple(p,extent,JNow-n.Land,.32f);
            JRipple(p,extent,age,.38f);
            if (burst<1) JRipple(p,extent,burst-.13f,.38f);
            float flash = jAnimate && age>=0 && age<.52f ? MathF.Sin(MathHelper.Pi*age/.52f) : 0;
            JRays(p,extent,(18*n.Rays.Value+23*selected+32*flash)*unit, Math.Max(n.Rays.Value,flash),selected);
        }
        if (reveal<.01f) return Rectangle.Empty;
        string name = unlock < .35f ? "未解锁" : star.Unlocked ? star.Item.Name : "暂停 · " + star.Item.Name;
        float fontSize = JCompact ? JCompactSize*.84f : JRead;
        float numberSize = JCompact ? 0 : JAux;
        float labelWidth = JCompact ? 0 : JMeasure(jBody, star.Number, numberSize);
        float prefix = JCompact ? 0 : labelWidth + 8;
        float gap = Math.Max(17, fontSize) + selected*11, y = p.Y + extent + gap + (1-reveal)*6;
        // 名签按实际绘制的正文字体量宽。宽屏夹在当前天幕内，左缘让开剑珠带，靠左、靠右的星都落在天幕里。
        float textWidth = prefix + JMeasure(jBody, name, fontSize);
        bool wide = SoulJiansuPlacement.WideSky;
        float left = wide ? Math.Max(JDropSky.Left, Jpx(112)) + 6 : JLeft + 4;
        float right = wide ? JDropSky.Right - 6 : JRight - 4;
        float x = Math.Clamp(p.X - textWidth * .5f, left, Math.Max(left, right - textWidth));
        // 相邻让位时只翻转相撞的标签，预览与松手沿用同一排版。
        int half = (int)(fontSize*.7f);
        Rectangle below = new((int)x - 3, (int)y - half, (int)Math.Ceiling(textWidth) + 6, half*2+1);
        Rectangle above = below;
        above.Y = (int)(p.Y - extent - gap) - half;
        bool flip = !JLabelFits(below, star, labels, stars) && JLabelFits(above, star, labels, stars);
        if (flip) y = p.Y - extent - gap;
        float alpha = reveal;
        Color mark = !star.Unlocked ? JDim : hovered || selectedStar ? JJade : JMuted;
        if (!JCompact)
        {
            JText(jBody, star.Number, x, y, numberSize, mark*alpha);
            JLine(x, y + 8, x + labelWidth, y + 8, mark*(.55f*alpha));
        }
        JText(jBody, name, x + prefix, y, fontSize, (hovered ? JJade : star.Unlocked ? JInk : JAsh)*alpha);
        return flip ? above : below;
    }

    private static bool JLabelFits(Rectangle bounds, JiansuSlot self, ReadOnlySpan<Rectangle> labels, JiansuSlot[] stars)
    {
        if (bounds.Top < JTop + 4 || bounds.Bottom > JBottom - 4) return false;
        foreach (var label in labels)
            if (label.Intersects(bounds)) return false;
        foreach (var other in stars)
        {
            if (other.Id == self.Id) continue;
            Vector2 center = jView.Project(other.Position);
            float radius = (other.Role == JiansuRole.Support ? 17 : 34) * jView.IconScale;
            float dx = center.X - Math.Clamp(center.X, bounds.Left, bounds.Right);
            float dy = center.Y - Math.Clamp(center.Y, bounds.Top, bounds.Bottom);
            if (dx * dx + dy * dy < radius * radius) return false;
        }
        return true;
    }

    private static Vector2 JDirection(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    private static void JRing(Vector2 center, float radius, Color tint, int segments, bool dashed = false)
    {
        Vector2 last = center + new Vector2(radius, 0);
        for (int i = 1; i <= segments; i++)
        {
            Vector2 next = center + JDirection(MathHelper.TwoPi * i / segments) * radius;
            if (!dashed || (i & 1) == 1) JLine(last, next, tint);
            last = next;
        }
    }

    private static void JHalo(Vector2 at, int radius, Color tint)
    {
        if (jGlowTexture == null)
        {
            const int width = 128;
            var pixels = new Color[width * width];
            for (int y = 0; y < width; y++)
                for (int x = 0; x < width; x++)
                {
                    float d = new Vector2(x - 63.5f, y - 63.5f).Length() / 63.5f;
                    float alpha = d < .4f ? MathHelper.Lerp(.36f, .10f, d / .4f) : .10f * Math.Clamp((.7f - d) / .3f, 0, 1);
                    pixels[y * width + x] = Color.White * alpha;
                }
            jGlowTexture = new Texture2D(Main.graphics.GraphicsDevice, width, width);
            jGlowTexture.SetData(pixels);
        }
        Main.spriteBatch.Draw(jGlowTexture, new Rectangle((int)at.X - radius, (int)at.Y - radius, radius * 2, radius * 2), tint);
    }
}
