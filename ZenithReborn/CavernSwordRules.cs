using Terraria.ID;

namespace ZenithReborn;

// 洞穴双剑的提供条件与参数；控制和追斩各有职责，不占用四剑弹体种类。
public static class CavernSwordRules
{
    public const int BoneOwnFrames=12,BoneSupportFrames=6,BoneResistanceFrames=150;
    public const int BoneOwnCooldown=90,BoneSupportCooldown=180;
    public const int BloodOwnCooldown=60,BloodSupportCooldown=120,BloodDelay=10,BloodLife=24;
    public const float BloodOwnPower=.45f,BloodSupportPower=.25f,BloodReach=160;
    public static readonly (int Type,string Name,string Description)[] All=[
        (ItemID.BoneSword,"洞穴断步","首次主命中让可击退的普通地面敌人短暂驻步，保留重力；自身12帧、支援6帧。敌人共享150帧抗控，自身间隔1.5秒、支援3秒；Boss、分节或飞行敌人不受控。"),
        (ItemID.BloodButcherer,"血嗅回切","首次主命中半血以下敌人，10帧后向原主体补一次短距追斩；自身45%D、间隔1秒，支援25%D、间隔2秒。D取发射主剑快照；原目标死亡、换魂或离开落点160像素即取消，不转火，不新增直接治疗。")];
    public static bool Provides(SoulItem soul,int hostType,int providerType,out bool support)
    {
        support=false;if(soul==null)return false;
        if(hostType==providerType&&soul.TraitEnabled(hostType))return true;
        support=soul.TraitSupports.Any(i=>i.type==providerType);return support;
    }
}
