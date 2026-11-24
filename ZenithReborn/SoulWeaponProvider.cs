using Terraria;

namespace ZenithReborn;

// 具名武器能力的共同提供资格：只认实际有效主槽或支援，不借用暂停/取回物品。
public static class SoulWeaponProvider
{
    public static bool TryGet(SoulItem soul,int hostType,int providerType,out Item item,out bool support)
    {
        item=null;support=false;
        if(soul?.Attached!=true)return false;
        if(hostType==providerType)
            item=soul.TraitMains.FirstOrDefault(i=>i.type==providerType);
        if(item!=null)return true;
        item=soul.TraitSupports.FirstOrDefault(i=>i.type==providerType);support=item!=null;return support;
    }
    public static bool Provides(SoulItem soul,int hostType,int providerType,out bool support)=>
        TryGet(soul,hostType,providerType,out _,out support);
}
