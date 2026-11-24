using System.IO;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 仅为五种原生弹体管理具名寄宿载荷：免疫、主体预算和出生快照；原生运动/贴图保持原类型。
public class MainlineSwordPayload : GlobalProjectile
{
    public override bool InstancePerEntity=>true;
    public override bool AppliesToEntity(Projectile entity,bool lateInstantiation)=>MainlineSwordRules.UsesNativeType(entity.type);
    public MainlineSwordRole Role {get;private set;}
    public bool Support {get;private set;}
    public int Basis {get;private set;}
    public readonly MainlineConfluence Confluence=new();
    private readonly HashSet<long> roots=[];
    private bool identityKnown;
    private int bornCrit;
    public int TargetsHit=>roots.Count;
    public override void OnSpawn(Projectile p,IEntitySource source)
    {
        identityKnown=true;
        if(source is not MainlineSwordSpawn spawn)return;
        Role=spawn.Role;Support=spawn.Support;Basis=spawn.Basis;bornCrit=p.CritChance=spawn.Parent.CritChance;
        Confluence.Initialize(spawn.Confluence);Apply(p);
        MainlineSwordEffects.Birth(Role,p.Center);
    }
    private void Apply(Projectile p)
    {
        p.DamageType=DamageClass.Melee;p.usesOwnerMeleeHitCD=false;
        p.usesLocalNPCImmunity=true;p.localNPCHitCooldown=-1;p.usesIDStaticNPCImmunity=false;
        if(Role==MainlineSwordRole.DayVisual){p.friendly=false;p.damage=0;}
    }
    public override bool PreAI(Projectile p)
    {
        if(Role==MainlineSwordRole.None)return true;
        // 已发出的原生攻击保持原有惯性；未释放合流在其独立控制器中重判持魂与组合。
        if(p.type!=MainlineSwordRules.NativeType(Role))
        {p.Kill();return false;}
        return true;
    }
    public override void PostAI(Projectile p)
    {if(Role!=MainlineSwordRole.None&&p.active)Confluence.PostAI(p,this);}
    public override bool? CanDamage(Projectile p)=>Role==MainlineSwordRole.DayVisual?false:null;
    public override bool? CanHitNPC(Projectile p,NPC target)
    {
        if(Role==MainlineSwordRole.None)return null;
        if(target==null)return Role==MainlineSwordRole.DayVisual?false:null;
        long root=WoodCombat.Root(target).GetGlobalNPC<HardOreTarget>().Id;
        if(Role==MainlineSwordRole.DayVisual||roots.Contains(root)||roots.Count>=MainlineSwordRules.TargetLimit(Role))return false;
        return SoulPrimaryCombat.IndependentHit(p,target);
    }
    public override void ModifyHitNPC(Projectile p,NPC target,ref NPC.HitModifiers modifiers)
    {if(Role==MainlineSwordRole.DayArc)modifiers.ArmorPenetration+=Support?8:15;}
    public override void OnHitNPC(Projectile p,NPC target,NPC.HitInfo hit,int damageDone)
    {if(Role!=MainlineSwordRole.None&&damageDone>0)roots.Add(WoodCombat.Root(target).GetGlobalNPC<HardOreTarget>().Id);}
    public override void SendExtraAI(Projectile p,BitWriter bits,BinaryWriter writer)
    {
        writer.Write((byte)Role);if(Role==MainlineSwordRole.None)return;
        writer.Write(Support);writer.Write(Basis);writer.Write(p.CritChance);Confluence.Write(writer);
    }
    public override void ReceiveExtraAI(Projectile p,BitReader bits,BinaryReader reader)
    {
        try
        {
            byte value=reader.ReadByte();
            if(value==0)
            {
                // 已确认的主线载荷不能被旧帧降格成普通原生弹体，绕过目标数与免疫限制。
                if(identityKnown&&Role!=MainlineSwordRole.None){Disable(p);return;}
                identityKnown=true;return;
            }
            bool support=reader.ReadBoolean();int basis=reader.ReadInt32(),crit=reader.ReadInt32();
            var role=value<=(byte)MainlineSwordRole.DuskArc?(MainlineSwordRole)value:MainlineSwordRole.None;
            Confluence.Read(reader);
            if(role==MainlineSwordRole.None||p.type!=MainlineSwordRules.NativeType(role)||basis<=0||crit<0||
                identityKnown&&(Role!=role||Support!=support||Basis!=basis||bornCrit!=crit))
            {Disable(p);return;}
            bool first=!identityKnown;
            Role=role;Support=support;Basis=basis;bornCrit=p.CritChance=crit;identityKnown=true;Apply(p);
            if(first)MainlineSwordEffects.Birth(Role,p.Center);
        }
        catch(Exception exception) when(exception is IOException or FormatException)
        {Disable(p);}
    }
    private static void Disable(Projectile p){p.friendly=false;p.damage=0;p.Kill();}
}
