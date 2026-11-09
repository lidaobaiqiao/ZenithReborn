using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using System.Collections.Generic;

namespace ZenithReborn;

// 界面像素风的唯一规则来源：色板量化、整数对齐、阶梯切角、像素元件贴图、最近邻采样。
// 本类是独立静态类，不参与 SoulUI 的 partial 合并；各绘制基元文件按需调用这里的接口。
// 所有改造都通过 Active 总闸联动：总闸关闭（或专用服务端）时，逐一退回原版平滑行为。
internal static class SoulUIPixel
{
    // 总闸：PixelUI 关闭或专用服务端时，全部像素风改造失效。VfxIsolation.PixelUI 是独立开关，不进 Branches。
    public static bool Active => VfxIsolation.PixelUI && !Main.dedServ;

    // 开启时用最近邻采样，保证像素贴图与硬边光晕不被插值糊掉；关闭时用 tML 默认采样器。
    public static SamplerState Sampler => Active ? SamplerState.PointClamp : Main.DefaultSamplerState;

    // 像素元件贴图缓存：路径 → 纹理；加载失败也缓存 null，避免每帧重试。
    private static readonly Dictionary<string, Texture2D> Sprites = new();
    private const string SpriteRoot = "ZenithReborn/Assets/UI/Pixel/";

    // 取像素元件贴图。专用服务端不加载图形资产，直接返回 null；加载异常吞掉并缓存 null。
    // 调用方一律判空后跳过，绝不能因为缺图抛异常。
    public static Texture2D Sprite(string name)
    {
        if (!Active) return null;
        if (Sprites.TryGetValue(name, out Texture2D cached)) return cached;
        Texture2D texture = null;
        try { texture = ModContent.Request<Texture2D>(SpriteRoot + name, AssetRequestMode.ImmediateLoad).Value; }
        catch { texture = null; }
        Sprites[name] = texture;
        return texture;
    }

    // 面板九宫格底图（生图图集切出的金边深芯方框）；为空时各绘制点退回程序化阶梯切角。
    public static Texture2D Panel => Sprite("Panel");
    // 标题栏横条（金边 + 青色芯，可横向拉伸）。
    public static Texture2D HeaderBar => Sprite("Header");
    // 页脚 / 分隔横条（带中央宝石装饰）。
    public static Texture2D FooterBar => Sprite("Footer");
    // 环形剑徽（透明底，用于标题栏中央与武器页水印）。
    public static Texture2D Emblem => Sprite("Emblem");
    // 可平铺的像素背景纹理（深色颗粒，用于面板内芯，取代纯色填充）。
    public static Texture2D Backdrop => Sprite("Backdrop");

    // 统一像素元件贴图入口（缺图时 Sprite 返回 null，调用方判空后回退程序化绘制）。
    // 贴图决定色板；原 color 只决定明度与 alpha，详见 SkinTint。
    public static Texture2D Frame => Sprite("Frame");
    public static Texture2D Plate => Sprite("Plate");
    public static Texture2D Rule => Sprite("Rule");
    public static Texture2D VeilSprite => Sprite("Veil");
    public static Texture2D GlowSprite => Sprite("Glow");
    public static Texture2D ShardSprite => Sprite("Shard");
    public static Texture2D GlyphAtlas => Sprite("Glyphs");
    public static Texture2D ProgressBar => Sprite("Progress");
    public static Texture2D TabPlate => Sprite("Tab");
    public static Texture2D RingSprite => Sprite("Ring");

    // 贴图决定色板，原 color 只决定明度与 alpha：
    // 暗色/中性色（Quant 后 max(R,G,B)<=180）→ 纯白 tint，仅保留原 alpha；
    // 高饱和亮色（Quant 后 max(R,G,B)>180）→ Quant(c) 归一化 RGB 作为 tint，A 用原 alpha。
    // 总闸关闭时原样返回，保证调用点关闸即回到原行为。
    public static Color SkinTint(Color c)
    {
        if (!Active) return c;
        Color q = Quant(c);
        int max = Math.Max((int)q.R, Math.Max((int)q.G, (int)q.B));
        float a = c.A / 255f;
        if (max > 180)
            return new Color(q.R / 255f, q.G / 255f, q.B / 255f, a);
        return new Color(1f, 1f, 1f, a);
    }

