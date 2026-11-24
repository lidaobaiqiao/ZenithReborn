using Terraria;
using Terraria.DataStructures;

namespace ZenithReborn;

// 原生子弹在首次生成包前取得明确角色与原始D；真正主槽身份仍沿父SoulSource继承。
public sealed class MainlineSwordSpawn(Projectile parent,MainlineSwordRole role,bool support,int basis,bool confluence) : EntitySource_Parent(parent)
{
    public Projectile Parent {get;}=parent;
    public MainlineSwordRole Role {get;}=role;
    public bool Support {get;}=support;
    public int Basis {get;}=basis;
    public bool Confluence {get;}=confluence;
}
