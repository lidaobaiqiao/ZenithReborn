using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace ZenithReborn;

// 飞刃接触和印记爆发共用界面色板与 2×2 像素格，保持在当前原版绘制批次。
internal static class FlyingBladePixels
{
    private const int Pixel = 2;
    internal static readonly Color White = new(242, 240, 230);
    internal static readonly Color Cool = new(116, 224, 244);
    internal static readonly Color Warm = new(240, 223, 174);
    internal static readonly Color Gold = new(206, 187, 143);

    internal static void Stamp(Vector2 center, int size, Color color)
    {
        int x = (int)MathF.Floor((center.X - size / 2f) / Pixel) * Pixel;
        int y = (int)MathF.Floor((center.Y - size / 2f) / Pixel) * Pixel;
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(x, y, size, size),
            new Rectangle(0, 0, 1, 1), color);
    }
}
