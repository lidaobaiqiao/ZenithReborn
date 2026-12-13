using System;
using Microsoft.Xna.Framework;
using Terraria;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 画景的动效层：静置微动粒子（萤火/雪/火星/孢子/水光/尘）与初见 1.12 秒分镜。
// 粒子用固定种子伪随机按 Clock 采样瞬时位置，不保存逐帧状态、不遍历屏幕像素。
// 名称浮出（分镜 0.8–1）由 G3 功能组绘制，这里只画景。
public partial class SoulUI
{
    // 粒子风格：按境分组，决定形状与运动方式。
    private const int JRealmFxFirefly = 0,   // 萤火/浮光：缓慢横移+上下漂。
        JRealmFxSnow = 1,                    // 雪/霜粒：斜向缓降。
        JRealmFxEmber = 2,                   // 火星/热尘：向上飘升。
        JRealmFxSpore = 3,                   // 孢子/花粉：弧线浮起。
        JRealmFxDust = 4,                    // 暖尘下沉：光束边缘明灭。
        JRealmFxRain = 5,                    // 细雨斜落。
        JRealmFxSparkle = 6;                 // 冷光游走/流光。

    // 每境的粒子风格与数量（六幅重点境完整，其余共用同类）。
    private static int JRealmFxStyle(E id) => id switch
    {
        E.Forest or E.Hallow or E.Ocean => JRealmFxFirefly,
        E.Snow or E.Ice => JRealmFxSnow,
        E.Underworld => JRealmFxEmber,
        E.GlowingMushroom or E.UndergroundJungle => JRealmFxSpore,
        E.Underground or E.UndergroundDesert or E.UndergroundCorruption or E.UndergroundHallow => JRealmFxDust,
        E.Jungle => JRealmFxRain,
        _ => JRealmFxSparkle,
    };

    // 固定种子的哈希伪随机：把序号与时钟散列到 0..1，同种子同刻结果一致（无逐帧状态）。
    private static float JRealmHash(float seed, float salt)
    {
        float x = MathF.Sin(seed * 127.1f + salt * 311.7f) * 43758.5453f;
        return x - MathF.Floor(x);
    }

    // 静置微动粒子：每境一个动作，强度压在文字以下。clock==0 时不画（静止终态由构图层保证）。
    private static void JRealmDrawMotion(E id, Rectangle bounds, float clock, Color haze, Color light,
        Vector2 drift, float dim, bool owned)
    {
        if (clock <= 0 || !owned) return; // 动效关闭或未收集时不播微动。
        int style = JRealmFxStyle(id);
        int count = 14; // 最多 14 个粒子，成本低。
        for (int i = 0; i < count; i++)
        {
            float seed = i * 7.13f;
            // 每个粒子占一个独立的相位窗口，位置在画域内循环。
            float tx = (JRealmHash(seed, 1) + clock * JRealmFxSpeedX(style, i) * .01f) % 1f;
            if (tx < 0) tx += 1f;
            float ty = (JRealmHash(seed, 2) + clock * JRealmFxSpeedY(style, i) * .01f) % 1f;
            if (ty < 0) ty += 1f;
            var at = new Vector2(bounds.X + tx * bounds.Width, bounds.Y + ty * bounds.Height) + drift * .2f;
            // 亮度呼吸：不同粒子不同相位，±6% 量级。
            float tw = .55f + .45f * MathF.Sin(clock * (1.1f + JRealmHash(seed, 3)) + i * 2.2f);
            float a = tw * .5f * (1 - dim);
            switch (style)
            {
                case JRealmFxEmber: // 火星：小暖点，向上已含在速度里。
                    JSolid(at, 1.3f + JRealmHash(seed, 4) * .8f, new Color(255, 170, 90) * a);
                    break;
                case JRealmFxSnow: // 雪/霜粒：冷白小点。
                    JSolid(at, 1.2f + JRealmHash(seed, 4) * .9f, Color.Lerp(Color.White, haze, .3f) * a);
                    break;
                case JRealmFxSpore: // 孢子：冷蓝光点带极小光晕。
                    JSolid(at, 1.6f, light * a);
                    JHalo(at, 5, light * (a * .4f));
                    break;
                case JRealmFxRain: // 细雨：短斜线。
                    JLine(at, at + new Vector2(-2.5f, 9), haze * (a * .8f), 1.1f);
                    break;
                case JRealmFxDust: // 暖尘：金点缓沉。
                    JSolid(at, 1.1f, new Color(255, 226, 160) * (a * .7f));
                    break;
                case JRealmFxSparkle: // 冷光游走：细菱形。
                    JDiamond(at, 1.4f + JRealmHash(seed, 4), light * (a * .8f));
                    break;
                default: // 萤火：暖黄光点 + 小晕。
                    JSolid(at, 1.5f, new Color(255, 224, 148) * a);
                    JHalo(at, 7, new Color(255, 224, 148) * (a * .35f));
                    break;
            }
        }
        // 境内专属的第二动作：六幅重点境各自补一笔（其他境略过）。
        switch (id)
        {
            case E.Forest: // 飘叶慢：两片慢速下落的小叶。
                for (int i = 0; i < 2; i++)
                {
                    float ph = ((clock * .06f + i * .5f) % 1f);
                    var at = new Vector2(bounds.X + bounds.Width * (.3f + i * .2f + MathF.Sin(clock * .7f + i) * 12f),
                        bounds.Y + bounds.Height * (.2f + ph * .6f));
                    JLine(at, at + new Vector2(3, 1.6f), JRealmLerp(haze, new Color(146, 206, 182), .4f) * .5f, 2.4f);
                }
                break;
            case E.Underworld: // 熔流从上往下：火瀑处的下落亮线段循环。
            {
                float ph = (clock * .5f) % 1f;
                float fx = bounds.X + bounds.Width * .8f;
                JLine(fx, bounds.Y + bounds.Height * (.1f + ph * .5f), fx, bounds.Y + bounds.Height * (.16f + ph * .5f),
                    light * (.5f * (1 - ph * .3f)), 4);
                break;
            }
            case E.Hallow: // 花瓣斜落：两片粉瓣。
                for (int i = 0; i < 2; i++)
                {
                    float ph = ((clock * .045f + i * .45f) % 1f);
                    var at = new Vector2(bounds.X + bounds.Width * (.5f + i * .14f + ph * .08f),
                        bounds.Y + bounds.Height * (.22f + ph * .55f));
                    JLine(at, at + new Vector2(2.6f, 1.2f), new Color(241, 174, 205) * .6f, 2.2f);
                }
                break;
            case E.GlowingMushroom: // 主伞与远伞错峰呼吸：远伞光晕明灭。
            {
                float ph = .5f + .5f * MathF.Sin(clock * .9f + 1.4f);
                JHalo(new(bounds.X + bounds.Width * .38f, bounds.Y + bounds.Height * .66f),
                    (int)(16 + 5 * ph), light * (.12f + ph * .1f));
                break;
            }
        }
    }

