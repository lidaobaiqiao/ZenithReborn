using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 剑魂攻速成长只读取本魂个人机械铭刻与当前Flow，不读取世界Boss标记，也不改写物品伤害或存档字段。
internal static class SoulCadence
{
    internal const float StartSpeed=.65f;
    internal const float MechanicalRecovery=.35f;
    internal const float FlowBonus=.20f;

    // 三组机械记录分别恢复一部分起步攻速；双子魔眼必须两只齐全才由SoulProgress.Mechs计为一组。
    internal static float MechanicalBase(int kills)
    {
        int groups=SoulProgress.Mechs(kills);
        return StartSpeed+MechanicalRecovery*groups/3f;
    }

    internal static string ProgressDescription(SoulItem soul)
    {
        int groups=SoulProgress.Mechs(soul.Kills);
        return $"个人机械铭刻{groups}/3，基础攻速×{MechanicalBase(soul.Kills):0.00}；三组齐后Flow最高再加速20%，未齐时Flow不倒扣攻速。";
    }

    internal static float Multiplier(SoulItem soul,Player player,float flow)
    {
        int groups=SoulProgress.Mechs(soul.Kills);
        float speed=MechanicalBase(soul.Kills);
        // 三组机械记录齐后，连续出手才提供额外加速；未齐时Flow继续积攒和衰减，但不会倒扣攻速。
        if(groups==3)speed*=1+FlowBonus*MathHelper.Clamp(flow,0,1);
        // 森林之力与迅捷支援沿用既有独立乘区，不被机械成长覆盖。
        return speed*(1+ForestPower.SpeedBonus(player))*(1+SoulJiansuTracks.Read(soul).SpeedBonus)/
            (soul.TraitSupports.Any(i=>WeaponFamilies.Of(i.type)==BladeFamily.Swift)?.85f:1);
    }
}
