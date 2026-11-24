using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 钥印固定于第二落点。共用载荷检查服务器出生令牌，位置碰撞只检查该落点范围与地形。
public sealed class KeybrandSeal : ModProjectile
{
    private static EarlySwordRule Rule=>SequenceBladeRules.For(EarlySwordKind.Keybrand);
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
    }

    public override bool ShouldUpdatePosition()=>false;
    public override bool? CanDamage()=>Age>=SequenceBladeRules.KeyWindup&&Age<SequenceBladeRules.KeyWindup+SequenceBladeRules.KeyStrikeFrames;

    public override void AI()
    {
        Projectile.ai[1]++;
        if(Age==SequenceBladeRules.KeyWindup&&!Main.dedServ)
            SoundEngine.PlaySound(SoundID.Item28 with{Pitch=.31f,Volume=.38f,MaxInstances=2},Projectile.Center);
    }

    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        if(CanDamage()!=true||!Collision.CanHitLine(Projectile.Center,1,1,targetHitbox.TopLeft(),targetHitbox.Width,targetHitbox.Height))return false;
        Vector2 center=Projectile.Center;
        Vector2 closest=Vector2.Clamp(center,targetHitbox.TopLeft(),targetHitbox.BottomRight());
        return Vector2.DistanceSquared(closest,center)<=Rule.Range*Rule.Range;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if(!Main.dedServ)SequenceBladeEffects.Key(Projectile.Center,Rule.Range,Age,Projectile.timeLeft);
        return false;
    }
}
