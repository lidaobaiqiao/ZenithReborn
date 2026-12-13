using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 环境页的程序画景备位：月景、远山、近景、特征物四层静态底景。
// 现行环境页的景物由画景组（SoulUIJiansuRealmArt*）在 DrawJBook 里铺满全屏，本文件平时不参与绘制；
// 只在需要核对「没有画景组时页面是否成立」时调用 DrawJEnvScene。全部用现有绘图原语，
// 固定控制点插值，不逐帧遍历屏幕像素、不随机生成山体、不建 RenderTarget。
public partial class SoulUI
{
    // 每境的固定山脊控制点种子：由 ID 派生，形变只在更换环境时发生，同境稳定。
    private static float JEnvSeed(E id) => (int)id * 0.6180339f % 1f;

    // 静态兜底底景：月、远山、近景、特征物。供主文件在 ReadJRealmShot 之外调用；
    // 带权重的版本由 DrawJEnvScene 使用，画景组未接入时页面靠它不至于空上半屏。
    private static void DrawJEnvFallback(Rectangle area, SwordEnvironment id) =>
        DrawJEnvFallback(area, id, 0f, 1f, default);

    private static void DrawJEnvFallback(Rectangle area, E id, float shift, float alpha, JRealmShot shot)
    {
        if (alpha <= .002f || area.Width < 8 || id == E.None) return;
        Color tint = EnvironmentRules.Color(id);
        var batch = Main.spriteBatch;
        // 暗底：低饱和度按本境色染色，压住整块画景区。
        batch.Draw(TextureAssets.MagicPixel.Value, area, new Rectangle(0, 0, 1, 1),
            (Color.Lerp(JNight, tint * .16f, .35f)) * alpha);
        float w = area.Width, h = area.Height, cx = area.X, cy = area.Y;
        float seed = JEnvSeed(id);
        // 下缘向背景渐隐由暗底自身承担，不再补渐变。
        // 第一层：月亮（月心在 66%,34%，月径约内容高 19%）。浏览换境时月面只随本层位移 4px。
        var moon = new Vector2(cx + w * .66f + shift * (int)Jpx(4) / 22f, cy + h * .34f);
        float moonR = h * .19f;
        JHalo(moon, (int)(moonR * 1.7f), tint * (.10f * alpha));
        JSolid(moon, moonR, new Color(228, 226, 212) * (.42f * alpha));
        JSolid(moon, moonR * .88f, new Color(238, 236, 224) * (.30f * alpha));
        // 第二层：远山。固定控制点插值（种子驱动峰位），首尾接暗底。
        JEnvRidge(area, seed, h * .52f, tint * (.22f * alpha), shift * (int)Jpx(8) / 22f, true);
        // 第三层：近景。更高更深色，位移更大（24px 量级的一半，兜底不抢画景组的错速）。
        JEnvRidge(area, seed * 1.7f + .13f, h * .74f, tint * (.34f * alpha), shift * (int)Jpx(24) / 22f, false);
        // 第四层：特征物剪影。第一轮复用六类，按 ID 分组挑一类，低亮放在山线之上。
        DrawJEnvFeature(id, area, tint, alpha, seed, shot);
    }

