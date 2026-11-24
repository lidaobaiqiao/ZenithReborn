using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 回刃沿出生方向补击玩家与首击点之间的敌人，距离由出生参数锁定。
public sealed class EarlyScimitarReturn : ModProjectile
{
    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width = Projectile.height = 14;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Melee;
        Projectile.penetrate = -1;
        Projectile.tileCollide = true;
        Projectile.ignoreWater = true;
        Projectile.aiStyle = -1;
        Projectile.timeLeft = EarlySwordRules.For(EarlySwordKind.Scimitar).Life;
    }

    public override void AI()
    {
        if (Projectile.ai[0] <= 0f)
        {
            // 引擎本次更新仍可能处理位移，退场前清掉上一帧速度。
            Projectile.velocity = Vector2.Zero;
            Projectile.Kill();
            return;
        }

        float step = Math.Min(EarlySwordRules.ScimitarSpeed, Projectile.ai[0]);
        Projectile.velocity = Projectile.velocity.SafeNormalize(Vector2.UnitX) * step;
        Projectile.ai[0] -= step;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (Main.dedServ) return false;
        Vector2 center = Projectile.Center - Main.screenPosition;
        Vector2 forward = Projectile.velocity.SafeNormalize(Vector2.UnitX);
        Vector2 side = new(-forward.Y, forward.X);
        for (int i = -4; i <= 4; i++)
        {
            Vector2 point = center + side * (i * 2f) - forward * Math.Abs(i);
            DrawBlock(point, Math.Abs(i) < 3 ? new Color(255, 233, 170) : new Color(224, 158, 92));
            DrawBlock(point - forward * 4f, new Color(197, 106, 59) * .65f);
        }
        return false;
    }

    private static void DrawBlock(Vector2 point, Color color)
    {
        var destination = new Rectangle((int)MathF.Round(point.X) - 1, (int)MathF.Round(point.Y) - 1, 2, 2);
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, destination, new Rectangle(0, 0, 1, 1), color);
    }
}
