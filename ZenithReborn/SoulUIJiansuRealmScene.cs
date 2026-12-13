using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 单境程序构图：21 境逐境常量表（palette 四色 / focus / 构图类别）与每境的天空、月面主光、
// 远山、中景、近景绘制。数据来自 artifacts/jiansu-review/Design-G234/06-二十一境.json 与
// 05-二十一境美术设定集.md，直接编成常量，游戏包内不携带 JSON。
// 山脊用固定控制点静态缓存插值，不每帧随机、不遍历屏幕像素、不建 RenderTarget。
public partial class SoulUI
{
    // 一境的构图常量：id 与 SwordEnvironment 枚举值一致。palette 依次为深暗/主体中间色/雾与反射/焦点光。
    private readonly record struct JRealmSceneDef(E Id, string Key, string Theme,
        int Dark, int Mid, int Haze, int Light, float FocusX, float FocusY, int Kind);

    // 构图类别：0 山水、1 地下洞窟、2 特殊天穹（太空/极光类）、3 建筑遗迹、4 熔火。决定远山与近景共用哪组剪影。
    private const int JRealmKindLand = 0, JRealmKindCave = 1, JRealmKindSky = 2,
        JRealmKindRuins = 3, JRealmKindMagma = 4;

    // 21 境常量表。六幅重点境（海洋/森林/地狱/神圣/雪原/发光蘑菇）另有专属细节层。
    private static readonly JRealmSceneDef[] JRealmScenes =
    {
        new(E.Forest, "forest", "月下幽林", 0x0a1934, 0x186172, 0x92ceb6, 0xffe094, 66f, 31f, JRealmKindLand),
        new(E.Underground, "underground", "树根之下", 0x191730, 0x62432e, 0xcc9b61, 0xffe2a0, 67f, 24f, JRealmKindCave),
        new(E.Caverns, "caverns", "万古晶窟", 0x071128, 0x21416c, 0x488cb0, 0x91ffeb, 69f, 47f, JRealmKindCave),
        new(E.Underworld, "underworld", "熔火深渊", 0x1b081e, 0x97242c, 0xf86424, 0xffd176, 70f, 44f, JRealmKindMagma),
        new(E.Space, "space", "天穹之外", 0x060b25, 0x27326a, 0x695ead, 0x84eafa, 67f, 38f, JRealmKindSky),
        new(E.Snow, "snow", "永夜极光", 0x0a1632, 0x225384, 0x94cfde, 0x77ffce, 68f, 29f, JRealmKindSky),
        new(E.Ice, "ice", "冰封秘境", 0x081c3a, 0x206193, 0x67bfda, 0xc0ffff, 63f, 39f, JRealmKindCave),
        new(E.Desert, "desert", "金沙落日", 0x402538, 0xbf623f, 0xf0ac63, 0xffe599, 69f, 41f, JRealmKindLand),
        new(E.UndergroundDesert, "underground_desert", "沉砂王陵", 0x211726, 0x8f5031, 0xc18744, 0xffc87a, 66f, 34f, JRealmKindRuins),
        new(E.Ocean, "ocean", "星落潮汐", 0x081531, 0x164d83, 0x5aadc7, 0xfff1cc, 67f, 34f, JRealmKindLand),
        new(E.Jungle, "jungle", "翠雨千林", 0x061e2a, 0x126058, 0x72b378, 0xffee9c, 68f, 26f, JRealmKindLand),
        new(E.UndergroundJungle, "underground_jungle", "翡翠深庭", 0x051827, 0x0b514a, 0x37995e, 0xb6f57f, 72f, 42f, JRealmKindCave),
        new(E.JungleTemple, "jungle_temple", "失落神国", 0x1c1721, 0x70412e, 0xb57a3c, 0xffda81, 67f, 35f, JRealmKindRuins),
        new(E.GlowingMushroom, "glowing_mushroom", "幽蓝梦境", 0x050b29, 0x193782, 0x416deb, 0x5efbff, 69f, 42f, JRealmKindCave),
        new(E.Corruption, "corruption", "紫渊", 0x130e2b, 0x452762, 0x8361bc, 0xd797ff, 64f, 37f, JRealmKindLand),
        new(E.UndergroundCorruption, "underground_corruption", "深渊之眼", 0x0f0b22, 0x392456, 0x704b92, 0xbe83ff, 70f, 50f, JRealmKindCave),
        new(E.Crimson, "crimson", "绛月荒原", 0x210e23, 0x69243b, 0xad4049, 0xff9474, 68f, 34f, JRealmKindLand),
        new(E.UndergroundCrimson, "underground_crimson", "赤色回廊", 0x200b22, 0x5d1c33, 0x9a3046, 0xff7b6c, 66f, 46f, JRealmKindCave),
        new(E.Hallow, "hallow", "琉璃天境", 0x16204a, 0x6762a0, 0xf1aecd, 0xcffffe, 68f, 35f, JRealmKindLand),
        new(E.UndergroundHallow, "underground_hallow", "晶辉圣堂", 0x141634, 0x494e97, 0x967cd6, 0xffe1ff, 71f, 39f, JRealmKindCave),
        new(E.Dungeon, "dungeon", "苍白王庭", 0x080f24, 0x213754, 0x4d7387, 0x8fedff, 66f, 36f, JRealmKindRuins),
    };

    // 按 id 查构图常量（查不到时回退森林，防御非法值）。
    private static JRealmSceneDef JRealmDef(E id)
    {
        foreach (var d in JRealmScenes)
            if (d.Id == id) return d;
        return JRealmScenes[0];
    }

    // hex 常量转 XNA 颜色。
    private static Color JRealmHex(int hex) => new((hex >> 16) & 255, (hex >> 8) & 255, hex & 255);

    // 在两色之间按比例插值，t=0 取 a、t=1 取 b。
    private static Color JRealmLerp(Color a, Color b, float t) => Color.Lerp(a, b, Math.Clamp(t, 0f, 1f));

    // ———— 山脊缓存 ————

