using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 分层插画加载：按 06 JSON 的 key 查 ZenithReborn/Assets/UI/Jiansu/Realms/<key>/ 下的
// Far.png、Mid.png、Near.png、可选 LightMask.png；目录里只有单幅时取 Painting.png。
// 资源所有权说明：
//   - 所有纹理一律经 ModContent.Request（AssetRequestMode.ImmediateLoad）取得，即借用模组内容系统
//     的托管资产——按「借用游戏资产不 Dispose」的口径，这里绝不手动 Dispose 任何 Request 来的纹理；
//   - 本文件自建的只有 jRealmAssetCache 这个「路径 → 纹理引用」的查询缓存，缓存里保存的也是
//     内容系统托管的引用，不在本文件释放；
//   - 设备变化与世界卸载的释放由现有 UnloadJiansuPreview 的清理语义接管（同 jSpike/jDisk 等
//     借用纹理的处理方式），本文件不挂钩 OnWorldUnload 以外的生命周期，也不自行清空内容系统缓存。
public partial class SoulUI
{
    // 素材根路径：与 05 设定集「素材落地」一致。
    private const string JRealmAssetRoot = "ZenithReborn/Assets/UI/Jiansu/Realms/";

    // 查询缓存：路径 → 纹理（含 null，表示确认缺失，避免每帧反复探测）。
    private static readonly Dictionary<string, Texture2D> jRealmAssetCache = new();

    // 一境的分层插画：任何一层可为 null（缺失层回退程序绘制，允许插画层与程序层混排）。
    private readonly record struct JRealmAssetSet(Texture2D Far, Texture2D Mid, Texture2D Near,
        Texture2D LightMask, Texture2D Painting)
    {
        // 是否存在任何可用素材：全缺时整幅走程序画景。
        public bool Any => Far != null || Mid != null || Near != null || Painting != null;
    }

    // 按 key 取一境的分层素材。缺哪层就返回 null，由画景层决定回退。
    private static JRealmAssetSet JRealmLoadAsset(string key)
    {
        if (string.IsNullOrEmpty(key)) return default;
        string dir = JRealmAssetRoot + key + "/";
        Texture2D far = JRealmFetch(dir + "Far");
        Texture2D mid = JRealmFetch(dir + "Mid");
        Texture2D near = JRealmFetch(dir + "Near");
        Texture2D mask = JRealmFetch(dir + "LightMask");
        // 四层分层缺 Far 与 Mid 时尝试单幅 Painting.png。
        Texture2D painting = (far == null && mid == null) ? JRealmFetch(dir + "Painting") : null;
        return new(far, mid, near, mask, painting);
    }

    // 取单张纹理：请求一次即缓存（含失败标记），ImmediateLoad 保证首帧可用。
    private static Texture2D JRealmFetch(string path)
    {
        if (jRealmAssetCache.TryGetValue(path, out var cached)) return cached;
        // 分层插画是可选的。缺失时不要调用 ImmediateLoad：客户端会在异常被捕获前显示致命资源错误。
        if (!ModContent.HasAsset(path))
        {
            jRealmAssetCache[path] = null;
            return null;
        }
        Texture2D tex = null;
        try
        {
            var asset = ModContent.Request<Texture2D>(path, AssetRequestMode.ImmediateLoad);
            tex = asset?.Value;
            // Request 对缺失资产可能抛异常也可能返回空载，两种都记为缺失。
            if (tex != null && tex.IsDisposed) tex = null;
        }
        catch
        {
            tex = null; // 素材未随包提供：正常回退路径，静默记缺失。
        }
        jRealmAssetCache[path] = tex;
        return tex;
    }

    // 画一整幅插画纹理：统一按「画域全屏 + 中心 80% 画域对齐 + 水平位移」绘制（统一镜头平移）。
    // 锚点取纹理中心，按 cover 方式铺满画域并保留画域外的视差余量。
    private static void JRealmDrawPainting(Texture2D tex, Rectangle bounds, float dx, float dy, float alpha)
    {
        if (tex == null || alpha <= 0) return;
        // cover 缩放：铺满画域后按纹理宽高比多裁一点，位移时不露边。
        float scale = Math.Max(bounds.Width / (float)tex.Width, bounds.Height / (float)tex.Height);
        var pos = new Vector2(bounds.Center.X + dx, bounds.Center.Y + dy);
        var origin = new Vector2(tex.Width / 2f, tex.Height / 2f);
        Main.spriteBatch.Draw(tex, pos, null, Color.White * (alpha * jOpacity), 0f, origin, scale, SpriteEffects.None, 0);
    }

    // 原画尺寸比包含 80 px 外扩；只用中心 1600 × 1000 计算镜头。
    private static void JRealmDrawPlate(Texture2D tex, Rectangle bounds, float x, float y, float view, Color tint)
    {
        float zoom = Math.Max(bounds.Width / 1600f, bounds.Height / 1000f) * (1.016f + .018f * view);
        var sourceCenter = new Vector2(tex.Width / 2f, tex.Height / 2f);
        var textureScale = new Vector2(1760f / tex.Width, 1160f / tex.Height) * zoom;
        Main.spriteBatch.Draw(tex, bounds.Center.ToVector2() + new Vector2(x, y) * zoom, null, tint,
            0f, sourceCenter, textureScale, SpriteEffects.None, 0f);
    }

    // 与 G3 原稿相同的左侧读面及底部墨雾。进入纯观境时只撤罩，不叠黑底。
    private static void DrawJRealmShade(Rectangle rect, float alpha)
    {
        if (alpha <= .001f) return;
        foreach (string axis in new[] { "ShadeVertical", "ShadeHorizontal" })
        {
            var tex = JRealmFetch(JRealmAssetRoot + axis);
            if (tex != null) Main.spriteBatch.Draw(tex, rect, Color.White * alpha);
        }
    }

}
