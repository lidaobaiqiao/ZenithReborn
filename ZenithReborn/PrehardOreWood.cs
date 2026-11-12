using Terraria;
using Terraria.ID;

namespace ZenithReborn;

// 与木质自有伤害的连接：只改变新快照与自有强度通道，转移预算保持原值。
public static class PrehardOreWood
{
    public static float BeginApplication(PrehardOreLoadout loadout,WoodContribution state)
    {
        if(!loadout.Has(ItemID.GoldShortsword))return 1;
        state.CatalysisApplications++;
        if(state.CatalysisApplications<4)return 1;
        state.CatalysisApplications=0;return 1.2f;
    }
    public static float ChannelBonus(PrehardOreLoadout loadout,WoodContribution state)
    {
        float bonus=loadout.Has(ItemID.TungstenBroadsword)?.1f:0;
        if(loadout.Has(ItemID.GoldBroadsword))
            bonus+=.03f*((state.Time[3]>0?1:0)+(state.Time[6]>0?1:0));
        return bonus;
    }
}
