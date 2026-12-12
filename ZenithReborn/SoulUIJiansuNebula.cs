using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 星云数据纹理和着色器只负责云体内部流动。失败时退回静态底图，不叠两层。
public partial class SoulUI
{
    private static Texture2D jNebulaCloud, jNebulaNoise, jNebulaStars;
    private static Effect jNebulaEffect;
    private static bool jNebulaFailed;

    private static bool DrawJiansuNebula(Vector2 far, Vector2 near, float activity, float density, float awake, Color family, float familyMix, Color line, float lineMix)
    {
        if (jNebulaFailed || Main.dedServ) return false;
        try
        {
            EnsureJiansuNebula();
            if (jNebulaEffect == null) return false;
            jNebulaEffect.Parameters["uTime"]?.SetValue((float)(SkyNow() % 3600d));
            jNebulaEffect.Parameters["uFar"]?.SetValue(far);
            jNebulaEffect.Parameters["uNear"]?.SetValue(near);
            jNebulaEffect.Parameters["uSize"]?.SetValue(new Vector2(Math.Max(1, JWidth), Math.Max(1, JHeight)));
            jNebulaEffect.Parameters["uActivity"]?.SetValue(activity);
            jNebulaEffect.Parameters["uDensity"]?.SetValue(density);
            jNebulaEffect.Parameters["uAwake"]?.SetValue(awake);
            jNebulaEffect.Parameters["uFamily"]?.SetValue(family.ToVector3());
            jNebulaEffect.Parameters["uFamilyMix"]?.SetValue(familyMix);
            jNebulaEffect.Parameters["uLine"]?.SetValue(line.ToVector3());
            jNebulaEffect.Parameters["uLineMix"]?.SetValue(lineMix);
            jNebulaEffect.Parameters["uNoise"]?.SetValue(jNebulaNoise);
            jNebulaEffect.Parameters["uStars"]?.SetValue(jNebulaStars);
            var batch = Main.spriteBatch;
            var fit = Matrix.CreateScale(jView.Scale) * Main.UIScaleMatrix;
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone, jNebulaEffect, fit);
            batch.Draw(jNebulaCloud, new Rectangle(0, 0, JWidth, JHeight), Color.White);
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone, null, fit);
            return true;
        }
        catch (Exception error)
        {
            if (!jNebulaFailed)
            {
                jNebulaFailed = true;
                ModContent.GetInstance<ZenithReborn>().Logger.Warn("剑宿星云退回静态底图：" + error.Message); // 诊断文字不上屏
            }
            RestoreJiansuSkyBatch();
            return false;
        }
    }

    private static void RestoreJiansuSkyBatch()
    {
        var batch = Main.spriteBatch;
        var fit = Matrix.CreateScale(jView.Scale) * Main.UIScaleMatrix;
        try { batch.End(); } catch (InvalidOperationException) { }
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, fit);
    }

    private static void EnsureJiansuNebula()
    {
        var device = Main.graphics.GraphicsDevice;
        if (jNebulaCloud == null || jNebulaCloud.IsDisposed) jNebulaCloud = MakeJiansuCloud(device);
        if (jNebulaNoise == null || jNebulaNoise.IsDisposed) jNebulaNoise = MakeJiansuNoise(device);
        if (jNebulaStars == null || jNebulaStars.IsDisposed) jNebulaStars = MakeJiansuFarStars(device);
        if (jNebulaEffect != null && !jNebulaEffect.IsDisposed) return;
        jNebulaEffect = ModContent.Request<Effect>("ZenithReborn/Assets/Effects/ZRJiansuNebula", AssetRequestMode.ImmediateLoad).Value.Clone();
    }

    private static void DisposeJiansuNebula()
    {
        jNebulaCloud?.Dispose();
        jNebulaNoise?.Dispose();
        jNebulaStars?.Dispose();
        jNebulaEffect?.Dispose();
        jNebulaCloud = jNebulaNoise = jNebulaStars = null;
        jNebulaEffect = null;
    }

    private static Texture2D MakeJiansuCloud(GraphicsDevice device)
    {
        const int width = 960, height = 540;
        var pixels = new Color[width * height];
        static float Axis(float u) => .84f - .77f * u + .082f * MathF.Sin(8 * u + 1.7f);
        for (int x = 0; x < width; x++)
        {
            float u = x / (float)width, axis = Axis(u);
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)height;
                float warp = JNoise(u * 7, v * 5) - .5f;
                float d = v - axis + warp * .19f;
                float grain = JNoise(u * 87, v * 58) * .18f + JNoise(u * 218, v * 132) * .10f;
                float cloud = JNoise(u * 13 + 2 * warp, v * 9 + 2) * .43f + JNoise(u * 37, v * 21) * .29f + grain;
                float lane = d + .082f * (JNoise(u * 28, v * 12) - .5f) + .025f;
                float dust = 1 - .83f / (1 + lane * lane * 1350);
                float light = cloud * cloud * dust / (1 + d * d * 34);
                float edge = JUnit(1 - MathF.Abs(u - .5f) * 1.7f);
                float violet = JNoise(u * 4, v * 3);
                float veil = (.3f + edge) * (.45f + cloud) / (1 + d * d * 6);
                pixels[y * width + x] = new Color(
                    (int)(3 + veil * (5 + violet * 7) + light * (36 + violet * 38)),
                    (int)(6 + veil * 11 + light * (90 - violet * 37)),
                    (int)(14 + veil * 24 + light * 98),
                    (int)(JNoise(u * 51 + 4, v * 29) * 255));
            }
        }
        var texture = new Texture2D(device, width, height, false, SurfaceFormat.Color);
        texture.SetData(pixels);
        return texture;
    }

    private static Texture2D MakeJiansuNoise(GraphicsDevice device)
    {
        const int side = 256;
        var pixels = new Color[side * side];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float u = x / (float)side, v = y / (float)side;
                pixels[y * side + x] = new Color(WrapNoise(u * 32, v * 32), WrapNoise(u * 15 + 9, v * 15 + 4), 0f, 1f);
            }
        var texture = new Texture2D(device, side, side, false, SurfaceFormat.Color);
        texture.SetData(pixels);
        return texture;
    }

    private static float WrapNoise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float u = x - ix, v = y - iy;
        u = u * u * (3 - 2 * u);
        v = v * v * (3 - 2 * v);
        float Sample(int px, int py) => JNoisePoint(px & 31, py & 31);
        return MathHelper.Lerp(MathHelper.Lerp(Sample(ix, iy), Sample(ix + 1, iy), u),
            MathHelper.Lerp(Sample(ix, iy + 1), Sample(ix + 1, iy + 1), u), v);
    }

    private static Texture2D MakeJiansuFarStars(GraphicsDevice device)
    {
        const int width = 960, height = 540;
        var pixels = new Color[width * height];
        var random = new Random(1927);
        static float Axis(float u) => .84f - .77f * u + .082f * MathF.Sin(8 * u + 1.7f);
        for (int i = 0; i < 22000; i++)
        {
            float u = random.NextSingle();
            float v = i < 2400 ? random.NextSingle() :
                Axis(u) + (random.NextSingle() + random.NextSingle() + random.NextSingle() - 1.5f) * .23f;
            if (v < 0 || v >= 1) continue;
            int index = (int)(v * height) * width + (int)(u * width);
            float strength = random.NextSingle();
            float alpha = (.016f + .29f * strength * strength * strength * strength) * (.22f + .85f * JNoise(u * 23, v * 14));
            Color tint = i % 6 == 0 ? JStarlight : new Color(166, 204, 251);
            byte cover = (byte)Math.Clamp(alpha * 255, 0, 255);
            if (pixels[index].A >= cover) continue;
            pixels[index] = new Color(tint.R, tint.G, tint.B, cover);
        }
        var texture = new Texture2D(device, width, height, false, SurfaceFormat.Color);
        texture.SetData(pixels);
        return texture;
    }
}
