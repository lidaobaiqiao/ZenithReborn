using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 重刃在固定首击点预警和砸击，左右冲击端点同时限制可见火花和实际命中。
public sealed class BreakerFall : ModProjectile
{
    private static EarlySwordRule Rule=>FalconBreakerRules.For(EarlySwordKind.Breaker);
    public const int ImpactAge=FalconBreakerRules.FallWindup+FalconBreakerRules.FallTravel;
    private int Age=>(int)Projectile.ai[1];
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
    public override bool? CanDamage()=>Age>=ImpactAge&&Age<ImpactAge+FalconBreakerRules.FallImpact;

    public override void AI()
    {
        Projectile.ai[1]++;
        if(Age==ImpactAge&&!Main.dedServ)
            SoundEngine.PlaySound(SoundID.Item14 with{Pitch=-.52f,Volume=.52f,MaxInstances=2},Projectile.Center);
    }

    private (Vector2 Left,Vector2 Right) Endpoints()
    {
        Vector2 origin=Projectile.Center;
        return (origin-Vector2.UnitX*EarlySwordTerrain.ClearReach(origin,-Vector2.UnitX,Rule.Range),
            origin+Vector2.UnitX*EarlySwordTerrain.ClearReach(origin,Vector2.UnitX,Rule.Range));
    }

    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        if(CanDamage()!=true||!Collision.CanHitLine(Projectile.Center,1,1,targetHitbox.TopLeft(),targetHitbox.Width,targetHitbox.Height))return false;
        var (left,right)=Endpoints();
        if(left==right)return false;
        float contact=0;
        return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(),targetHitbox.Size(),left,right,22f,ref contact);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if(Main.dedServ)return false;
        Vector2 origin=Projectile.Center;
        var (left,right)=Endpoints();
        float height=EarlySwordTerrain.ClearReach(origin,-Vector2.UnitY,FalconBreakerRules.FallHeight);
        FalconBreakerEffects.Heavy(origin,left,right,height,Age);
        return false;
    }
}
