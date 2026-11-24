using Terraria;
using Terraria.DataStructures;

namespace ZenithReborn;

// 子弹在NewProjectile首包之前取得提供者及主体预算；真正主槽来源仍由SoulSource按父弹体继承。
public sealed class EarlySwordSpawn : EntitySource_Parent
{
    public EarlySwordRule Rule {get;}
    public int ExcludedRoot {get;}
    public long LockedToken {get;}
    public Projectile Parent {get;}
    public EarlySwordSpawn(Projectile parent,EarlySwordRule rule,int excludedRoot=-1,long lockedToken=0):base(parent)
    {Parent=parent;Rule=rule;ExcludedRoot=excludedRoot;LockedToken=lockedToken;}
}