    // 九宫格方框贴图绘制：Frame 自带边框，edge 非空时也不再叠加程序化阶梯描边。
    // Frame 为空或总闸关闭时，严格回退到原有 SteppedBox(r, color, CornerFor(r), edge)。
    public static void FrameBox(Rectangle r, Color color, Color? edge = null)
    {
        Texture2D frame = Frame;
        if (!Active || frame == null)
        {
            SteppedBox(r, color, CornerFor(r), edge);
            return;
        }
        int dstBorder = Math.Clamp(Math.Min(r.Width, r.Height) / 6, 6, 16);
        NinePatchScaled(frame, r, 8, dstBorder, SkinTint(color));
    }

    // 九宫格绘制：四角原样、四边单向拉伸、中心双向拉伸，源与目标共用同一边框宽度。
    // 需要粗颗粒像素时改用 NinePatchScaled，让源图的边框被放大绘制。
    public static void NinePatch(Texture2D tex, Rectangle dest, int border, Color tint)
        => NinePatchScaled(tex, dest, border, border, tint);

    // 带独立源/目标边框宽度的九宫格：源图按 srcBorder 切角，绘制时放大到 dstBorder 屏幕像素。
    // dstBorder 大于 srcBorder 时，配合 PointClamp 最近邻采样，边框会变成粗颗粒硬像素，
    // 而不是把高清生图缩成一条细线——这是让贴图真正"看起来是像素 UI"的关键。
    public static void NinePatchScaled(Texture2D tex, Rectangle dest, int srcBorder, int dstBorder, Color tint)
    {
        if (tex == null || dest.Width <= 0 || dest.Height <= 0) return;
        int sw = tex.Width, sh = tex.Height;
        srcBorder = Math.Max(1, Math.Min(srcBorder, Math.Min(sw / 2, sh / 2)));
        dstBorder = Math.Max(1, Math.Min(dstBorder, Math.Min(dest.Width / 2, dest.Height / 2)));
        int srcMidW = sw - 2 * srcBorder, srcMidH = sh - 2 * srcBorder;
        int midW = dest.Width - 2 * dstBorder, midH = dest.Height - 2 * dstBorder;
        // 目标太小以致放不下四条边时，整图拉伸兜底，避免画出负宽矩形。
        if (midW <= 0 || midH <= 0 || srcMidW <= 0 || srcMidH <= 0)
        {
            Main.spriteBatch.Draw(tex, dest, tint);
            return;
        }
        for (int row = 0; row < 3; row++)
        for (int col = 0; col < 3; col++)
        {
            Rectangle src = new(
                col == 0 ? 0 : col == 1 ? srcBorder : sw - srcBorder,
                row == 0 ? 0 : row == 1 ? srcBorder : sh - srcBorder,
                col == 1 ? srcMidW : srcBorder,
                row == 1 ? srcMidH : srcBorder);
            Rectangle d = new(
                col == 0 ? dest.X : col == 1 ? dest.X + dstBorder : dest.Right - dstBorder,
                row == 0 ? dest.Y : row == 1 ? dest.Y + dstBorder : dest.Bottom - dstBorder,
                col == 1 ? midW : dstBorder,
                row == 1 ? midH : dstBorder);
            Main.spriteBatch.Draw(tex, d, src, tint);
        }
    }

    // 横向三切片拉伸：左右两端原样、中间横向拉伸，用于标题栏 / 分隔条这类固定高度的长条。
    public static void StretchH(Texture2D tex, Rectangle dest, int edge, Color tint)
    {
        if (tex == null || dest.Width <= 0 || dest.Height <= 0) return;
        edge = Math.Max(1, Math.Min(edge, tex.Width / 2));
        int midW = dest.Width - 2 * edge;
        int srcMidW = tex.Width - 2 * edge;
        if (midW <= 0 || srcMidW <= 0)
        {
            Main.spriteBatch.Draw(tex, dest, tint);
            return;
        }
        Main.spriteBatch.Draw(tex, new Rectangle(dest.X, dest.Y, edge, dest.Height),
            new Rectangle(0, 0, edge, tex.Height), tint);
        Main.spriteBatch.Draw(tex, new Rectangle(dest.X + edge, dest.Y, midW, dest.Height),
            new Rectangle(edge, 0, srcMidW, tex.Height), tint);
        Main.spriteBatch.Draw(tex, new Rectangle(dest.Right - edge, dest.Y, edge, dest.Height),
            new Rectangle(tex.Width - edge, 0, edge, tex.Height), tint);
    }

