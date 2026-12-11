using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using ReLogic.Graphics;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 在真实图形客户端的主菜单绘制图集样张，不读写角色或世界。
public sealed class InkFontRenderCheck : ModSystem
{
    private const string Title = "铜短剑";
    private const string Seal = "剑宿";
    private const string Body = "伤害 8　暴击 4%　击退 4.5";
    private const string Kai = "列剑为宿，聚星成阵";
    private const string Small = "同心环 · 主星 · 族阶位";
    private static readonly Color Ink = new(236, 229, 211);
    private static readonly Color Mist = new(170, 164, 148);
    private bool ran;

    public override void Load()
    {
        if (!Main.dedServ)
            Main.OnPreDraw += Capture;
    }

    public override void Unload() => Main.OnPreDraw -= Capture;

    private void Capture(GameTime time)
    {
        string root = Environment.GetEnvironmentVariable("ZENITH_INK_FONT_GPU");
        if (ran || string.IsNullOrEmpty(root) || !Main.gameMenu || Main.menuMode != 0)
            return;

        ran = true;
        Directory.CreateDirectory(root);
        GraphicsDevice device = Main.graphics.GraphicsDevice;
        var targets = device.GetRenderTargets();
        var viewport = device.Viewport;
        try
        {
            string[] names = ["InkTitle", "InkBody", "InkKai"];
            var fonts = names.Select(SoulInkFont.Load).ToArray();
            var atlases = names.Select((name, index) =>
            {
                var texture = ModContent.Request<Texture2D>("ZenithReborn/Assets/UI/Ink/" + name).Value;
                return new {name, width=texture.Width, height=texture.Height, format=texture.Format.ToString(),
                    bytes=texture.Width * texture.Height * 4, count=fonts[index].Count, bakeSize=fonts[index].BakeSize};
            }).ToArray();
            int textureBytes = atlases.Sum(atlas => atlas.bytes);
            var frames = new[] {RenderFrame(root, device, 1920, 1080, fonts), RenderFrame(root, device, 640, 720, fonts)};
            bool passed = fonts.All(font => font.Valid) && atlases.All(atlas => atlas.format == nameof(SurfaceFormat.Color))
                && textureBytes <= 16 * 1024 * 1024 && frames.All(frame => frame.Passed);
            string package = Path.Combine(Main.SavePath, "Mods", "ZenithReborn.tmod");
            File.WriteAllText(Path.Combine(root, "gpu.json"), JsonSerializer.Serialize(new
            {
                passed, actualGpu=true, textureBytes, atlases, frames,
                physicalMouseTested=false, worldCombatTested=false, multiplayerTested=false,
                testedPackageSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(package))).ToLowerInvariant()
            }, new JsonSerializerOptions {WriteIndented=true}));
            Environment.ExitCode = passed ? 0 : 1;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(root, "failure.txt"), ex.ToString());
            Environment.ExitCode = 1;
        }
        finally
        {
            device.SetRenderTargets(targets);
            device.Viewport = viewport;
            Main.instance.Exit();
        }
    }

    private static Frame RenderFrame(string root, GraphicsDevice device, int width, int height, SoulInkFont[] fonts)
    {
        using var target = new RenderTarget2D(device, width, height);
        device.SetRenderTarget(target);
        device.Clear(new Color(10, 13, 18));

        SpriteBatch batch = Main.spriteBatch;
        float x = width < 1000 ? 56f : 184f;
        float y = height < 1000 ? 64f : 136f;
        int drawn = 0;
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        try
        {
            drawn += fonts[0].DrawVertical(batch, Title, new Vector2(x + 42, y), y, Ink, 36f, 42f / 36f);
            batch.Draw(TextureAssets.MagicPixel.Value, new Rectangle((int)x + 30, (int)y + 134, 24, 24), new Color(193, 67, 44));
            drawn += fonts[0].DrawVertical(batch, Seal, new Vector2(x + 42, y + 134), y + 134, Ink, 11f, 1f);
            foreach (float size in new[] {30f, 16f, 12f})
            {
                y += 46;
                drawn += fonts[1].Draw(batch, Body, new Vector2(x + 108, y), Ink, size);
            }
            foreach (float size in new[] {21f, 14f, 11f})
            {
                y += 46;
                drawn += fonts[2].Draw(batch, Kai, new Vector2(x + 108, y), Mist, size);
            }
            drawn += fonts[1].Draw(batch, Small, new Vector2(x + 108, y + 66), Mist, 15.5f);
            batch.DrawString(FontAssets.MouseText.Value, Small, new Vector2(x + 108, y + 95), Mist);
        }
        finally
        {
            batch.End();
            device.SetRenderTarget(null);
        }

        string name = $"A-字形-{width}x{height}.png";
        using var output = File.Create(Path.Combine(root, name));
        target.SaveAsPng(output, width, height);
        int expected = Count(Title + Seal + Small) + 3 * (Count(Body) + Count(Kai));
        string missing = Missing(fonts[0], Title + Seal) + Missing(fonts[1], Body + Small) + Missing(fonts[2], Kai);
        return new Frame(name, width, height, drawn, missing, drawn == expected && missing.Length == 0);
    }

    private static int Count(string text) => text.Count(c => !char.IsWhiteSpace(c));

    private static string Missing(SoulInkFont font, string text) =>
        new(text.Where(c => !char.IsWhiteSpace(c) && !font.Has(c)).Distinct().ToArray());

    private sealed record Frame(string Image, int Width, int Height, int Drawn, string Missing, bool Passed);
}
