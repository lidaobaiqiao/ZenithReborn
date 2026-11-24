using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 印记爆发的纯表现弹幕。由权威侧生成后沿原版弹幕通道广播，不承担任何伤害。
public class FlyingBladeMarkBurst : ModProjectile
{
    public const int Lifetime = 18;
    public int Age => Lifetime - Projectile.timeLeft;
    public int SourcePlayer => (int)Projectile.ai[2] - 1;
    private bool playedSound;

    public override string Texture=>"Terraria/Images/MagicPixel";
    public override void SetDefaults()
    {
        Projectile.width=2;Projectile.height=2;Projectile.timeLeft=Lifetime;
        Projectile.tileCollide=false;Projectile.ignoreWater=true;Projectile.penetrate=-1;
    }
    public override bool? CanDamage()=>false;

    internal static void Spawn(Projectile parent, Vector2 center, int hostType, int tier)
    {
        // 权威端占用自己的弹幕编号，来源玩家独立携带，避免和远端玩家的主攻弹幕争用编号。
        // 原版会为本机拥有的弹幕填齐出生参数，并在完成出生后广播。
        Projectile.NewProjectile(parent.GetSource_FromThis(), center, Vector2.Zero,
            ModContent.ProjectileType<FlyingBladeMarkBurst>(), 0, 0, Main.myPlayer,
            ai0: hostType, ai1: tier, ai2: parent.owner + 1);
    }

    public override void AI()
    {
        if (Main.dedServ || playedSound || Age > 1) return;
        playedSound = true;
        bool crescendo = Projectile.ai[1] >= 2f;
        SoundEngine.PlaySound(SoundID.Item14 with
        {
            Volume = crescendo ? .46f : .40f,
            Pitch = crescendo ? .12f : .35f
        }, Projectile.Center);
    }
    public override bool PreDraw(ref Color lightColor)
    {
        FlyingBladeMarkEffects.Draw(Projectile.Center, Projectile.ai[1] >= 2f ? 2 : 1, Age);
        return false;
    }
}