    // 平铺填充：把 tile 纹理逐格铺满目标矩形，边缘格用源矩形裁剪，用于面板内芯的像素颗粒背景。
    // scale 为每个 tile 像素对应的屏幕放大倍数，放大后颗粒更醒目；配合最近邻采样，每格都是硬像素。
    // tile 为空或目标无效时直接跳过。
    public static void TileFill(Texture2D tex, Rectangle dest, Color tint, int scale = 1)
    {
        if (tex == null || dest.Width <= 0 || dest.Height <= 0 || scale < 1) return;
        int tw = tex.Width * scale, th = tex.Height * scale;
        int rows = (dest.Height + th - 1) / th;
        int cols = (dest.Width + tw - 1) / tw;
        for (int ry = 0; ry < rows; ry++)
        for (int cx = 0; cx < cols; cx++)
        {
            int dX = dest.X + cx * tw;
            int dY = dest.Y + ry * th;
            // 边缘格可能超出目标矩形，按剩余逻辑尺寸换算回源像素数并裁剪。
            int logicalW = Math.Min(tw, dest.Right - dX);
            int logicalH = Math.Min(th, dest.Bottom - dY);
            if (logicalW <= 0 || logicalH <= 0) continue;
            int srcW = (logicalW + scale - 1) / scale;
            int srcH = (logicalH + scale - 1) / scale;
            Main.spriteBatch.Draw(tex, new Rectangle(dX, dY, logicalW, logicalH),
                new Rectangle(0, 0, srcW, srcH), tint);
        }
    }

    // 只量化几何底色、光晕颜色等；文字色不要传进来。RGB 每通道吸附到 8 的倍数台阶，Alpha 原样保留。
    // 不改色相、不整体提亮或压暗；总闸关闭时原样返回。
    public static Color Quant(Color c)
    {
        if (!Active) return c;
        return new Color(Step8(c.R), Step8(c.G), Step8(c.B), (int)c.A);
    }

    // 单通道吸附到 0,8,16,…,248；255 也收敛到 248，避免越界。取最近台阶，避免整体偏暗。
    private static int Step8(byte v)
    {
        int stepped = (int)MathF.Round(v / 8f) * 8;
        return Math.Clamp(stepped, 0, 248);
    }

    // 单个界面单位四舍五入到整数；总闸关闭时按原值直接取整，等价于原版直接使用原始坐标。
    public static int Snap(float v) => Active ? (int)MathF.Round(v) : (int)v;

    // 逐分量四舍五入；总闸关闭时原样返回整个向量。
    public static Vector2 Snap(Vector2 v) => Active ? new Vector2(MathF.Round(v.X), MathF.Round(v.Y)) : v;

    // 把最终 DrawString 的缩放量化到 0.5 的整数倍并夹在 [0.5, 2.0]，让字形边缘不落在半像素上。
    // 只用于最终 DrawString 的 scale 参数；不要用它改 MeasureString 的返回值或布局计算。
    public static float SnapScale(float s)
    {
        if (!Active) return s;
        float q = MathF.Round(s * 2f) * 0.5f;
        return Math.Clamp(q, 0.5f, 2f);
    }

