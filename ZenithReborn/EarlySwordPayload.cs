using System.IO;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 管理具名单剑共用的衍生载荷：出生参数、独立免疫及主体预算，不承担主攻或再次派发。
public class EarlySwordPayload : GlobalProjectile
{
    public override bool InstancePerEntity=>true;
    public EarlySwordKind Kind {get;private set;}
    private int excluded=-1;
    private long lockedToken;
    private readonly HashSet<int> roots=[];
    public override void OnSpawn(Projectile projectile,IEntitySource source)
    {
        if(source is not EarlySwordSpawn spawn)return;
        Kind=spawn.Rule.Kind;excluded=spawn.ExcludedRoot;lockedToken=spawn.LockedToken;
        projectile.DamageType=DamageClass.Melee;projectile.CritChance=spawn.Parent.CritChance;
        projectile.usesLocalNPCImmunity=true;projectile.localNPCHitCooldown=-1;projectile.usesIDStaticNPCImmunity=false;
        projectile.timeLeft=Math.Min(projectile.timeLeft,spawn.Rule.Life);
        if(Kind is EarlySwordKind.Ice or EarlySwordKind.Grass)
            projectile.GetGlobalProjectile<SoulSource>().LeashRadius=spawn.Rule.Range;
    }
    public override bool? CanHitNPC(Projectile projectile,NPC target)
    {
        if(Kind==EarlySwordKind.None)return null;
        var body=WoodCombat.Root(target);
        int root=body.whoAmI;
        if(Kind==EarlySwordKind.Keybrand&&(lockedToken<=0||projectile.ai[2]!=root+1||
            body.GetGlobalNPC<CavernSwordTarget>().Token!=lockedToken))return false;
        if(root==excluded||roots.Contains(root)||roots.Count>=EarlySwordRules.For(Kind).Targets)return false;
        return SoulPrimaryCombat.IndependentHit(projectile,target);
    }
    public override void OnHitNPC(Projectile projectile,NPC target,NPC.HitInfo hit,int damageDone)
    {
        if(Kind==EarlySwordKind.None||damageDone<=0)return;
        roots.Add(WoodCombat.Root(target).whoAmI);
    }
    public override void SendExtraAI(Projectile projectile,BitWriter bitWriter,BinaryWriter writer)
    {
        writer.Write((byte)Kind);
        if(Kind!=EarlySwordKind.None){writer.Write((short)excluded);writer.Write(projectile.CritChance);}
        if(Kind==EarlySwordKind.Keybrand)writer.Write(lockedToken);
    }
    public override void ReceiveExtraAI(Projectile projectile,BitReader bitReader,BinaryReader reader)
    {
        byte value=reader.ReadByte();
        int index=-1,crit=0;
        if(value!=0){index=reader.ReadInt16();crit=reader.ReadInt32();}
        Kind=value<=(byte)EarlySwordKind.IceSickle?(EarlySwordKind)value:EarlySwordKind.None;
        lockedToken=Kind==EarlySwordKind.Keybrand?reader.ReadInt64():0;
        if(Kind==EarlySwordKind.None)return;
        excluded=index>=-1&&index<Main.maxNPCs?index:-1;
        if(Kind is EarlySwordKind.MeteorPhase or EarlySwordKind.CrystalPhase or EarlySwordKind.Frostbrand or EarlySwordKind.IceSickle)
            projectile.timeLeft=Math.Min(projectile.timeLeft,Math.Max(1,EarlySwordRules.For(Kind).Life-(int)projectile.ai[1]));
        projectile.DamageType=DamageClass.Melee;projectile.CritChance=Math.Max(0,crit);
        projectile.usesLocalNPCImmunity=true;projectile.localNPCHitCooldown=-1;projectile.usesIDStaticNPCImmunity=false;
    }
}
