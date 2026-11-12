using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 飞刃的主攻收益预算：每个根敌人首击派发一次，旋转帧伤仍可叠飞刃印记。
// 矿石积攒按每把飞刃总共一次处理，不能穿过多个敌人重复积攒。
public sealed class FlyingBladeCombat
{
    private readonly HashSet<long> primaryTargets=[];
    private bool oreSpent,hasPrevious;
    private Vector2 previous;
    public BladeBlessings Blessings {get;}=new();
    public int SpecialDamage {get;private set;}
    public void Initialize(Projectile p,SoulItem soul,Item host)
    {
        if(p.owner<0||p.owner>=Main.maxPlayers)return;
        SpecialDamage=soul.BladeDamage(Main.player[p.owner],host);
        Blessings.ReturnArmed=Main.player[p.owner].GetModPlayer<BlessingPlayer>().ConsumeReturn(p);
    }
    private static long RootId(NPC target)=>WoodCombat.Root(target).GetGlobalNPC<HardOreTarget>().Id;
    private static bool Valid(Projectile p)=>p.owner>=0&&p.owner<Main.maxPlayers&&
        Main.netMode!=Terraria.ID.NetmodeID.Server&&p.owner==Main.myPlayer&&
        Main.player[p.owner].GetModPlayer<BlessingPlayer>().ValidSource(p,out _);
    public bool ConsumeOre(){if(oreSpent)return false;oreSpent=true;return true;}
    public void Modify(Projectile p,NPC target,ref NPC.HitModifiers modifiers)
    {
        if(Valid(p))SoulPrimaryCombat.Modify(p,target,Blessings,ref modifiers,!primaryTargets.Contains(RootId(target)));
    }
    public void Hit(Projectile p,NPC target,int damageDone)
    {
        if(damageDone<=0||!Valid(p)||!primaryTargets.Add(RootId(target)))return;
        SoulPrimaryCombat.Hit(p,target,damageDone,Blessings);
    }
    public void Tick(Projectile p)
    {
        if(hasPrevious)Blessings.CrossedSolid(p,previous,p.Center);
        previous=p.Center;hasPrevious=true;
    }
    public void CompleteReturn(Projectile p)=>Blessings.CompleteReturn(p);
}
