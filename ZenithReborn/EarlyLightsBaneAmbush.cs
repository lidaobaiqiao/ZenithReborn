using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 幽刃从首击点两侧同时收拢，扫掠覆盖本帧经过的距离，由共用载荷限制主体数。
public sealed class EarlyLightsBaneAmbush : ModProjectile
{
    private static EarlySwordRule Rule => EarlySwordRules.For(EarlySwordKind.LightsBane);
    private const float EdgeHalfWidth = 9f;
    private int Age => (int)Projectile.ai[1];
    private Vector2 Forward => Projectile.ai[0].ToRotationVector2();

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
    public override bool? CanDamage() => Age >= EarlySwordRules.LightsBaneWindup &&
        Age < EarlySwordRules.LightsBaneWindup + EarlySwordRules.LightsBaneCloseFrames;

    private static float Distance(float reach, int age)
    {
        float progress = Math.Clamp((age - EarlySwordRules.LightsBaneWindup + 1) / (float)EarlySwordRules.LightsBaneCloseFrames, 0f, 1f);
        return reach * (1f - progress * progress);
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        if (CanDamage() != true ||
            !Collision.CanHitLine(Projectile.Center, 1, 1, targetHitbox.TopLeft(), targetHitbox.Width, targetHitbox.Height)) return false;
        Vector2 forward = Forward;
        Vector2 side = new(-forward.Y, forward.X);
        return Intersects(side,forward,targetHitbox) || Intersects(-side,forward,targetHitbox);
    }

    private bool Intersects(Vector2 direction, Vector2 forward, Rectangle target)
    {
        Vector2 center = Projectile.Center;
        float reach = EarlySwordTerrain.ClearReach(center,direction,Rule.Range);
        if (reach <= 0f) return false;
        float far = Distance(reach,Age-1), near = Distance(reach,Age);
        float halfDepth = (far-near)*.5f;
        Vector2 middle = center + direction*((far+near)*.5f);
        Vector2 offset = target.TopLeft()+target.Size()*.5f-middle;
        Vector2 targetHalfSize = target.Size()*.5f;
        Vector2 directionAbs = new(Math.Abs(direction.X),Math.Abs(direction.Y));
        Vector2 forwardAbs = new(Math.Abs(forward.X),Math.Abs(forward.Y));
        Vector2 worldExtent = directionAbs*halfDepth+forwardAbs*EdgeHalfWidth+targetHalfSize;
        // 同时检查世界与刀刃坐标轴，覆盖预兆结束时很短的第一段实际扫掠。
        return Math.Abs(offset.X)<=worldExtent.X && Math.Abs(offset.Y)<=worldExtent.Y &&
            Math.Abs(Vector2.Dot(offset,direction))<=halfDepth+Vector2.Dot(targetHalfSize,directionAbs) &&
            Math.Abs(Vector2.Dot(offset,forward))<=EdgeHalfWidth+Vector2.Dot(targetHalfSize,forwardAbs);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (Main.dedServ) return false;
        Vector2 forward = Forward;
        Vector2 side = new(-forward.Y,forward.X);
        DrawBlade(forward,side);
        DrawBlade(forward,-side);
        return false;
    }

    private void DrawBlade(Vector2 forward, Vector2 direction)
    {
        float reach = EarlySwordTerrain.ClearReach(Projectile.Center,direction,Rule.Range);
        if (reach <= 0f) return;
        Vector2 origin = Projectile.Center - Main.screenPosition;
        float distance = Distance(reach,Age);
        bool cutting = CanDamage() == true;
        float opacity = Age < EarlySwordRules.LightsBaneWindup ? .55f : cutting ? 1f : Math.Clamp(Projectile.timeLeft / 6f,0f,1f);
        Color violet = new(129,58,235), edge = new(232,178,255);
        for (float step = distance + 5f; step <= reach; step += 5f)
            DrawPixel(origin+direction*step,2,violet*(opacity*.32f));
        for (int offset=-10;offset<=10;offset+=2)
        {
            Vector2 point = origin + direction * Math.Min(reach,distance + Math.Abs(offset)*.5f) + forward*offset;
            DrawPixel(point, cutting ? 6 : 3,violet*opacity);
            if (cutting) DrawPixel(point-direction*2f,2,edge*opacity);
        }
    }

    private static void DrawPixel(Vector2 point,int size,Color color)
    {
        int x=(int)MathF.Round(point.X)-size/2,y=(int)MathF.Round(point.Y)-size/2;
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,new Rectangle(x,y,size,size),new Rectangle(0,0,1,1),color);
    }
}
