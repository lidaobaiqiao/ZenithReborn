using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 两道斩线锁定相同落点，依次出锋；第一道和第二道共同使用生成时的敌人主体预算。
public sealed class EarlyMuramasaCross : ModProjectile
{
    private static EarlySwordRule Rule => EarlySwordRules.For(EarlySwordKind.Muramasa);
    private const float EdgeWidth = 9f;
    private int Age => (int)Projectile.ai[1];

    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width = Projectile.height = 2;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Melee;
        Projectile.penetrate = -1;
        Projectile.timeLeft = Rule.Life;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.aiStyle = -1;
    }

    public override bool ShouldUpdatePosition() => false;
    public override void AI() => Projectile.ai[1]++;
    public override bool? CanDamage() => Cutting(EarlySwordRules.MuramasaFirstCut) || Cutting(EarlySwordRules.MuramasaSecondCut);

    private bool Cutting(int start) => Age >= start && Age < start + EarlySwordRules.MuramasaCutFrames;

    private (Vector2 Start, Vector2 End) BladeSpan(bool second)
    {
        Vector2 direction = (Projectile.ai[0] + (second ? MathHelper.PiOver4 : -MathHelper.PiOver4)).ToRotationVector2();
        Vector2 center = Projectile.Center;
        return (center - direction * EarlySwordTerrain.ClearReach(center,-direction,Rule.Range),
            center + direction * EarlySwordTerrain.ClearReach(center,direction,Rule.Range));
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        if (CanDamage() != true) return false;
        var blade = BladeSpan(Cutting(EarlySwordRules.MuramasaSecondCut));
        float distance = 0;
        return blade.Start != blade.End && Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
            blade.Start, blade.End, EdgeWidth, ref distance) &&
            Collision.CanHitLine(Projectile.Center, 1, 1, targetHitbox.TopLeft(), targetHitbox.Width, targetHitbox.Height);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (Main.dedServ) return false;
        DrawBlade(false, EarlySwordRules.MuramasaFirstCut);
        DrawBlade(true, EarlySwordRules.MuramasaSecondCut);
        return false;
    }

    private void DrawBlade(bool second, int start)
    {
        var blade = BladeSpan(second);
        Vector2 span = blade.End - blade.Start;
        float length = span.Length();
        if (length < 1f) return;

        bool cutting = Cutting(start);
        float opacity = Age < start ? .22f + .18f * Age / start : cutting ? 1f : Math.Max(0f, .72f - (Age - start) * .14f);
        Vector2 direction = span / length;
        Vector2 from = blade.Start - Main.screenPosition;
        var core = new Color(218, 248, 255);
        var edge = new Color(36, 133, 255);
        var pixel = new Rectangle(0, 0, 1, 1);
        for (float step = 0; step <= length; step += cutting ? 2f : 4f)
        {
            Vector2 point = from + direction * step;
            float taper = MathHelper.Clamp(Math.Min(step, length - step) / 14f, .3f, 1f);
            int x = (int)MathF.Round(point.X), y = (int)MathF.Round(point.Y);
            int half = cutting ? (int)(3 * taper) + 1 : 1;
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(x-half, y-half, half*2, half*2), pixel, edge * (opacity*taper));
            if (cutting)
                Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(x-1, y-1, 2, 2), pixel, core * (opacity*taper));
        }
    }
}
