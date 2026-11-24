namespace ZenithReborn;

// 剑灵成长只调整召唤体的索敌、走位、攻击节奏和目标分配，不改原武器伤害或存档。
public readonly record struct LivingArmamentGrowth(int Count,int Tier,int SearchRange,float Follow,float AttackSpeed,bool SpreadTargets,bool FormationTrail);

public static class LivingArmamentProgression
{
    public static readonly int[] Thresholds=[1,2,4,6,8];
    public static readonly string[] StageNames=["未激活","唤兵","远猎","迅击","分灵","灵阵"];
    public static LivingArmamentGrowth For(SoulItem soul)
    {
        int count=LivingArmamentFamily.Count(soul),tier=0;
        for(int i=0;i<Thresholds.Length;i++)if(count>=Thresholds[i])tier=i+1;
        return new LivingArmamentGrowth(count,tier,tier>=2?1100:900,tier>=2?.16f:.12f,
            count>=8?1.25f:count>=4?1.12f:1f,count>=6,count>=8);
    }
    public static string StageDescription(int tier)=>tier switch
    {
        1=>"每个有效主攻槽生成对应剑灵，自动索敌并使用原物品、前缀和玩家攻击流程。",
        2=>"索敌距离由900像素提高到1100像素，召唤体跟随与回位更迅速。",
        4=>"剑灵近战攻击速度倍率提高至1.12，仍保留各武器自己的伤害与动作。",
        6=>"多个敌人进入范围时按剑位分配目标；只有一个有效目标时仍协同集火。",
        8=>"攻击速度倍率提高至1.25，护主阵型收紧并显示剑灵残影。",
        _=>"寄宿第一把剑灵成员后激活。"
    };
    public static int NextThreshold(int tier)=>tier>=0&&tier<Thresholds.Length?Thresholds[tier]:0;
    public static string NextDescription(SoulItem soul)
    {
        var growth=For(soul);int next=NextThreshold(growth.Tier);
        return next==0?"五档均已激活，继续调整主攻与支援构筑。":$"下一档需要 {next} 种成员：{StageDescription(next)}";
    }
}
