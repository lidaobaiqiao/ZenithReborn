using Terraria.ID;

namespace ZenithReborn;

// 两把剑都消耗两次真实主攻首击，短弯刀要求转火，钥匙剑要求专注同一低生命主体。
public static class SequenceBladeRules
{
    public const int BoardingWindow=90, KeyWindow=150, KeyLifePercent=50;
    public const int BoardingWindup=2, BoardingTravel=7, KeyWindup=6, KeyStrikeFrames=3;
    private static readonly EarlySwordRule Cutlass=new(ItemID.Cutlass,EarlySwordKind.Cutlass,"跳舷连斩",
        "1.5秒内连续两把主攻首击命中相邻且互相可见的不同敌人，沿两次落点补斩，最多伤及两个主体；墙体截断。",
        false,.56f,.32f,48,84,1,1,2,15,176);
    private static readonly EarlySwordRule Keybrand=new(ItemID.Keybrand,EarlySwordKind.Keybrand,"破锁回击",
        "2.5秒内连续两把主攻首击命中同一敌人，且两次打完后该敌人均不高于50%生命，第二击落点亮起钥印。短暂蓄光后只伤及被锁定的原敌人。",
        false,.82f,.48f,66,108,1,1,1,16,32);
    public static IReadOnlyList<EarlySwordRule> All {get;}=Array.AsReadOnly(new[]{Cutlass,Keybrand});
    public static EarlySwordRule For(EarlySwordKind kind)=>kind==EarlySwordKind.Cutlass?Cutlass:Keybrand;
}
