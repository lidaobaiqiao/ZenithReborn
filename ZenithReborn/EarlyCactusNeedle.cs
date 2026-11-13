using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 仙人掌短距棘刺只负责直线弹体和硬像素外观；来源、原目标排除与同步交给EarlySwordPayload。
public class EarlyCactusNeedle : ModProjectile
{
    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width = Projectile.height = 6;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Melee;
        Projectile.penetrate = 1;
        Projectile.tileCollide = true;
        Projectile.ignoreWater = true;
        Projectile.aiStyle = -1;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
        // 生成入口按共享速度赋值；弹体不改速度，寿命也从同一组规则推导。
        Projectile.timeLeft = Math.Max(1, (int)MathF.Ceiling(EarlySwordRules.NeedleRange / EarlySwordRules.NeedleSpeed));
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (Main.dedServ) return false;
        Vector2 axis = Projectile.velocity.SafeNormalize(Vector2.UnitX);
        Vector2 side = new(-axis.Y, axis.X);
        Vector2 center = Projectile.Center - Main.screenPosition;
        Color root = new(43, 101, 50);
        Color body = new(78, 145, 60);
        Color tip = new(188, 224, 124);

        // 不旋转贴图：沿速度排布整数落点的2像素块，短宽根部收成朝前的浅亮尖端。
        // 主轴长10像素；各块保持不透明硬边，不借用界面绘制状态或材质管线。
        for (int x = -4; x <= 4; x += 2)
        {
            Color color = x < 0 ? root : x < 4 ? body : tip;
            Block(center + axis * x, color);
            if (x >= 0) continue;
            Block(center + axis * x + side * 2, root);
            Block(center + axis * x - side * 2, root);
        }
        return false;
    }

    private static void Block(Vector2 center, Color color)
    {
        var rect = new Rectangle((int)MathF.Round(center.X) - 1, (int)MathF.Round(center.Y) - 1, 2, 2);
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, rect, color);
    }
}
