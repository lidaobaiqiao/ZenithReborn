using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 两条分开的扫掠线共用一份主体预算；每条线独立截墙。
public sealed class FrostbrandFork : ModProjectile
{
    private static EarlySwordRule Rule=>ColdSwordRules.For(EarlySwordKind.Frostbrand);
    private int Age=>(int)Projectile.ai[1];
    public override string Texture=>"Terraria/Images/MagicPixel";
    public override void SetDefaults()
    {
        Projectile.width=Projectile.height=2;
        Projectile.friendly=true;
        Projectile.penetrate=-1;
        Projectile.DamageType=DamageClass.Melee;
        Projectile.tileCollide=false;
        Projectile.ignoreWater=true;
        Projectile.timeLeft=Rule.Life;
        Projectile.aiStyle=-1;
    }

    public override bool ShouldUpdatePosition()=>false;
    public override void AI()
    {
        Projectile.ai[1]++;
        if(Age==ColdSwordRules.ForkWindup&&!Main.dedServ)
            SoundEngine.PlaySound(SoundID.Item27 with{Pitch=.31f,Volume=.36f,MaxInstances=2},Projectile.Center);
    }

    public override bool? CanDamage()=>Projectile.GetGlobalProjectile<EarlySwordPayload>().Kind==EarlySwordKind.Frostbrand&&
        Age>=ColdSwordRules.ForkWindup&&Age<ColdSwordRules.ForkWindup+ColdSwordRules.ForkTravel;

    private static float Distance(int age)
    {
        float progress=Math.Clamp((age-ColdSwordRules.ForkWindup+1f)/ColdSwordRules.ForkTravel,0f,1f);
        return Rule.Range*progress*(.50f+.50f*progress);
    }

    private Vector2 Lane(int side)=>(Projectile.ai[0]+side*ColdSwordRules.ForkAngle).ToRotationVector2();

    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        Vector2 center=Projectile.Center;
        if(CanDamage()!=true||!Collision.CanHitLine(center,1,1,targetHitbox.TopLeft(),targetHitbox.Width,targetHitbox.Height))return false;
        float prior=Distance(Age-1),front=Distance(Age);
        for(int side=-1;side<=1;side+=2)
        {
            Vector2 direction=Lane(side);
            float reach=EarlySwordTerrain.ClearReach(center,direction,Rule.Range);
            if(reach<=prior)continue;
            float contact=0;
            if(Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(),targetHitbox.Size(),center+direction*prior,
                center+direction*Math.Min(front,reach),ColdSwordRules.ForkWidth,ref contact))return true;
        }
        return false;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if(Main.dedServ||Projectile.GetGlobalProjectile<EarlySwordPayload>().Kind!=EarlySwordKind.Frostbrand)return false;
        for(int side=-1;side<=1;side+=2)
        {
            Vector2 direction=Lane(side);
            float reach=EarlySwordTerrain.ClearReach(Projectile.Center,direction,Rule.Range);
            if(reach>0f)ColdSwordEffects.Fork(Projectile.Center,direction,reach,Distance(Age),Age);
        }
        return false;
    }
}
