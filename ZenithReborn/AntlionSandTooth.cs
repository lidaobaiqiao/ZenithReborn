using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace ZenithReborn;

// 单枚砂牙只负责短程抛射和像素外观；真实主槽、伤害快照与主体预算由肉前载荷持有。
public class AntlionSandTooth : ModProjectile
{
    public override string Texture=>"Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width=Projectile.height=8;
        Projectile.friendly=true;
        Projectile.DamageType=DamageClass.Melee;
        Projectile.penetrate=1;
        Projectile.tileCollide=true;
        Projectile.ignoreWater=true;
        Projectile.aiStyle=-1;
        Projectile.usesLocalNPCImmunity=true;
        Projectile.localNPCHitCooldown=-1;
        Projectile.timeLeft=EarlySwordRules.For(EarlySwordKind.Antlion).Life;
    }

    public override void AI()=>Projectile.velocity.Y+=EarlySwordRules.AntlionGravity;

    public override bool PreDraw(ref Color lightColor)
    {
        if(Main.dedServ)return false;
        Vector2 center=Projectile.Center-Main.screenPosition;
        Vector2 axis=Projectile.velocity.SafeNormalize(Vector2.UnitX);
        Vector2 side=new(-axis.Y,axis.X);
        // 短尾沿速度反向展开，让高速砂牙在多剑画面里仍有清晰的运动方向。
        for(int i=-8;i<=-3;i++)
            DrawBlock(center+axis*(i*2),i<-5?new Color(112,76,40):new Color(190,139,70));
        for(int i=-2;i<=2;i++)
        {
            Vector2 point=center+axis*(i*2);
            DrawBlock(point,i<1?new Color(153,105,51):new Color(242,205,126));
            if(i<0){DrawBlock(point+side*2,new Color(153,105,51));DrawBlock(point-side*2,new Color(153,105,51));}
        }
        return false;
    }

    private static void DrawBlock(Vector2 point,Color color)
    {
        var destination=new Rectangle((int)MathF.Round(point.X)-1,(int)MathF.Round(point.Y)-1,2,2);
        // 原版白像素贴图并非 1×1，必须截取首像素避免拉出长线。
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,destination,new Rectangle(0,0,1,1),color);
    }
}