    // 一条山脊：固定控制点（x 为 0..1 的横向占比，y 为 0..1 的纵向占比，y 小在上），绘制时按屏幕尺寸插值。
    private static Vector2[] JRealmRidge(E id, int layer)
    {
        // 以 (id, layer) 为哈希生成固定的伪随机控制点，保证同一境同一层每次形状一致。
        uint seed = (uint)((int)id * 131 + layer * 977);
        var pts = new Vector2[9];
        for (int i = 0; i < 9; i++)
        {
            seed = seed * 1664525 + 1013904223; // LCG 线性同余伪随机，固定种子即固定形状。
            float nx = (seed >> 8 & 1023) / 1023f;
            seed = seed * 1664525 + 1013904223;
            float ny = (seed >> 8 & 1023) / 1023f;
            pts[i] = new(i / 8f, .35f + ny * .3f + nx * .08f);
        }
        return pts;
    }

    // 山脊缓存：key 为 id*4+layer。首帧按境缓存控制点数组，之后复用，不重复生成。
    private static readonly Dictionary<int, Vector2[]> jRealmRidgeCache = new();

    private static Vector2[] JRealmRidgeCached(E id, int layer)
    {
        int key = (int)id * 8 + layer;
        if (!jRealmRidgeCache.TryGetValue(key, out var pts))
            jRealmRidgeCache[key] = pts = JRealmRidge(id, layer);
        return pts;
    }

    // 按控制点折线采样某横坐标处的山脊高度（线性插值即可，画面上为折面山）。
    private static float JRealmRidgeY(Vector2[] pts, float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        float f = u * (pts.Length - 1);
        int i = Math.Min((int)f, pts.Length - 2);
        return MathHelper.Lerp(pts[i].Y, pts[i + 1].Y, f - i);
    }

    // 用等宽竖条画整条山脊：每 8px 一列 JBox，从脊线填到画底。
    // drop 是换景的水平位移：加在列的横坐标上（远近景水平推移），两端各多画一列补边，位移不露出底色。
    private static void JRealmDrawRidge(Rectangle r, Vector2[] pts, Color color, float drop)
    {
        for (int x = -16; x <= r.Width + 16; x += 8)
        {
            float u = Math.Clamp(x / (float)r.Width, 0f, 1f);
            float top = r.Y + JRealmRidgeY(pts, u) * r.Height;
            JBox(r.X + x + (int)drop, (int)top, 9, r.Bottom - (int)top + 2, color);
        }
    }

    // ———— 单境完整构图 ————
    // bounds 为画域（全屏），dx 为本层换景水平位移，dim 为未收集时的压暗比例（0 正常，1 全暗轮廓），
    // motion 为静置微动进度参数（Clock 秒数，0 表示静止终态）。
    private static void JRealmDrawScene(E id, Rectangle bounds, float dx, float dxFar, float dim,
        float clock, Vector2 gaze, float view, bool owned)
    {
        var d = JRealmDef(id);
        Color dark = JRealmHex(d.Dark);
        Color mid = JRealmHex(d.Mid);
        Color haze = JRealmHex(d.Haze);
        Color light = JRealmHex(d.Light);
        // 未收集：整体压向深暗色，只留轮廓可辨；已收集按 reveal/dim 正常上色。
        if (!owned || dim > 0)
        {
            float k = owned ? dim : .78f;
            dark = JRealmLerp(dark, new Color(8, 10, 18), k);
            mid = JRealmLerp(mid, dark, .55f + k * .3f);
            haze = JRealmLerp(haze, mid, .55f + k * .3f);
            light = JRealmLerp(light, haze, .45f + k * .4f);
        }
        // 鼠标视差：远层动得少，本层参数由调用方传入不同幅度系数；这里按 gaze 做轻量偏移。
        var drift = gaze * new Vector2(14f, 8f);

        // 层 1：天空/洞底底色（竖向两段近似渐变：上深暗、下中间色）。
        int halfY = bounds.Y + bounds.Height / 2;
        JBox(bounds.X, bounds.Y, bounds.Width, bounds.Height / 2 + 1, dark);
        JBox(bounds.X, halfY, bounds.Width, bounds.Height - bounds.Height / 2,
            JRealmLerp(dark, mid, d.Kind == JRealmKindCave || d.Kind == JRealmKindMagma ? .35f : .5f));

        // 层 2：主光（月面/夕阳/晶光）——用 halo + 实心圆 + 高光环。
        var focus = new Vector2(bounds.X + d.FocusX / 100f * bounds.Width + dxFar + drift.X * .25f,
            bounds.Y + d.FocusY / 100f * bounds.Height + drift.Y * .25f);
        JRealmDrawLight(focus, light, haze, id, clock);

        // 层 3：远山/远端剪影（两条脊，颜色靠 dark 侧，位移用 dxFar）。
        var far = new Rectangle(bounds.X, bounds.Y + (int)(bounds.Height * .42f), bounds.Width, bounds.Height);
        JRealmDrawRidge(far, JRealmRidgeCached(id, 0), JRealmLerp(mid, dark, .45f), dxFar + drift.X * .35f);
        JRealmDrawRidge(far, JRealmRidgeCached(id, 1), JRealmLerp(mid, dark, .2f), dxFar * 1.2f + drift.X * .5f);

        // 层 4：中景特征物（六幅重点境专属，其余按类别剪影）。
        var midRect = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        JRealmDrawMid(id, d, midRect, dx, drift, mid, haze, light, clock, owned, dim);

        // 层 5：近景剪影（深色，位移用 dx，幅度最大；类别决定剪影形状）。
        var near = new Rectangle(bounds.X, bounds.Y + (int)(bounds.Height * .68f), bounds.Width, bounds.Height);
        JRealmDrawRidge(near, JRealmRidgeCached(id, 2), JRealmLerp(dark, Color.Black, .35f), dx + drift.X * 1.4f);

        // 观境展开：上下沿露出更多天空——顶部与底部各画一条浅色收边把画面「拉开」。
        if (view > 0)
        {
            var edge = JRealmLerp(haze, light, .3f) * (.18f * view);
            JBox(bounds.X, bounds.Y, bounds.Width, (int)(4 + 14 * view), edge);
            JBox(bounds.X, bounds.Bottom - (int)(4 + 14 * view), bounds.Width, (int)(4 + 14 * view), edge);
        }

        // 领域/常驻共鸣：主光外一圈缓晕 + 一枚金菱微光，不改景物色调。
        if (jRealmDomainGlow != 0)
        {
            JHalo(focus, (int)(46 + 6 * MathF.Sin(clock * 1.7f)), light * (.10f * jRealmDomainGlow));
            JDiamond(focus + new Vector2(-30, -18), 3.4f, new Color(255, 214, 130) * (.5f * jRealmDomainGlow));
        }
    }

