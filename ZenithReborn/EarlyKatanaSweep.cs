using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 横斩从首次命中处向外扫过，绘制和碰撞共用同一段扫掠角度。
public sealed class EarlyKatanaSweep : ModProjectile
{
    private const int Samples = 4;
    private const float HalfArc = 1.25f;
    private const float EdgeWidth = 10f;
    private static EarlySwordRule Rule => EarlySwordRules.For(EarlySwordKind.Katana);
    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width = Projectile.height = 2;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Melee;
        Projectile.penetrate = -1;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.aiStyle = -1;
        Projectile.timeLeft = Rule.Life;
    }

    public override bool ShouldUpdatePosition() => false;
    public override void AI() => Projectile.ai[1]++;

    private Vector2 Axis(int sample)
    {
        float age = Math.Max(0, Projectile.ai[1] - 1 + sample / (float)Samples);
        float progress = Math.Clamp(age / Rule.Life, 0f, 1f);
        return (Projectile.ai[0] + MathHelper.Lerp(-HalfArc, HalfArc, progress)).ToRotationVector2();
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        Vector2 origin = Projectile.Center;
        for (int sample = 0; sample <= Samples; sample++)
        {
            float distance = 0f;
            if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                origin, origin + Axis(sample) * Rule.Range, EdgeWidth, ref distance))
                return Collision.CanHitLine(origin, 1, 1, targetHitbox.TopLeft(), targetHitbox.Width, targetHitbox.Height);
        }
        return false;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (Main.dedServ) return false;
        Vector2 origin = Projectile.Center - Main.screenPosition;
        float fade = Math.Clamp(Projectile.timeLeft / 3f, 0f, 1f);
        var pixel = new Rectangle(0, 0, 1, 1);
        for (int sample = 0; sample <= Samples; sample++)
        {
            Vector2 axis = Axis(sample);
            float weight = (sample + 1f) / (Samples + 1f);
            Color edge = new Color(143, 202, 233) * (fade * weight);
            for (float radius = Rule.Range - 20f; radius <= Rule.Range; radius += 4f)
            {
                Vector2 point = origin + axis * radius;
                Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,
                    new Rectangle((int)MathF.Round(point.X) - 2, (int)MathF.Round(point.Y) - 2, 4, 4), pixel, edge);
            }
        }
        Vector2 edgeAxis = Axis(Samples);
        for (float radius = 8f; radius <= Rule.Range; radius += 2f)
        {
            Vector2 point = origin + edgeAxis * radius;
            Color color = new Color(244, 250, 255) * (fade * (0.25f + 0.75f * radius / Rule.Range));
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,
                new Rectangle((int)MathF.Round(point.X) - 1, (int)MathF.Round(point.Y) - 1, 2, 2), pixel, color);
        }
        return false;
    }
}
