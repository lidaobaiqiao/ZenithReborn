using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;

namespace ZenithReborn;

public readonly record struct NativeBladeLaunch(Vector2 TargetOffset, int BaseDamage);

// 保留引擎的物品来源接口，同时携带真正发射的寄宿对象；同类型旧档物品不能冒用前一个槽。
public sealed class SoulPrimarySpawn : EntitySource_ItemUse
{
    public Item Host {get;}
    public FlyingBladeBirth? FlyingBirth {get;}
    public FlyingBladeFlight? FlyingFlight {get;}
    public NativeBladeLaunch? NativeLaunch { get; }
    public SoulPrimarySpawn(Player player,SoulItem soul,Item host,FlyingBladeBirth? flyingBirth=null,FlyingBladeFlight? flyingFlight=null,
        NativeBladeLaunch? nativeLaunch=null):base(player,soul.Item)
    {Host=host;FlyingBirth=flyingBirth;FlyingFlight=flyingFlight;NativeLaunch=nativeLaunch;}
}