    // 领域与常驻的共鸣强度（Domain 或 Resident 时为 1，否则 0）。由 DrawJRealm 每帧写入，构图内只读。
    private static float jRealmDomainGlow;

    // 主光绘制：太空是行星弧面，雪原是极光天幕，其余为月面/晶核/火核。每境光源形制不同。
    private static void JRealmDrawLight(Vector2 focus, Color light, Color haze, E id, float clock)
    {
        float breathe = clock > 0 ? 1f + .04f * MathF.Sin(clock * 1.3f) : 1f;
        switch (id)
        {
            case E.Space: // 行星弧面：巨大实心圆的上缘从右下探出。
                JHalo(focus + new Vector2(60, 150), 150, haze * .16f);
                JSolid(focus + new Vector2(60, 340), 260, JRealmLerp(haze, light, .25f));
                JSolid(focus + new Vector2(60, 340), 248, JRealmLerp(light, haze, .5f) * .5f);
                break;
            case E.Snow: // 极光：三道斜向柔光带横过天幕。
                for (int i = 0; i < 3; i++)
                {
                    float sway = clock > 0 ? MathF.Sin(clock * .6f + i * 1.9f) * 10f : 0f;
                    JLine(focus + new Vector2(-260 + i * 44, -70 + i * 16 + sway),
                        focus + new Vector2(190 + i * 30, 40 + i * 14 + sway),
                        JRealmLerp(light, haze, i * .3f) * (.2f - i * .04f), 16 + i * 8);
                }
                break;
            case E.Underworld: // 熔核：地平线下的火海反光。
                JHalo(focus, (int)(120 * breathe), light * .22f);
                JSolid(focus, 34 * breathe, light);
                break;
            default: // 月面/主光：光晕 + 盘面 + 一圈亮环。
                JHalo(focus, (int)(64 * breathe), light * .16f);
                JSolid(focus, 16 * breathe, light);
                JSolid(focus, 12 * breathe, JRealmLerp(light, Color.White, .35f));
                JRing(focus, 20 * breathe, light * .3f, 24, dashed: true);
                break;
        }
    }

    // 中景特征物：六幅重点境做完整构图，其余境按构图类别共用剪影。
    private static void JRealmDrawMid(E id, JRealmSceneDef d, Rectangle r, float dx, Vector2 drift,
        Color mid, Color haze, Color light, float clock, bool owned, float dim)
    {
        float glow = dim; // 未收集时的压暗沿用调用方给的 dim。
        switch (id)
        {
            // ———— 六幅重点境 ————
            case E.Ocean: DrawJRealmOcean(r, dx, drift, mid, haze, light, clock, glow); break;
            case E.Forest: DrawJRealmForest(r, dx, drift, mid, haze, light, clock, glow); break;
            case E.Underworld: DrawJRealmUnderworld(r, dx, drift, mid, haze, light, clock, glow); break;
            case E.Hallow: DrawJRealmHallow(r, dx, drift, mid, haze, light, clock, glow); break;
            case E.Snow: DrawJRealmSnow(r, dx, drift, mid, haze, light, clock, glow); break;
            case E.GlowingMushroom: DrawJRealmMushroom(r, dx, drift, mid, haze, light, clock, glow); break;

            // ———— 其余十五幅：按类别共用剪影，palette 各自不同已可区分 ————
            case E.Underground: // 沉积岩折线 + 浅水坑。
                JRealmFoldRock(r, dx, drift, mid, haze, light, 3);
                JRealmWater(r, .72f, haze * .5f, clock);
                break;
            case E.Caverns: // 石笋与钟乳石错开 + 静湖。
                JRealmStalactites(r, dx, drift, mid, haze, light, clock);
                JRealmWater(r, .78f, haze * .35f, clock);
                break;
            case E.Space: // 斜向星尘带 + 两座倒锥浮岛。
                JLine(r.X + r.Width * .2f, r.Y + r.Height * .2f, r.X + r.Width * .8f, r.Y + r.Height * .55f, haze * .25f, 10);
                JRealmConeIsle(r, .55f, .34f, .06f, mid, light, dx);
                JRealmConeIsle(r, .74f, .26f, .04f, JRealmLerp(mid, haze, .3f), light, dx);
                break;
            case E.Ice: // 冻结瀑布 + 冰锥上沿 + 冰面裂纹。
                JRealmIceFall(r, dx, drift, mid, haze, light);
                JRealmStalactites(r, dx, drift, JRealmLerp(mid, Color.White, .2f), haze, light, clock, top: true);
                break;
            case E.Desert: // 沙丘弧线 + 残柱。
                JRealmDunes(r, dx, drift, mid, haze, light);
                JRealmPillar(r, .78f, .62f, mid, light, dx);
                break;
            case E.UndergroundDesert: // 层退拱门 + 竖井泄光。
                JRealmArches(r, dx, drift, mid, haze, light, 4);
                break;
            case E.Jungle: // 层层树冠 + 三道瀑布。
                JRealmCanopy(r, dx, drift, mid, haze, light, clock);
                break;
            case E.UndergroundJungle: // 长藤垂落 + 大花照亮巨根。
                JRealmVines(r, dx, drift, mid, haze, light, clock);
                break;
            case E.JungleTemple: // 日轮浮雕 + 长阶 + 高门。
                JRealmTemple(r, dx, drift, mid, haze, light, clock);
                break;
            case E.Corruption: // V 形裂谷 + 斜折枯树。
                JRealmRift(r, dx, drift, mid, haze, light);
                JRealmDeadTree(r, .3f, mid, light, dx);
                break;
            case E.UndergroundCorruption: // 悬空碎石柱 + 低悬暗珠。
                JRealmStalactites(r, dx, drift, mid, haze, light, clock);
                var orb = new Vector2(r.X + r.Width * .5f, r.Y + r.Height * .46f);
                JSolid(orb, 9 + (clock > 0 ? 1.4f * MathF.Sin(clock * .9f) : 0), light * .8f);
                JHalo(orb, 26, light * .18f);
                break;
            case E.Crimson: // 弯曲汇聚流纹（三条弧线近似）。
                for (int i = 0; i < 3; i++)
                    JLine(new(r.X + r.Width * (.15f + i * .1f), r.Y + r.Height * .9f),
                        new(r.X + r.Width * (.75f + i * .06f), r.Y + r.Height * (.5f + i * .04f)),
                        JRealmLerp(mid, light, .3f) * (.4f - i * .08f), 3 + i);
                JRealmDunes(r, dx, drift, mid, haze, light);
                break;
            case E.UndergroundCrimson: // 偏心涡形深廊：三层同心弧拱 + 深处红晶。
                JRealmArches(r, dx, drift, mid, haze, light, 3, curve: true);
                var core = new Vector2(r.X + r.Width * .58f, r.Y + r.Height * .52f);
                JHalo(core, 34, light * .16f);
                JSolid(core, 7, light);
                break;
            case E.UndergroundHallow: // 晶体肋拱：上下一对大晶柱 + 三束斜光。
                JRealmCrystalPillars(r, dx, drift, mid, haze, light, clock);
                break;
            case E.Dungeon: // 拱窗冷光 + 书廊汇聚 + 石拱。
                JRealmArches(r, dx, drift, mid, haze, light, 3);
                var win = new Vector2(r.X + r.Width * d.FocusX / 100f, r.Y + r.Height * d.FocusY / 100f);
                JLine(win - new Vector2(26, 40), win + new Vector2(26, 40), light * .5f, 5);
                JLine(win + new Vector2(0, -46), win + new Vector2(0, 46), light * .5f, 3);
                break;
        }
    }