    // 一条山脊：固定 9 个控制点，按种子抬落，竖条逐块画（每块约 8 画布像素宽，不逐像素）。
    private static void JEnvRidge(Rectangle area, float seed, float baseLine, Color color, float shift, bool far)
    {
        const int points = 9;
        Span<float> heights = stackalloc float[points];
        for (int i = 0; i < points; i++)
        {
            // 由种子与列号派生的固定波形：同一境每次一致，跨境肉眼可辨。
            float t = i / (float)(points - 1);
            float wave = MathF.Sin((seed * 17f + i * 2.39996f) % MathHelper.TwoPi);
            heights[i] = baseLine + wave * area.Height * (far ? .10f : .16f) * (1f - MathF.Abs(t - .5f) * .6f);
        }
        int step = 8;
        for (int x = 0; x < area.Width; x += step)
        {
            float t = x / (float)area.Width * (points - 1);
            int i = Math.Min(points - 2, (int)t);
            float y = MathHelper.Lerp(heights[i], heights[i + 1], t - i);
            // 首尾接暗底：两端往下压到底。
            float edge = Math.Min(1f, Math.Min(x, area.Width - x) / (area.Width * .12f));
            float top = area.Y + MathHelper.Lerp(area.Height * .92f, y, edge);
            // 竖条从山线画到画景下缘；随层位移，遮罩锁在画框边缘（左右各裁一条）。
            float px = area.X + x + shift;
            if (px < area.X - step || px > area.Right) continue;
            int drawW = Math.Min(step, (int)(area.Right - px));
            if (drawW <= 0) continue;
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,
                new Rectangle((int)px, (int)top, drawW, (int)(area.Bottom - top)),
                new Rectangle(0, 0, 1, 1), color);
        }
    }

    // 特征物：第一轮六类剪影，低亮画在近景之上，强度压在文字以下。
    private static void DrawJEnvFeature(E id, Rectangle area, Color tint, float alpha, float seed, JRealmShot shot)
    {
        float cx = area.X + area.Width * (.30f + seed * .18f);
        float ground = area.Y + area.Height * .78f;
        float s = area.Height;
        switch ((int)id)
        {
            case 1 or 11 or 12 or 14: // 松林 / 阔叶冠 / 藤蔓 / 冷蓝伞盖：统一用尖树与圆冠两类
                for (int i = 0; i < 5; i++)
                {
                    float x = cx + i * s * .07f;
                    float top = ground - s * (.16f + (i % 3) * .05f);
                    JLine(x, ground, x, top, tint * (.5f * alpha), 2);
                    JSolid(new(x, top + s * .02f), s * .045f, tint * (.4f * alpha), spike: true);
                }
                break;
            case 2 or 3 or 9: // 钟乳石 / 晶簇 / 砂岩拱：倒尖与晶点
                for (int i = 0; i < 4; i++)
                {
                    float x = cx + i * s * .09f;
                    float bottom = area.Y + s * (.30f + (i % 2) * .08f);
                    JLine(x, area.Y, x, bottom, tint * (.4f * alpha), 3);
                    JSolid(new(x, bottom), s * .02f, tint * (.55f * alpha));
                }
                break;
            case 4: // 地狱：熔岩横带与黑色火山尖峰
                Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,
                    new Rectangle(area.X, (int)ground, area.Width, (int)(s * .05f)),
                    new Rectangle(0, 0, 1, 1), new Color(255, 120, 50) * (.30f * alpha));
                JSolid(new(cx + s * .1f, ground + s * .05f), s * .12f, tint * (.45f * alpha), spike: true);
                break;
            case 5: // 太空：弧形地平线与疏星
                JRing(new(area.Center.X, area.Bottom + s * .9f), s * 1.1f, tint * (.3f * alpha), 48);
                for (int i = 0; i < 7; i++)
                {
                    float x = area.X + (seed * 13f + i * .618f) % 1f * area.Width;
                    float y = area.Y + (seed * 7f + i * .382f) % .5f * area.Height;
                    JSolid(new(x, y), 1.6f, JInk * (.5f * alpha));
                }
                break;
            case 6 or 7: // 雪原 / 冰雪：雪山折面
                for (int i = 0; i < 3; i++)
                {
                    float x = cx + i * s * .14f;
                    JLine(x - s * .07f, ground, x, ground - s * (.18f + i * .04f), tint * (.5f * alpha), 3);
                    JLine(x, ground - s * (.18f + i * .04f), x + s * .07f, ground, tint * (.5f * alpha), 3);
                }
                break;
            case 8 or 10: // 沙漠：连绵沙丘；海洋：月下短横水光
                for (int i = 0; i < 4; i++)
                {
                    float x = cx - s * .2f + i * s * .11f;
                    JLine(x, ground + i * s * .03f, x + s * .1f, ground + i * s * .03f - s * .02f,
                        tint * (.45f * alpha), 2);
                }
                if (id == E.Ocean)
                    for (int i = 0; i < 3; i++)
                    {
                        float x = area.X + area.Width * .58f + i * s * .05f;
                        JLine(x, ground + s * .06f + i * s * .03f, x + s * .08f,
                            ground + s * .06f + i * s * .03f, tint * (.6f * alpha), 2);
                    }
                break;
            case 13 or 21: // 丛林神庙 / 地牢：阶梯金字塔与尖顶城墙
                for (int i = 0; i < 4; i++)
                {
                    float width = s * (.16f - i * .03f);
                    float y = ground - i * s * .045f;
                    Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,
                        new Rectangle((int)(cx - width / 2), (int)y, (int)width, (int)(s * .045f)),
                        new Rectangle(0, 0, 1, 1), tint * (.4f * alpha));
                }
                break;
            default: // 15–20：裂谷 / 脉络 / 晶塔——竖向裂谷两道与一枚晶点
                JLine(cx - s * .08f, ground, cx - s * .02f, area.Y + s * .3f, tint * (.4f * alpha), 3);
                JLine(cx + s * .06f, ground, cx + s * .12f, area.Y + s * .34f, tint * (.4f * alpha), 3);
                JSolid(new(cx + s * .02f, area.Y + s * .32f), s * .025f, tint * (.6f * alpha));
                break;
        }
    }
}
