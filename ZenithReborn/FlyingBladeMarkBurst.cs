using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 印记爆发的纯表现弹幕。由权威侧生成后沿原版弹幕通道广播，不承担任何伤害。
public class FlyingBladeMarkBurst : ModProjectile
{
    public override string Texture=>"Terraria/Images/MagicPixel";
    public override void SetDefaults()
    {
        Projectile.width=2;Projectile.height=2;Projectile.timeLeft=18;
        Projectile.tileCollide=false;Projectile.ignoreWater=true;Projectile.penetrate=-1;
    }
    public override bool? CanDamage()=>false;
    public override void AI()
    {
        if(Main.dedServ||Projectile.timeLeft!=18)return;
        SoundEngine.PlaySound(SoundID.Item14 with {Volume=.4f,Pitch=.35f},Projectile.Center);
        Color tint=SoulVisuals.Tint((int)Projectile.ai[0]);
        for(int i=0;i<12;i++)
        {
            Vector2 direction=(MathHelper.TwoPi*i/12).ToRotationVector2();
            var dust=Dust.NewDustPerfect(Projectile.Center+direction*8,DustID.Platinum,direction*4,0,tint,1.1f);
            dust.noGravity=true;
        }
    }
    public override bool PreDraw(ref Color lightColor)
    {
        float progress=1f-Projectile.timeLeft/18f;
        float radius=(Projectile.ai[1]>=2?120f:96f)*(1f-MathF.Pow(1f-progress,3));
        float fade=(1f-progress)*(1f-progress);
        Vector2 center=Projectile.Center-Main.screenPosition;
        Color tint=Color.Lerp(SoulVisuals.Tint((int)Projectile.ai[0]),Color.White,.5f)*fade;
        for(int i=0;i<24;i++)
        {
            float a=MathHelper.TwoPi*i/24,b=MathHelper.TwoPi*(i+1)/24;
            FlyingBladeVisuals.DrawLine(center+a.ToRotationVector2()*radius,center+b.ToRotationVector2()*radius,tint,2f);
        }
        float flash=MathF.Max(0,1f-progress*4);
        FlyingBladeVisuals.DrawLine(center-new Vector2(24,0),center+new Vector2(24,0),Color.White*flash,3f);
        FlyingBladeVisuals.DrawLine(center-new Vector2(0,16),center+new Vector2(0,16),Color.White*flash,2f);
        return false;
    }
}
