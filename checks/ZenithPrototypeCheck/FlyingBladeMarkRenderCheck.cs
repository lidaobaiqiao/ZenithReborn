using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 固定输入调用原生表现弹幕绘制；两种阶位各画在明暗背景中并直接读回像素。
internal static class FlyingBladeMarkRenderCheck
{
    private static readonly int[] Ages = [0, 2, 5, 8, 11, 14, 17, 18];
    private static readonly Color Dark = new(15, 20, 30);
    private static readonly Color Bright = new(145, 158, 165);

    internal static object Run(GraphicsDevice device, RenderTarget2D target, string root)
    {
        var bursts = new Projectile[4];
        for (int index = 0; index < bursts.Length; index++)
        {
            var projectile = new Projectile();
            projectile.SetDefaults(ModContent.ProjectileType<FlyingBladeMarkBurst>());
            projectile.Center = new Vector2(240 + index % 2 * 480, 124 + index / 2 * 250);
            projectile.ai[1] = index % 2 + 1;
            if (projectile.timeLeft != 18 || projectile.ModProjectile.CanDamage() != false)
                throw new InvalidOperationException("印记表现弹幕寿命或无伤害合同失效");
            bursts[index] = projectile;
        }

        var pixels = new Color[target.Width * target.Height];
        var samples = new List<object>();
        var peaks = new int[bursts.Length];
        foreach (int age in Ages)
        {
            device.SetRenderTarget(target);
            device.Clear(Dark);
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
                DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 250, 960, 250),
                new Rectangle(0, 0, 1, 1), Bright);
            foreach (Projectile projectile in bursts)
            {
                projectile.timeLeft = FlyingBladeMarkBurst.Lifetime - age;
                Color light = Color.White;
                if (projectile.ModProjectile.PreDraw(ref light))
                    throw new InvalidOperationException("印记播放回落到占位贴图");
            }
            Main.spriteBatch.End();
            device.SetRenderTarget(null);
            target.GetData(pixels);

            for (int index = 0; index < bursts.Length; index++)
            {
                int tier = index % 2 + 1;
                int radius = tier == 1 ? 96 : 120;
                int centerX = (int)bursts[index].Center.X;
                int centerY = (int)bursts[index].Center.Y;
                Color background = index < 2 ? Dark : Bright;
                int changed = 0, northReach = 0;
                bool blocks = true;
                for (int y = index / 2 * 250; y < index / 2 * 250 + 250; y++)
                for (int x = index % 2 * 480; x < index % 2 * 480 + 480; x++)
                {
                    Color pixel = pixels[y * target.Width + x];
                    if (pixel == background) continue;
                    changed++;
                    if (Math.Abs(x - centerX) <= 2) northReach = Math.Max(northReach, centerY - y);
                    int cell = (y & ~1) * target.Width + (x & ~1);
                    blocks &= pixel == pixels[cell] && pixel == pixels[cell + 1] &&
                        pixel == pixels[cell + target.Width] && pixel == pixels[cell + target.Width + 1];
                }
                Color center = pixels[centerY * target.Width + centerX];
                if (age < 11) peaks[index] = Math.Max(peaks[index], changed);
                bool valid = age switch
                {
                    0 => changed > 650 && Math.Abs(northReach - radius) <= 2 && center != background,
                    2 => changed > 650 && center != background && Math.Abs(northReach - radius) <= 2,
                    5 or 8 => changed > 350 && center == background && Math.Abs(northReach - radius) <= 2,
                    11 => changed > 40 && changed < peaks[index] && center == background && Math.Abs(northReach - radius) <= 2,
                    14 or 17 => changed is > 40 and < 250 && center == background && Math.Abs(northReach - radius) <= 2,
                    _ => changed == 0
                };
                if (!valid || !blocks)
                    throw new InvalidOperationException($"印记绘制不符，阶位 {tier}，背景 {index / 2}，年龄 {age}，像素 {changed}，北边界 {northReach}，网格 {blocks}");
                samples.Add(new{age,tier,bright=index>=2,changed,northReach,blocks,centerFlash=center!=background});
            }
            using var png = File.Create(Path.Combine(root, $"mark-burst-{age:D2}.png"));
            target.SaveAsPng(png, target.Width, target.Height);
        }
        return new{passed=true,productionPreDraw=true,images=Ages.Length,noDamage=true,samples};
    }
}