    // ———— 六幅重点境的完整构图 ————

    // E10 海洋 · 星落潮汐：大月 + 断续银路 + 狭长小岛与棕榈 + 底角礁石潮池 + 三段浪纹。
    private static void DrawJRealmOcean(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock, float dim)
    {
        float horizon = r.Y + r.Height * .58f;
        var focus = new Vector2(r.X + r.Width * .67f, r.Y + r.Height * .34f);
        // 银河：右上倾向月面的斜尘带。
        JLine(r.X + r.Width * .92f, r.Y + r.Height * .06f, focus.X, focus.Y - 30, haze * .22f, 26);
        // 海面：水平线以下整块中间色。
        JBox(r.X, (int)horizon + (int)drift.Y * 0, r.Width, r.Bottom - (int)horizon, JRealmLerp(mid, haze, .2f));
        // 银路：从月下到近岸的三段断续竖光，宽度由细到宽。
        for (int i = 0; i < 3; i++)
        {
            float t = clock > 0 ? MathF.Sin(clock * 1.1f + i * 2.1f) : 0f;
            float y0 = horizon + 6 + i * (r.Bottom - horizon) / 4f;
            float y1 = horizon + (i + 1) * (r.Bottom - horizon) / 4f;
            float w = 2.5f + i * 2f + t * .8f;
            JLine(focus.X - 6 + i * 3 + t * 2, y0, focus.X - 10 + i * 6 + t * 3, y1, light * (.5f - i * .1f), w);
        }
        // 三段浪纹错相：水平线附近的横向细线，相位错开。
        for (int i = 0; i < 3; i++)
        {
            float ph = clock > 0 ? MathF.Sin(clock * .9f + i * 2.4f) : 0f;
            float y = horizon + 14 + i * 10 + ph * 2.5f;
            JLine(r.X + r.Width * (.12f + i * .08f), y, r.X + r.Width * (.4f + i * .12f), y, haze * (.35f + ph * .08f), 1.6f);
        }
        // 狭长小岛 + 两株迎风棕榈（月右）。
        float isleX = r.X + r.Width * .76f + dx * .5f;
        JLine(isleX - 26, horizon, isleX + 30, horizon + 2, JRealmLerp(mid, Color.Black, .3f), 5);
        for (int p = 0; p < 2; p++)
        {
            var base2 = new Vector2(isleX + p * 14 - 4, horizon);
            JLine(base2, base2 + new Vector2(4 + p * 2, -26 - p * 5), JRealmLerp(mid, Color.Black, .3f), 2);
            var top = base2 + new Vector2(4 + p * 2, -26 - p * 5);
            for (int l = 0; l < 4; l++) // 棕榈叶向一侧垂。
                JLine(top, top + new Vector2(9 - l * 1.2f, 3 + l * 1.4f), JRealmLerp(mid, haze, .25f), 1.6f);
        }
        // 底角礁石围住潮池，白沫有断口。
        JLine(r.X + r.Width * .04f, r.Bottom - 4, r.X + r.Width * .2f, horizon + 30, JRealmLerp(JRealmDarkOf(mid), Color.Black, .2f), 8);
        for (int f = 0; f < 4; f++)
        {
            float ph2 = clock > 0 ? MathF.Sin(clock * 1.6f + f * 1.8f) : 0f;
            JLine(r.X + r.Width * (.05f + f * .035f), horizon + 26 + f * 3, r.X + r.Width * (.1f + f * .04f), horizon + 26 + f * 3,
                Color.White * ((.3f + ph2 * .12f) * (1 - dim)), 1.4f);
        }
    }

