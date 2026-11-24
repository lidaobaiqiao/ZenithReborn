using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 两档相位共用一条截墙路径。往返轨迹既用于像素剑光，也用于当前帧的扫掠判定。
public sealed class PhaseSwordCut : ModProjectile
{
    private const float BladeHalfWidth=10f;
    private int Age=>(int)Projectile.ai[1];
    private Vector2 Direction=>Projectile.ai[0].ToRotationVector2();
    public override string Texture=>"Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width=Projectile.height=2;
        Projectile.friendly=true;
        Projectile.DamageType=DamageClass.Melee;
        Projectile.penetrate=-1;
        Projectile.timeLeft=EarlySwordRules.For(EarlySwordKind.CrystalPhase).Life;
        Projectile.tileCollide=false;
        Projectile.ignoreWater=true;
        Projectile.aiStyle=-1;
    }

    public override bool ShouldUpdatePosition()=>false;
    public override void AI()=>Projectile.ai[1]++;

    private bool TryStyle(out PhaseSwordStyle style)=>PhaseSwordRules.TryGet((int)Projectile.ai[2],out style)&&
        style.Rule.Kind==Projectile.GetGlobalProjectile<EarlySwordPayload>().Kind;

    private static bool DamageAt(EarlySwordKind kind,int age)
    {
        int start=kind==EarlySwordKind.MeteorPhase?PhaseSwordRules.MeteorWindup:
            PhaseSwordRules.CrystalWindup+PhaseSwordRules.CrystalTravel+PhaseSwordRules.CrystalTurn;
        int duration=kind==EarlySwordKind.MeteorPhase?PhaseSwordRules.MeteorTravel:PhaseSwordRules.CrystalTravel;
        return age>=start&&age<start+duration;
    }

    private static float DistanceAt(EarlySwordKind kind,int age,float reach)
    {
        if(kind==EarlySwordKind.MeteorPhase)
            return reach*Math.Clamp((age-PhaseSwordRules.MeteorWindup+1f)/PhaseSwordRules.MeteorTravel,0f,1f);
        int turn=PhaseSwordRules.CrystalWindup+PhaseSwordRules.CrystalTravel+PhaseSwordRules.CrystalTurn;
        return age<turn
            ? reach*Math.Clamp((age-PhaseSwordRules.CrystalWindup+1f)/PhaseSwordRules.CrystalTravel,0f,1f)
            : reach*(1f-Math.Clamp((age-turn+1f)/PhaseSwordRules.CrystalTravel,0f,1f));
    }

    public override bool? CanDamage()=>TryStyle(out var style)&&DamageAt(style.Rule.Kind,Age);

    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        if(!TryStyle(out var style)||!DamageAt(style.Rule.Kind,Age))return false;
        Vector2 origin=Projectile.Center,direction=Direction;
        float reach=EarlySwordTerrain.ClearReach(origin,direction,style.Rule.Range);
        if(reach<=0||!Collision.CanHitLine(origin,1,1,targetHitbox.TopLeft(),targetHitbox.Width,targetHitbox.Height))return false;
        float contact=0;
        return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(),targetHitbox.Size(),
            origin+direction*DistanceAt(style.Rule.Kind,Age-1,reach),origin+direction*DistanceAt(style.Rule.Kind,Age,reach),
            2*BladeHalfWidth,ref contact);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if(Main.dedServ||!TryStyle(out var style))return false;
        Vector2 direction=Direction,normal=new(-direction.Y,direction.X);
        float reach=EarlySwordTerrain.ClearReach(Projectile.Center,direction,style.Rule.Range);
        if(reach<=0f)return false;

        Vector2 origin=Projectile.Center-Main.screenPosition;
        var kind=style.Rule.Kind;
        float front=DistanceAt(kind,Age,reach),previous=DistanceAt(kind,Age-1,reach);
        bool damaging=DamageAt(kind,Age);
        float fade=damaging?1f:.55f*Math.Min(1f,Projectile.timeLeft/5f);
        if(kind==EarlySwordKind.CrystalPhase)
            for(float point=5;point<=reach;point+=8)Pixel(origin+direction*point,2,style.Color*(fade*.5f));

        Color edge=Color.Lerp(style.Color,Color.White,.65f);
        // 剑锋沿本帧扫过的方向留下渐淡残像，回扫段的亮面朝向随之反转。
        float facing=front<previous?-1f:1f;
        for(int offset=-(int)BladeHalfWidth;offset<=BladeHalfWidth;offset+=2)
        {
            float tip=Math.Clamp(front-facing*Math.Abs(offset)*.42f,0f,reach);
            Vector2 point=origin+direction*tip+normal*offset;
            Pixel(point,damaging?5:3,style.Color*fade);
            if(damaging)Pixel(point+direction*facing,2,edge*fade);
        }
        for(int step=1;step<=4&&damaging;step++)
        {
            float trace=Math.Clamp(front-facing*step*5f,0f,reach);
            Pixel(origin+direction*trace,5-step,style.Color*(.65f-step*.12f));
        }
        return false;
    }

    private static void Pixel(Vector2 point,int size,Color tint)
    {
        var area=new Rectangle((int)MathF.Round(point.X)-size/2,(int)MathF.Round(point.Y)-size/2,size,size);
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,area,new Rectangle(0,0,1,1),tint);
    }
}