    // 粒子风格对应的速度因子（横向/纵向，单位 %画域每秒的百分之一）：决定漂移方向感。
    private static float JRealmFxSpeedX(int style, int i) => style switch
    {
        JRealmFxRain => -1.6f + (i % 3) * .2f,
        JRealmFxDust => .3f + (i % 2) * .15f,
        JRealmFxEmber => .6f + (i % 3) * .2f,
        JRealmFxSpore => 1.1f + (i % 3) * .3f,
        JRealmFxSnow => .9f + (i % 3) * .25f,
        _ => .8f + (i % 3) * .3f,
    };

    private static float JRealmFxSpeedY(int style, int i) => style switch
    {
        JRealmFxEmber => -1.4f - (i % 2) * .4f, // 火星向上。
        JRealmFxSpore => -.9f - (i % 2) * .3f,  // 孢子上浮。
        JRealmFxDust => .7f + (i % 2) * .25f,   // 暖尘下沉。
        JRealmFxSnow => 1.3f + (i % 3) * .3f,   // 雪缓降。
        JRealmFxRain => 5.5f + (i % 3) * .8f,   // 雨快落。
        _ => .4f + (i % 3) * .2f,               // 萤火近悬停。
    };


    // 原画中的月光倒影与熔流才是光源，不再在空旷处画一根代表水面或极光的线。
    private static void JRealmDrawSurfaceLight(E id, Rectangle bounds, float view, float clock, Color light, float presence)
    {
        if (clock <= 0f || id is not (E.Ocean or E.Underworld)) return;
        bool sea = id == E.Ocean;
        var ink = sea ? Color.Lerp(light, new Color(169, 225, 243), .38f) : new Color(255, 172, 92);
        float xCenter = sea ? .67f : .70f;
        float count = sea ? 29 : 19;
        for (int i = 0; i < count; i++)
        {
            float depth = JRealmHash(i + 1, 9);
            float t = (clock * (.17f + .13f * depth) + JRealmHash(i, 8)) % 1f;
            float x = xCenter + (JRealmHash(i, 14) - .5f) * (.024f + depth * (sea ? .12f : .24f));
            float y = (sea ? .609f : .613f) + depth * (sea ? .15f : .125f);
            var start = JRealmPoint(bounds, view, x - .006f * t, y);
            var end = JRealmPoint(bounds, view, x + (.004f + depth * .014f) * (.6f + t), y);
            float pulse = MathF.Sin(MathHelper.Pi * t);
            JLine(start, end, ink * (presence * pulse * pulse * (sea ? .13f : .16f)), Math.Max(1f, Jpx(1.8f)));
        }
    }

    // 先让景色藏在雾里，再从主光处透出，前景随后跟上；标题最后由读面浮现。
    private static (float Beam, float Mist, float Front) JRealmRevealSplit(float reveal)
    {
        if (reveal >= 1f) return (0f, 0f, 1f);
        float beam = JMove(reveal / .23f) * (1f - JMove((reveal - .25f) / .48f));
        float mist = 1f - JMove((reveal - .13f) / .57f);
        float front = JMove((reveal - .43f) / .40f);
        return (beam, mist, front);
    }

    private static void JRealmDrawReveal(Rectangle bounds, Vector2 focus, float reveal, Color light, Color haze)
    {
        var (beam, mist, _) = JRealmRevealSplit(reveal);
        // 复用游戏的软光纹理。整个过程无硬边遮罩，也不闪白。
        float h = Math.Min(bounds.Height, bounds.Width);
        if (mist > .001f)
        {
            var ink = Color.Lerp(JNight, haze, .16f);
            JBox(bounds.X, bounds.Y, bounds.Width, bounds.Height, ink * (.41f * mist));
            JHalo(new(bounds.X + bounds.Width * (.19f - .10f * (1 - mist)), focus.Y + h * .13f),
                (int)(h * .62f), haze * (.13f * mist));
            JHalo(new(bounds.X + bounds.Width * (.92f + .12f * (1 - mist)), focus.Y + h * .22f),
                (int)(h * .55f), haze * (.12f * mist));
        }
        if (beam > .001f)
        {
            JHalo(focus, (int)(h * (.12f + reveal * .12f)), light * (.31f * beam));
            JHalo(focus, (int)(h * .52f), light * (.13f * beam));
        }
    }
}