    // E01 森林 · 月下幽林：两侧松林打开 + 三层薄雾 + 暖窗木屋 + 溪水绕回前景。
    private static void DrawJRealmForest(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock, float dim)
    {
        // 三层薄雾：坡底的横向雾带，越近越亮。
        for (int i = 0; i < 3; i++)
        {
            float y = r.Y + r.Height * (.56f + i * .07f);
            JBox(r.X, (int)y, r.Width, (int)(r.Height * .05f), JRealmLerp(haze, mid, .3f) * (.16f + i * .07f));
        }
        // 两侧松林：左右各一列三角针叶剪影（共用 JSolid spike）。
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < 5; i++)
            {
                float u = side == 0 ? .05f + i * .045f : .93f - i * .04f;
                float h = 60 + (i % 3) * 22 + (side == 0 ? 0 : 10);
                var at = new Vector2(r.X + r.Width * u + dx * .6f + drift.X, r.Y + r.Height * .66f);
                JSolid(at, h, JRealmLerp(mid, Color.Black, .45f), spike: true);
            }
        // 溪水：从木屋绕回前景的两段弧线（直线近似）。
        var cabin = new Vector2(r.X + r.Width * .7f, r.Y + r.Height * .6f);
        JLine(cabin + new Vector2(-10, 8), new(r.X + r.Width * .5f, r.Y + r.Height * .78f), haze * .3f, 5);
        JLine(new(r.X + r.Width * .5f, r.Y + r.Height * .78f), new(r.X + r.Width * .34f, r.Bottom - 6), haze * .24f, 8);
        // 木屋：占宽 4%，唯一橘色来自窗。窗光稳。
        var roof = cabin + new Vector2(-9, -26);
        JLine(roof, cabin + new Vector2(0, -34), JRealmLerp(mid, Color.Black, .5f), 3);
        JLine(roof, cabin + new Vector2(-18, -18), JRealmLerp(mid, Color.Black, .5f), 3);
        JBox((int)cabin.X - 10, (int)cabin.Y - 18, 20, 18, JRealmLerp(mid, Color.Black, .55f));
        var window = new Vector2(cabin.X - 2, cabin.Y - 10);
        float winGlow = clock > 0 ? 1f + .05f * MathF.Sin(clock * 1.8f) : 1f;
        JBox((int)window.X - 3, (int)window.Y - 3, 6, 6, JRealmLerp(new Color(255, 150, 60), light, .3f) * (1 - dim));
        JHalo(window, (int)(12 * winGlow), new Color(255, 150, 60) * (.3f * (1 - dim)));
    }

    // E04 地狱 · 熔火深渊：倒悬黑曜石破口 + 右侧火瀑跌入熔海 + 废塔断桥逆光剪影。
    private static void DrawJRealmUnderworld(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock, float dim)
    {
        // 天空完全封闭：上半全部压暗。
        JBox(r.X, r.Y, r.Width, (int)(r.Height * .5f), JRealmLerp(mid, Color.Black, .55f));
        // 倒悬黑曜石：顶部一排下垂尖块。
        for (int i = 0; i < 7; i++)
        {
            var at = new Vector2(r.X + r.Width * (.08f + i * .14f) + dx * .7f, r.Y + 6);
            JSolid(at, 26 + (i % 3) * 14, JRealmLerp(mid, Color.Black, .6f), spike: true);
        }
        // 岩浆瀑布：右侧断崖从上往下的一条宽亮线。
        float fallX = r.X + r.Width * .8f + dx * .4f;
        JLine(fallX, r.Y + r.Height * .1f, fallX - 6, r.Y + r.Height * .62f, haze * (.7f * (1 - dim)), 10);
        JLine(fallX + 6, r.Y + r.Height * .16f, fallX, r.Y + r.Height * .6f, light * (.5f * (1 - dim)), 5);
        // 熔海：底部亮橙整块，落点最亮。
        var sea = new Rectangle(r.X, (int)(r.Y + r.Height * .78f), r.Width, (int)(r.Height * .22f));
        JBox(sea.X, sea.Y, sea.Width, sea.Height, JRealmLerp(mid, haze, .35f));
        JHalo(new(fallX - 4, sea.Y), 60, light * .3f);
        // 废塔与断桥逆光剪影。
        var tower = new Vector2(r.X + r.Width * .3f + dx * .6f, r.Y + r.Height * .8f);
        JBox((int)tower.X - 7, (int)tower.Y - 64, 14, 64, JRealmLerp(mid, Color.Black, .5f));
        JLine(tower + new Vector2(7, -34), tower + new Vector2(64, -30), JRealmLerp(mid, Color.Black, .5f), 3);
        // 黑岩从下角伸入，薄薄一线橘红勾出岩脊。
        JLine(r.X + r.Width * .02f, r.Bottom, r.X + r.Width * .3f, sea.Y + 8, JRealmLerp(mid, Color.Black, .55f), 12);
        JLine(r.X + r.Width * .02f, r.Bottom - 2, r.X + r.Width * .3f, sea.Y + 6, haze * .6f, 1.6f);
    }

    // E19 神圣 · 琉璃天境：高耸半透明水晶 + 弧状彩虹 + 湖面粉金反光 + 近岸晶簇。
    private static void DrawJRealmHallow(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock, float dim)
    {
        float lake = r.Y + r.Height * .74f;
        // 湖面整块。
        JBox(r.X, (int)lake, r.Width, r.Bottom - (int)lake, JRealmLerp(mid, haze, .3f) * .8f);
        // 主水晶：细长 JSolid spike 从湖面升起，菱形叠出透明感。
        var crystal = new Vector2(r.X + r.Width * .6f + dx * .5f + drift.X, lake);
        JSolid(crystal, 90, JRealmLerp(haze, light, .5f) * (.75f * (1 - dim * .5f)), spike: true);
        JSolid(crystal + new Vector2(0, 10), 62, JRealmLerp(light, Color.White, .3f) * (.6f * (1 - dim * .5f)), spike: true);
        JHalo(crystal + new Vector2(0, -40), 40, light * (.2f * (1 - dim)));
        // 弧状彩虹越过水晶尖端：三段错色弧线（JRing 的上半段近似，用三色横线渐替）。
        var apex = crystal + new Vector2(0, -95);
        for (int i = 0; i < 3; i++)
        {
            float a = clock > 0 ? MathF.Sin(clock * .5f + i) * 2f : 0f;
            JLine(apex - new Vector2(90 + i * 10, -a), apex + new Vector2(96 + i * 10, -14 - i * 6 - a),
                new Color(255, 170 - i * 30, 200 + i * 20) * (.28f * (1 - dim)), 2.4f);
        }
        // 湖里断续粉金反光：竖向短光条。
        for (int i = 0; i < 5; i++)
        {
            float x = crystal.X - 40 + i * 22;
            JLine(x, lake + 4 + (i % 2) * 8, x, lake + 20 + (i % 3) * 10, JRealmLerp(haze, light, .6f) * (.4f * (1 - dim)), 3);
        }
        // 纤白粉树沿湖散开 + 近岸蓝紫晶簇托起粉光。
        for (int i = 0; i < 4; i++)
        {
            var at = new Vector2(r.X + r.Width * (.12f + i * .1f), lake + 2);
            JSolid(at, 22 + i * 5, JRealmLerp(haze, Color.White, .3f) * (.55f * (1 - dim)), spike: true);
        }
        var shore = new Vector2(r.X + r.Width * .88f, r.Bottom - 10);
        for (int i = 0; i < 3; i++)
            JSolid(shore + new Vector2(i * 12 - 10, -i * 4), 8 - i * 2, JRealmLerp(mid, light, .7f) * (.7f * (1 - dim)), spike: true);
    }

    // E06 雪原 · 永夜极光：两座折面雪峰 + 冰湖暗银 + 湖岸孤灯 + 右侧雪松。
    private static void DrawJRealmSnow(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock, float dim)
    {
        float lake = r.Y + r.Height * .8f;
        // 冰湖：暗银整块，极光在湖面的淡反光。
        JBox(r.X, (int)lake, r.Width, r.Bottom - (int)lake, JRealmLerp(mid, haze, .4f) * .7f);
        JBox(r.X + (int)(r.Width * .5f), (int)lake, r.Width / 2, r.Bottom - (int)lake, light * (.1f * (1 - dim)));
        // 两座折面雪峰：spike 大三角，峰顶错开。
        var p1 = new Vector2(r.X + r.Width * .45f + dx * .6f, r.Y + r.Height * .48f);
        var p2 = new Vector2(r.X + r.Width * .72f + dx * .7f, r.Y + r.Height * .42f);
        JSolid(p1, 110, JRealmLerp(mid, haze, .4f), spike: true);
        JSolid(p2, 88, JRealmLerp(mid, haze, .2f), spike: true);
        // 峰顶亮缘（雪线反光）。
        JLine(p1, p1 + new Vector2(26, 26), JRealmLerp(haze, Color.White, .4f) * (.7f * (1 - dim)), 3);
        JLine(p2, p2 + new Vector2(20, 22), JRealmLerp(haze, Color.White, .5f) * (.7f * (1 - dim)), 3);
        // 右侧雪松压雪：近景两株。
        for (int i = 0; i < 2; i++)
        {
            var at = new Vector2(r.X + r.Width * (.88f + i * .06f) + dx, lake + 6);
            JSolid(at, 46 - i * 12, JRealmLerp(mid, Color.Black, .5f), spike: true);
            JLine(at + new Vector2(-8, -20), at + new Vector2(10, -16), Color.White * (.5f * (1 - dim)), 2);
        }
        // 湖岸孤灯：一盏暖点 + 小光晕，灯火不闪。
        var lamp = new Vector2(r.X + r.Width * .32f, lake + 8);
        JLine(lamp + new Vector2(0, 6), lamp + new Vector2(0, -10), JRealmLerp(mid, Color.Black, .4f), 2);
        JSolid(lamp + new Vector2(0, -12), 2.6f, new Color(255, 196, 120) * (1 - dim));
        JHalo(lamp + new Vector2(0, -12), 16, new Color(255, 196, 120) * (.35f * (1 - dim)));
        // 左下风痕斜向主峰：两条淡斜线。
        JLine(r.X + r.Width * .06f, r.Bottom - 8, r.X + r.Width * .4f, lake - 20, haze * .2f, 2);
        JLine(r.X + r.Width * .12f, r.Bottom - 2, r.X + r.Width * .46f, lake - 12, haze * .14f, 2);
    }

    // E14 发光蘑菇 · 幽蓝梦境：高大发光伞盖 + 镜面地下河 + 深处倒置星海 + 下角深蓝菌盖。
    private static void DrawJRealmMushroom(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock, float dim)
    {
        float river = r.Y + r.Height * .76f;
        // 镜面地下河：底部整块，接住倒影。
        JBox(r.X, (int)river, r.Width, r.Bottom - (int)river, JRealmLerp(mid, haze, .25f) * .8f);
        // 主伞盖：右侧高大发光伞（半球用大 halo + 实心圆压扁观感），菌褶放射线。
        var cap = new Vector2(r.X + r.Width * .7f + dx * .5f + drift.X, river - 60);
        float breathe = clock > 0 ? 1f + .05f * MathF.Sin(clock * 1.1f) : 1f;
        JHalo(cap, (int)(70 * breathe), light * (.3f * (1 - dim)));
        JSolid(cap, 40 * breathe, JRealmLerp(mid, light, .45f) * (.9f * (1 - dim * .4f)));
        // 伞柄。
        JLine(cap + new Vector2(0, 30), cap + new Vector2(0, river - 4), JRealmLerp(mid, haze, .5f), 8);
        // 放射菌褶：伞下六条放射短线。
        for (int i = 0; i < 6; i++)
        {
            float a = MathHelper.Pi + MathHelper.Pi * i / 5f;
            JLine(cap, cap + JDirection(a) * 36 * breathe, light * (.5f * (1 - dim)), 1.6f);
        }
        // 深处小伞盖倒置星海：河面上的倒光点。
        for (int i = 0; i < 6; i++)
        {
            float x = r.X + r.Width * (.3f + i * .07f);
            float y = river + 6 + (i % 3) * 8;
            JSolid(new(x, y), 1.8f, light * (.5f * (1 - dim)));
        }
        // 下角深蓝菌盖裁出尺度差：三枚大剪影伞盖。
        for (int i = 0; i < 3; i++)
        {
            var at = new Vector2(r.X + r.Width * (.06f + i * .1f) + dx, r.Bottom - 6 - i * 10);
            JSolid(at, 26 - i * 5, JRealmLerp(mid, Color.Black, .5f));
            JLine(at + new Vector2(0, 8), at + new Vector2(0, 34), JRealmLerp(mid, Color.Black, .5f), 5);
            // 伞缘破碎冷光。
            JLine(at + new Vector2(-14, 2), at + new Vector2(-6, -2), light * (.35f * (1 - dim)), 1.2f);
        }
    }

    // ———— 其余十五幅共用的类别剪影 ————

    // 地下沉积岩：三道折线岩层折向一处。
    private static void JRealmFoldRock(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, int bands)
    {
        for (int i = 0; i < bands; i++)
        {
            float y0 = r.Y + r.Height * (.2f + i * .16f);
            var a = new Vector2(r.X + r.Width * .05f + dx * .5f, y0 + drift.Y * .4f);
            var b = new Vector2(r.X + r.Width * .5f, y0 + r.Height * .08f);
            var c = new Vector2(r.X + r.Width * .95f, y0 + r.Height * .16f);
            JLine(a, b, JRealmLerp(mid, haze, .3f) * .7f, 8 + i * 4);
            JLine(b, c, JRealmLerp(mid, haze, .2f) * .6f, 7 + i * 4);
        }
    }

    // 石笋与钟乳石：上排下垂（top 为真）或下排竖立。
    private static void JRealmStalactites(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock, bool top = false)
    {
        for (int i = 0; i < 6; i++)
        {
            float u = .1f + i * .15f;
            float h = 40 + (i * 37 % 60);
            var at = new Vector2(r.X + r.Width * u + dx * .6f + drift.X * .5f,
                top ? r.Y + 4 : r.Y + r.Height * .8f);
            if (!top) at.Y -= h * .4f;
            JSolid(at, h * .5f, JRealmLerp(mid, Color.Black, .3f), spike: true);
        }
    }

    // 静水：一条水平亮线 + 波纹圈（水滴节奏由调用方 Clock 驱动时画一圈）。
    private static void JRealmWater(Rectangle r, float level, Color tint, float clock)
    {
        float y = r.Y + r.Height * level;
        JBox(r.X, (int)y, r.Width, r.Bottom - (int)y, tint * .4f);
        JLine(r.X + r.Width * .1f, y, r.X + r.Width * .9f, y, tint * .8f, 1.4f);
        if (clock > 0)
        {
            float ph = clock % 2.4f / 2.4f; // 水滴周期 2.4 秒。
            JRing(new(r.X + r.Width * .5f, y + 6), 3 + ph * 14, tint * (1 - ph) * .5f, 20);
        }
    }

    // 倒锥浮岛。
    private static void JRealmConeIsle(Rectangle r, float u, float v, float s, Color body, Color light, float dx)
    {
        var at = new Vector2(r.X + r.Width * u + dx * .3f, r.Y + r.Height * v);
        JSolid(at, s * r.Width, body, spike: true);
        JLine(at + new Vector2(-s * r.Width * .3f, -6), at + new Vector2(s * r.Width * .3f, -6), light * .5f, 2);
    }

    // 冻结瀑布：两条竖向冰蓝宽线 + 底部冰堆。
    private static void JRealmIceFall(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light)
    {
        float x = r.X + r.Width * .5f + dx * .5f;
        JLine(x, r.Y + r.Height * .12f, x - 4, r.Y + r.Height * .66f, JRealmLerp(haze, Color.White, .3f) * .4f, 12);
        JLine(x + 10, r.Y + r.Height * .2f, x + 6, r.Y + r.Height * .64f, light * .3f, 6);
        JSolid(new(x, r.Y + r.Height * .7f), 26, JRealmLerp(mid, haze, .5f), spike: true);
        // 冰下裂纹：两条横向细线。
        JLine(r.X + r.Width * .2f, r.Y + r.Height * .85f, r.X + r.Width * .6f, r.Y + r.Height * .88f, light * .25f, 1.2f);
        JLine(r.X + r.Width * .5f, r.Y + r.Height * .9f, r.X + r.Width * .9f, r.Y + r.Height * .86f, light * .2f, 1.2f);
    }

    // 沙丘：两条弧形风脊。
    private static void JRealmDunes(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light)
    {
        var near = new Rectangle(r.X, r.Y + (int)(r.Height * .62f), r.Width, r.Height);
        JRealmDrawRidge(near, JRealmRidgeCached(E.Desert, 3), JRealmLerp(mid, haze, .25f), dx * .8f + drift.X);
        JRealmDrawRidge(near, JRealmRidgeCached(E.Desert, 4), JRealmLerp(mid, haze, .45f), dx + drift.X * 1.3f);
    }

    // 残柱：一根半埋石柱，亮边仅在迎光面。
    private static void JRealmPillar(Rectangle r, float u, float v, Color mid, Color light, float dx)
    {
        var at = new Vector2(r.X + r.Width * u + dx * .7f, r.Y + r.Height * v);
        JBox((int)at.X - 5, (int)at.Y - 46, 10, 52, JRealmLerp(mid, Color.Black, .35f));
        JLine(at.X - 5, at.Y - 46, at.X - 5, at.Y + 6, light * .6f, 1.6f);
    }

    // 层退拱门：若干层同心（或偏心）拱形线，越远越亮。
    private static void JRealmArches(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, int layers, bool curve = false)
    {
        for (int i = 0; i < layers; i++)
        {
            float shrink = 1f - i * .16f;
            var c = new Vector2(r.X + r.Width * (.5f + i * .04f) + dx * (.4f + i * .15f) + drift.X * .3f,
                r.Y + r.Height * .62f);
            float rad = r.Height * .34f * shrink;
            // 拱：上半环用 JRing 的局部近似——画上半段折线弧。
            int seg = 10;
            Vector2 last = c + new Vector2(-rad, 0);
            for (int s = 1; s <= seg; s++)
            {
                float a = MathHelper.Pi * s / seg;
                Vector2 next = c + JDirection(MathHelper.Pi - a) * rad;
                if (curve) next.X += i * 8f; // 偏心涡形：逐层横移。
                JLine(last, next, JRealmLerp(mid, light, i * .18f) * (.7f - i * .1f), 6 - i);
                last = next;
            }
            JLine(c - new Vector2(rad, 0), c + new Vector2(rad * (curve ? 1.05f : 1f), 0),
                JRealmLerp(mid, light, i * .18f) * (.6f - i * .1f), 6 - i);
        }
    }

    // 树冠：层层压低天空的阔叶团。
    private static void JRealmCanopy(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock)
    {
        for (int i = 0; i < 6; i++)
        {
            var at = new Vector2(r.X + r.Width * (.08f + i * .17f) + dx * (.5f + i * .08f) + drift.X * .6f,
                r.Y + r.Height * (.3f + (i % 3) * .09f));
            JSolid(at, 34 + (i * 23 % 30), JRealmLerp(mid, Color.Black, .3f), spike: true);
        }
        // 三道瀑布远处汇入碧潭。
        for (int i = 0; i < 3; i++)
        {
            float x = r.X + r.Width * (.4f + i * .09f);
            JLine(x, r.Y + r.Height * .34f, x - 3, r.Y + r.Height * .68f, haze * .4f, 4);
        }
        JRealmWater(r, .72f, JRealmLerp(mid, haze, .5f), 0);
    }

    // 长藤垂落 + 大花照亮巨根。
    private static void JRealmVines(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock)
    {
        for (int i = 0; i < 4; i++)
        {
            float x = r.X + r.Width * (.2f + i * .18f) + dx * .5f;
            float sway = clock > 0 ? MathF.Sin(clock * .8f + i * 1.7f) * 4f : 0f;
            JLine(x, r.Y + 4, x + sway, r.Y + r.Height * (.5f + (i % 2) * .16f), JRealmLerp(mid, haze, .3f), 3);
        }
        // 淡黄大花照亮巨根。
        var bloom = new Vector2(r.X + r.Width * .68f + dx * .4f, r.Y + r.Height * .5f);
        JHalo(bloom, 30, light * .25f);
        JSolid(bloom, 8, light);
        JLine(bloom, bloom + new Vector2(6, 60), JRealmLerp(mid, Color.Black, .3f), 6);
    }

    // 丛林神庙：日轮浮雕 + 长阶 + 漆黑高门 + 两只火盆。
    private static void JRealmTemple(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock)
    {
        var center = new Vector2(r.X + r.Width * .5f + dx * .4f, r.Y + r.Height * .3f);
        JRing(center, 34, JRealmLerp(mid, light, .5f) * .8f, 24);
        JSolid(center, 28, JRealmLerp(mid, haze, .3f) * .5f);
        // 长阶：五级横线，越低越宽。
        for (int i = 0; i < 5; i++)
        {
            float y = r.Y + r.Height * (.42f + i * .09f);
            float w = r.Width * (.2f + i * .1f);
            JLine(center.X - w / 2, y, center.X + w / 2, y, JRealmLerp(mid, haze, .2f) * .8f, 5);
        }
        // 高门：正下方漆黑矩形。
        var gate = new Vector2(center.X, r.Y + r.Height * .78f);
        JBox((int)gate.X - 16, (int)gate.Y - 30, 32, 34, JRealmLerp(mid, Color.Black, .7f));
        // 两只小火盆：明暗随 Clock 轻摆。
        for (int i = 0; i < 2; i++)
        {
            var b = new Vector2(gate.X + (i == 0 ? -30 : 30), gate.Y + 2);
            float fl = clock > 0 ? .6f + .3f * MathF.Sin(clock * 3.1f + i * 2.2f) : .7f;
            JSolid(b, 3, new Color(255, 170, 80) * fl);
            JHalo(b, 10, new Color(255, 170, 80) * (.3f * fl));
        }
    }

    // V 形裂谷：地表两道斜坡夹出深谷，谷底紫光。
    private static void JRealmRift(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light)
    {
        var c = new Vector2(r.X + r.Width * .5f + dx * .3f, r.Y + r.Height * .85f);
        JLine(c + new Vector2(-r.Width * .4f, -r.Height * .3f), c, JRealmLerp(mid, Color.Black, .4f), 16);
        JLine(c, c + new Vector2(r.Width * .4f, -r.Height * .26f), JRealmLerp(mid, Color.Black, .4f), 16);
        JHalo(c, 36, light * .2f);
    }

    // 斜折枯树：主干 + 两根断枝。
    private static void JRealmDeadTree(Rectangle r, float u, Color mid, Color light, float dx)
    {
        var base2 = new Vector2(r.X + r.Width * u + dx * .8f, r.Y + r.Height * .8f);
        JLine(base2, base2 + new Vector2(-14, -70), JRealmLerp(mid, Color.Black, .4f), 5);
        JLine(base2 + new Vector2(-8, -34), base2 + new Vector2(-30, -52), JRealmLerp(mid, Color.Black, .4f), 3);
        JLine(base2 + new Vector2(-11, -55), base2 + new Vector2(6, -80), JRealmLerp(mid, Color.Black, .4f), 2.4f);
    }

    // 晶体肋拱：上下一对大晶柱向中心伸出 + 三束斜光。
    private static void JRealmCrystalPillars(Rectangle r, float dx, Vector2 drift, Color mid, Color haze, Color light, float clock)
    {
        var topC = new Vector2(r.X + r.Width * .5f + dx * .4f, r.Y + 6);
        var botC = new Vector2(r.X + r.Width * .5f + dx * .4f, r.Bottom - 6);
        JSolid(topC, 70, JRealmLerp(mid, haze, .5f), spike: true);
        JSolid(botC, 70, JRealmLerp(mid, haze, .4f), spike: true);
        // 三束棱镜斜光。
        for (int i = 0; i < 3; i++)
        {
            var from = topC + new Vector2((i - 1) * 30, 50);
            JLine(from, from + new Vector2((i - 1) * 60, r.Height * .5f), light * (.25f - i * .04f), 3);
        }
    }

    // JRealmDarkOf：把颜色压向更暗（取 RGB 各一半）。局部辅助。
    private static Color JRealmDarkOf(Color c) => new(c.R / 2, c.G / 2, c.B / 2);
}
