using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 火山命中后的无伤害短闪；原版爆裂仍独立结算，本体只负责让短时命中在各端可见。
public class EarlyVolcanoFlash : ModProjectile
{
    public const int Life=12;
    public override string Texture=>"Terraria/Images/MagicPixel";
    public override void SetDefaults()
    {
        Projectile.width=Projectile.height=2;
        Projectile.friendly=false;Projectile.hostile=false;
        Projectile.tileCollide=false;Projectile.ignoreWater=true;
        Projectile.penetrate=-1;Projectile.timeLeft=Life;Projectile.aiStyle=-1;
    }
    public override bool? CanDamage()=>false;
    public override bool PreDraw(ref Color lightColor)
    {
        if(Main.dedServ)return false;
        Vector2 center=Projectile.Center-Main.screenPosition;
        float phase=1-Projectile.timeLeft/(float)Life;
        float radius=10+phase*32;
        Color outer=new Color(239,91,36)*(1-phase);
        Color inner=new Color(255,198,102)*(1-phase);
        for(int i=0;i<8;i++)
        {
            Vector2 axis=(MathHelper.TwoPi*i/8).ToRotationVector2();
            DrawBlock(center+axis*radius,outer,4);
            DrawBlock(center+axis*(radius-5),inner,2);
        }
        return false;
    }
    private static void DrawBlock(Vector2 point,Color color,int size)
    {
        var destination=new Rectangle((int)MathF.Round(point.X)-size/2,(int)MathF.Round(point.Y)-size/2,size,size);
        // 原版白像素贴图并非 1×1，只截取首像素绘制短闪。
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,destination,new Rectangle(0,0,1,1),color);
    }
}
