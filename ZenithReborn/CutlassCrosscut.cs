using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 用两次落点连成同一条斩线，墙体缩短每帧可达的截面和可见刀光。
public sealed class CutlassCrosscut : ModProjectile
{
    private static EarlySwordRule Rule=>SequenceBladeRules.For(EarlySwordKind.Cutlass);
    private int Age=>(int)Projectile.ai[1];
    private Vector2 Direction=>Projectile.ai[0].ToRotationVector2();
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
    }

    public override bool ShouldUpdatePosition()=>false;
    public override bool? CanDamage()=>Age>=SequenceBladeRules.BoardingWindup&&
        Age<SequenceBladeRules.BoardingWindup+SequenceBladeRules.BoardingTravel;

    public override void AI()
    {
        Projectile.ai[1]++;
        if(Age==SequenceBladeRules.BoardingWindup&&!Main.dedServ)
            SoundEngine.PlaySound(SoundID.Item1 with{Pitch=.24f,Volume=.46f,MaxInstances=2},Projectile.Center);
    }

    private static float Distance(int age,float reach)=>reach*Math.Clamp(
        (age-SequenceBladeRules.BoardingWindup+1f)/SequenceBladeRules.BoardingTravel,0f,1f);

    private float Reach(Vector2 direction)=>EarlySwordTerrain.ClearReach(Projectile.Center,direction,Math.Clamp(Projectile.ai[2],0f,Rule.Range));

    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        if(CanDamage()!=true||!Collision.CanHitLine(Projectile.Center,1,1,targetHitbox.TopLeft(),targetHitbox.Width,targetHitbox.Height))return false;
        Vector2 direction=Direction;
        float reach=Reach(direction),contact=0;
        return reach>0f&&Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(),targetHitbox.Size(),
            Projectile.Center+direction*Distance(Age-1,reach),Projectile.Center+direction*Distance(Age,reach),18f,ref contact);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if(Main.dedServ)return false;
        Vector2 direction=Direction;
        float reach=Reach(direction);
        if(reach>0f)SequenceBladeEffects.Boarding(Projectile.Center,direction,reach,Distance(Age,reach),
            CanDamage()==true,Math.Min(1f,Projectile.timeLeft/6f));
        return false;
    }
}
