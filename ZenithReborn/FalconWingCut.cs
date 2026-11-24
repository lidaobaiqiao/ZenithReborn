using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 由首包的方向与长度重建弧线，本帧扫过的点段同时控制画面与碰撞。
public sealed class FalconWingCut : ModProjectile
{
    private static EarlySwordRule Rule=>FalconBreakerRules.For(EarlySwordKind.Falcon);
    private int Age=>(int)Projectile.ai[1];
    private const float HalfWidth=8f;
    public override string Texture=>"Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width=Projectile.height=2;
        Projectile.friendly=true;
        Projectile.DamageType=DamageClass.Melee;
        Projectile.penetrate=-1;
        Projectile.timeLeft=Rule.Life;
        Projectile.tileCollide=false;
        Projectile.ignoreWater=true;
        Projectile.aiStyle=-1;
    }

    public override bool ShouldUpdatePosition()=>false;
    public override bool? CanDamage()=>Age>=FalconBreakerRules.WingWindup&&Age<FalconBreakerRules.WingWindup+FalconBreakerRules.WingTravel;

    public override void AI()
    {
        Projectile.ai[1]++;
        if(CanDamage()==true&&!Clear(Point(Age-1),Point(Age)))Projectile.Kill();
    }

    private Vector2 Point(int age)
    {
        float t=Math.Clamp((age-FalconBreakerRules.WingWindup+1f)/FalconBreakerRules.WingTravel,0f,1f);
        Vector2 forward=Projectile.ai[0].ToRotationVector2(),side=new(-forward.Y,forward.X);
        if(side.Y>0)side=-side;
        float distance=Math.Clamp(Projectile.ai[2],0f,Rule.Range);
        return Projectile.Center+forward*(t*distance)+side*(Math.Min(18f,distance*.23f)*MathF.Sin(t*MathF.PI));
    }

    private static bool Clear(Vector2 start,Vector2 end)=>Collision.CanHitLine(start,1,1,end,1,1);

    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        if(CanDamage()!=true)return false;
        Vector2 start=Point(Age-1),end=Point(Age);
        if(!Clear(start,end)||!Collision.CanHitLine(start,1,1,targetHitbox.TopLeft(),targetHitbox.Width,targetHitbox.Height))return false;
        float contact=0;
        return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(),targetHitbox.Size(),start,end,HalfWidth*2f,ref contact);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if(!Main.dedServ)
            FalconBreakerEffects.Wing(Point(Age-2),Point(Age-1),Point(Age),Projectile.ai[0].ToRotationVector2(),CanDamage()==true,
                Math.Min(1f,Projectile.timeLeft/4f));
        return false;
    }
}
