using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 短刺仅负责往复运动和像素外观，伤害、真实主槽与目标预算由肉前载荷管理。
public sealed class EarlyGladiusThrust : ModProjectile
{
    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width = Projectile.height = 12;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Melee;
        Projectile.penetrate = 1;
        Projectile.tileCollide = true;
        Projectile.ignoreWater = true;
        Projectile.aiStyle = -1;
        Projectile.timeLeft = EarlySwordRules.For(EarlySwordKind.Gladius).Life;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    public override void AI()
    {
        // 初速确定突刺方向；角度与帧数放在同步的弹体参数中，收势反向时不翻转剑尖。
        if (Projectile.ai[0] == 0f)
            Projectile.ai[1] = Projectile.velocity.SafeNormalize(Vector2.UnitX).ToRotation();
        float age = Projectile.ai[0]++;
        Vector2 axis = Projectile.ai[1].ToRotationVector2();
        int life = EarlySwordRules.For(EarlySwordKind.Gladius).Life;
        float halfSpan = System.Math.Max(1, life - 1) * .5f;
        Projectile.velocity = axis * (EarlySwordRules.GladiusSpeed * (1f - age / halfSpan));
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (Main.dedServ) return false;
        // 第一次 AI 尚未执行时直接使用出生速度，避免首帧默认角度误画。
        Vector2 axis = Projectile.ai[0] == 0f
            ? Projectile.velocity.SafeNormalize(Vector2.UnitX)
            : Projectile.ai[1].ToRotationVector2();
        Vector2 side = new(-axis.Y, axis.X);
        Vector2 center = Projectile.Center - Main.screenPosition;
        float fade = MathHelper.Clamp(Projectile.timeLeft / 4f, 0f, 1f);
        Color outline = new Color(70, 61, 55) * fade;
        Color blade = new Color(187, 186, 171) * fade;
        Color shine = new Color(245, 229, 190) * fade;
        Color grip = new Color(135, 86, 45) * fade;

        // 以两像素硬块构成短剑和护手；源矩形截取白像素，避免整图拉伸成长线。
        for (int i = -4; i <= 4; i++)
        {
            Vector2 point = center + axis * (i * 2);
            DrawBlock(point, i < -2 ? grip : i == 4 ? shine : blade);
            if (i >= -2 && i < 3)
            {
                DrawBlock(point + side * 2, outline);
                DrawBlock(point - side * 2, outline);
            }
        }
        DrawBlock(center - axis * 4 + side * 4, grip);
        DrawBlock(center - axis * 4 - side * 4, grip);
        return false;
    }

    private static void DrawBlock(Vector2 point, Color color)
    {
        Rectangle destination = new((int)System.MathF.Round(point.X) - 1, (int)System.MathF.Round(point.Y) - 1, 2, 2);
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, destination, new Rectangle(0, 0, 1, 1), color);
    }
}

