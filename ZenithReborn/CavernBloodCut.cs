using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 锁定原主体的一次延迟追斩；没有新主攻、转火或直接治疗入口。
public class CavernBloodCut : ModProjectile
{
    public override string Texture=>"Terraria/Images/MagicPixel";
    private long token;
    private Vector2 origin;
    private int age;
    private bool spent;
    public override void SetDefaults()
    {
        Projectile.width=Projectile.height=64;Projectile.friendly=false;Projectile.hostile=false;
        Projectile.DamageType=DamageClass.Melee;Projectile.tileCollide=false;Projectile.ignoreWater=true;
        Projectile.penetrate=-1;Projectile.timeLeft=CavernSwordRules.BloodLife;
        Projectile.usesLocalNPCImmunity=true;Projectile.localNPCHitCooldown=-1;
    }
    public override void OnSpawn(IEntitySource source)
    {
        if(source is not CavernBloodSpawn birth)return;
        token=birth.Token;origin=birth.Origin;Projectile.CritChance=birth.Crit;
    }
    private bool Resolve(out NPC target)
    {
        target=null;int index=(int)Projectile.ai[0];
        if(token<=0||index<0||index>=Main.maxNPCs)return false;
        var npc=Main.npc[index];
        if(!npc.active||npc.life<=0||npc.netID!=(int)Projectile.ai[1]||WoodCombat.Root(npc).whoAmI!=index||
            npc.GetGlobalNPC<CavernSwordTarget>().Token!=token||Vector2.DistanceSquared(npc.Center,origin)>CavernSwordRules.BloodReach*CavernSwordRules.BloodReach)return false;
        if(!Projectile.GetGlobalProjectile<SoulSource>().TryResolve(Projectile,out _,out _))return false;
        target=npc;return true;
    }
    public override void AI()
    {
        if(!Resolve(out var target)){Projectile.Kill();return;}
        age++;Projectile.Center=target.Center;Projectile.velocity=Vector2.Zero;
        Projectile.friendly=!spent&&age>=CavernSwordRules.BloodDelay&&age<=CavernSwordRules.BloodDelay+2;
        if(age==CavernSwordRules.BloodDelay&&!Main.dedServ)
            CavernSwordEffects.BloodSound(Projectile.Center);
    }
    public override bool? CanHitNPC(NPC target)
    {
        if(!Projectile.friendly||spent||!Resolve(out var locked)||WoodCombat.Root(target).whoAmI!=locked.whoAmI)return false;
        return SoulPrimaryCombat.IndependentHit(Projectile,target);
    }
    public override void OnHitNPC(NPC target,NPC.HitInfo hit,int damageDone)
    {
        if(damageDone<=0)return;spent=true;Projectile.friendly=false;
        if(Projectile.owner==Main.myPlayer)Projectile.netUpdate=true;
    }
    public override void SendExtraAI(BinaryWriter writer)
    {writer.Write(token);writer.Write(origin.X);writer.Write(origin.Y);writer.Write((byte)age);writer.Write(spent);writer.Write(Projectile.CritChance);}
    public override void ReceiveExtraAI(BinaryReader reader)
    {
        token=reader.ReadInt64();origin=new(reader.ReadSingle(),reader.ReadSingle());age=Math.Clamp((int)reader.ReadByte(),0,CavernSwordRules.BloodLife);
        spent=reader.ReadBoolean();Projectile.CritChance=Math.Max(0,reader.ReadInt32());
        if(token<=0||!float.IsFinite(origin.X)||!float.IsFinite(origin.Y)){token=0;spent=true;}
    }
    public override bool PreDraw(ref Color lightColor)=>CavernSwordEffects.DrawBlood(Projectile,age);
}
