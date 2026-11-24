using Terraria;

namespace ZenithReborn;

// 只对完整克隆尝试寄宿，复用真实校验与容量规则；预览不能登记正式收藏或改写玩家物品。
public sealed record SoulArmoryPreview(bool Allowed,string Reason,int DamageDelta,int CritDelta,int MainCount,int MainCapacity,int SupportCapacity)
{
    public static IEnumerable<int> BackpackItems(Player player) => Enumerable.Range(0, 50)
        .Where(index => SoulItem.CanHost(player.inventory[index]));

    public static SoulArmoryPreview Evaluate(SoulItem source,int slot,Item candidate)
    {
        Item outgoing=source.ItemAt(slot);
        bool allowed=TrySwapCopy(source,slot,candidate,out var copy,out string reason);
        return new(allowed,reason,candidate.damage-(outgoing.IsAir?0:outgoing.damage),
            candidate.crit-(outgoing.IsAir?0:outgoing.crit),copy.Active.Count(),
            copy.Capacity+copy.BonusCapacity+copy.CrownCapacity+(copy.LegendaryOn?1:0),copy.SupportCapacity);
    }

    internal static bool TrySwapCopy(SoulItem source,int slot,Item candidate,out SoulItem copy,out string reason)
    {
        copy=(SoulItem)source.Item.Clone().ModItem;
        Item incoming=candidate.Clone();
        return copy.TrySwapHost(slot,ref incoming,out reason);
    }
}
