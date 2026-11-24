using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 停驻在真实接触点的两道霜环；同一敌人只能被这次镰影命中一次。
public sealed class IceSickleField : ModProjectile
{
    private static EarlySwordRule Rule=>ColdSwordRules.For(EarlySwordKind.IceSickle);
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
        if(!Main.dedServ&&Age is ColdSwordRules.FirstPulse or ColdSwordRules.SecondPulse)
            SoundEngine.PlaySound(SoundID.Item27 with{Pitch=Age==ColdSwordRules.FirstPulse?-.18f:-.35f,Volume=.32f,MaxInstances=2},Projectile.Center);
    }

    public override bool? CanDamage()=>Projectile.GetGlobalProjectile<EarlySwordPayload>().Kind==EarlySwordKind.IceSickle&&
        (InPulse(Age,ColdSwordRules.FirstPulse)||InPulse(Age,ColdSwordRules.SecondPulse));

    private static bool InPulse(int age,int pulse)=>age>=pulse&&age<pulse+ColdSwordRules.PulseFrames;

    private static float Radius(int age)
    {
        bool outer=age>=ColdSwordRules.SecondPulse;
        int start=outer?ColdSwordRules.SecondPulse:ColdSwordRules.FirstPulse;
        float progress=Math.Clamp((age-start)/(float)(ColdSwordRules.PulseFrames-1),0f,1f);
        return MathHelper.Lerp(outer?ColdSwordRules.SecondInnerRadius:ColdSwordRules.FirstInnerRadius,
            outer?Rule.Range:ColdSwordRules.FirstOuterRadius,progress);
    }

    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        Vector2 center=Projectile.Center;
        if(CanDamage()!=true||!Collision.CanHitLine(center,1,1,targetHitbox.TopLeft(),targetHitbox.Width,targetHitbox.Height))return false;
        Vector2 min=targetHitbox.TopLeft(),max=targetHitbox.BottomRight();
        Vector2 nearest=Vector2.Clamp(center,min,max);
        Vector2 far=new(Math.Max(Math.Abs(min.X-center.X),Math.Abs(max.X-center.X)),
            Math.Max(Math.Abs(min.Y-center.Y),Math.Abs(max.Y-center.Y)));
        float inner=Radius(Age-1)-ColdSwordRules.RingWidth,outer=Radius(Age)+ColdSwordRules.RingWidth;
        if(Age==ColdSwordRules.SecondPulse)inner=ColdSwordRules.SecondInnerRadius-ColdSwordRules.RingWidth;
        return Vector2.DistanceSquared(nearest,center)<=outer*outer&&far.LengthSquared()>=inner*inner;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if(!Main.dedServ&&Projectile.GetGlobalProjectile<EarlySwordPayload>().Kind==EarlySwordKind.IceSickle)
            ColdSwordEffects.Field(Projectile.Center,Radius(Age),Age,CanDamage()==true);
        return false;
    }
}
