using Terraria.ID;

namespace ZenithReborn;

// 轻刃靠第二个敌人触发追斩，重刃靠仍有高生命的首击目标触发砸击。
public static class FalconBreakerRules
{
    public const int WingWindup=2,WingTravel=8,FallWindup=6,FallTravel=6,FallImpact=3;
    public const int BreakerLifePercent=75;
    public const float FallHeight=78f;
    private static readonly EarlySwordRule Falcon=new(ItemID.FalconBlade,EarlySwordKind.Falcon,
        "回翼追斩","首次主攻命中后，朝附近最近的可见其他敌人掠出弧斩，跳过原敌人及其分节，只伤及一个其他主体；遇墙停止。",
        false,.46f,.28f,36,72,1,1,1,14,128);
    private static readonly EarlySwordRule Breaker=new(ItemID.BreakerBlade,EarlySwordKind.Breaker,
        "镇锋重斩",$"首击后原敌人仍有至少{BreakerLifePercent}%生命时，在原落点预告并落下重刃，砸击至多伤及两个不同敌人主体，墙体截断冲击。",
        false,.85f,.52f,75,120,1,1,2,22,48);
    public static IReadOnlyList<EarlySwordRule> All {get;}=Array.AsReadOnly(new[]{Falcon,Breaker});
    public static EarlySwordRule For(EarlySwordKind kind)=>kind==EarlySwordKind.Falcon?Falcon:Breaker;
}