    // 像素风阶梯切角矩形：四角按整数台阶切掉方块，逐行画 1px 高的横条。
    // edge 非空时先铺一圈 edge 色的阶梯底、再内缩 2px 盖主色，形成 2px 阶梯硬描边——
    // 粗硬描边是像素 UI 最显著的识别特征，比色板量化更能让观感"一眼是像素"。
    // 不改变传入矩形的尺寸与位置；总闸关闭时退化为整块一次性填充。
    public static void SteppedBox(Rectangle r, Color color, int corner = 3, Color? edge = null)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        if (!Active)
        {
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, r, color);
            return;
        }
        if (edge.HasValue)
        {
            // 描边宽度固定 2px；矩形太小时退化为无描边填充，避免内层被挤没。
            const int bw = 2;
            Rectangle inner = new(r.X + bw, r.Y + bw, r.Width - 2 * bw, r.Height - 2 * bw);
            if (inner.Width <= 0 || inner.Height <= 0)
            {
                FillStepped(r, color, corner);
                return;
            }
            FillStepped(r, edge.Value, corner);
            FillStepped(inner, color, Math.Max(0, corner - bw));
            return;
        }
        FillStepped(r, color, corner);
    }

    // 纯填充：中段整块 + 上下各 corner 行逐行阶梯。不画描边。
    private static void FillStepped(Rectangle r, Color color, int corner)
    {
        // corner 先与 r.Width/2、r.Height/2 取小，再夹到 ≥0。
        corner = Math.Min(corner, Math.Min(r.Width / 2, r.Height / 2));
        if (corner < 0) corner = 0;
        if (corner == 0)
        {
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, r, color);
            return;
        }
        // 中间行不缩，一次性画整块中段。
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,
            new Rectangle(r.X, r.Y + corner, r.Width, r.Height - 2 * corner), color);
        for (int row = 0; row < corner; row++)
        {
            // 第 0 行左右各缩 corner，第 1 行缩 corner-1，…，第 corner-1 行缩 1。
            int inset = corner - row;
            int x = r.X + inset;
            int w = r.Width - 2 * inset;
            // 顶部一行 1px 横条。
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(x, r.Y + row, w, 1), color);
            // 底部对称的一行。
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(x, r.Bottom - 1 - row, w, 1), color);
        }
    }

    // 按矩形尺寸推导切角台阶：小到槽位、大到整块面板都保持同一视觉比例。
    // 下限 3px 保证小元件也有台阶，上限 14px 防止大面板被切掉太多面积。
    public static int CornerFor(Rectangle r) => Math.Clamp(Math.Min(r.Width, r.Height) / 6, 3, 14);

    // 硬边光晕纹理数据：n*n，中心 (n/2-0.5, n/2-0.5)，距离按半尺寸归一化成 d。
    // 先算原版连续曲线 Pow(max(0,1-d), 2.4)，再把曲线值量化到 6 档硬边台阶。
    // 关键：像素数据必须用 `Color.White * alpha`（XNA 连 RGB 一起缩放成灰阶），与原版一致。
    // 若改成 new Color(255,255,255,alpha)，RGB 恒纯白、只有 A 变化，魂域背景两个半径近千像素的
    // 大光晕边缘就不会随 alpha 变暗，整屏铺出一层青色实板盖住剑环。
    public static Color[] SteppedGlow(int n)
    {
        if (n <= 0) return new Color[0];
        Color[] pixels = new Color[n * n];
        float c = n * 0.5f - 0.5f;
        float inv = 2f / n;
        float[] steps = { 0f, 0.05f, 0.15f, 0.32f, 0.58f, 1f };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = x - c, dy = y - c;
            float d = MathF.Sqrt(dx * dx + dy * dy) * inv;
            float curve = MathF.Pow(MathF.Max(0f, 1f - d), 2.4f);
            float alpha = 0f;
            for (int i = 0; i < steps.Length; i++)
                if (MathF.Abs(curve - steps[i]) < MathF.Abs(curve - alpha)) alpha = steps[i];
            pixels[y * n + x] = Color.White * alpha;
        }
        return pixels;
    }

    // 硬边圆形遮罩纹理数据：中心较亮、向外按 6 档硬台阶逐级衰减。距离归一化与 SteppedGlow 一致。
    // 原版是中心不透明、到 0.77 后才渐隐的连续曲线；直接硬边化会让中心 77% 半径恒为满不透明，
    // 再被 scissor 裁成矩形就退化成一整片实色板盖住剑环。这里改成逐级递减，保留台阶感但不糊成板。
    public static Color[] SteppedVeil(int n)
    {
        if (n <= 0) return new Color[0];
        Color[] pixels = new Color[n * n];
        float c = n * 0.5f - 0.5f;
        float inv = 2f / n;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = x - c, dy = y - c;
            float d = MathF.Sqrt(dx * dx + dy * dy) * inv;
            float alpha = d < 0.15f ? 1f : d < 0.32f ? 0.78f : d < 0.50f ? 0.55f :
                          d < 0.68f ? 0.32f : d < 0.85f ? 0.14f : 0f;
            // 同样用 Color.White * alpha 保持与原版一致的 RGB/A 双缩放，避免边缘残留亮边
            pixels[y * n + x] = Color.White * alpha;
        }
        return pixels;
    }
}
