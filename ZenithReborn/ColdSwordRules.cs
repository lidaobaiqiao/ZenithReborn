using Terraria.ID;

namespace ZenithReborn;

// 困难模式寒霜武器的触发、时相和用途，由战斗与图鉴共同读取。
public static class ColdSwordRules
{
    public const int ForkWindup=3,ForkTravel=9;
    public const float ForkAngle=.23f,ForkWidth=13f;
    public const int FirstPulse=8,SecondPulse=20,PulseFrames=5;
    public const float FirstInnerRadius=14f,FirstOuterRadius=34f,SecondInnerRadius=32f,RingWidth=5f;

    private static readonly EarlySwordRule Frostbrand=new(ItemID.Frostbrand,EarlySwordKind.Frostbrand,
        "双棱裂锋","首次主攻命中后，两道冰锋从落点向远离玩家的方向分开推进。原敌人及其分节不再受击；墙挡住哪一侧，那一侧就停止，两道合计至多命中两个敌人主体。",
        false,.58f,.34f,48,84,1,1,2,18,150);
    private static readonly EarlySwordRule IceSickle=new(ItemID.IceSickle,EarlySwordKind.IceSickle,
        "驻霜回旋","首次主攻命中后，镰影停在原处，依次扫过内圈和外圈。实心墙截断霜环，原目标可受击，两个圈合计至多命中两个不同敌人主体。",
        false,.66f,.38f,84,132,1,1,2,30,58);
    public static IReadOnlyList<EarlySwordRule> All {get;}=Array.AsReadOnly(new[]{Frostbrand,IceSickle});
    public static EarlySwordRule For(EarlySwordKind kind)=>kind==EarlySwordKind.Frostbrand?Frostbrand:IceSickle;
}
