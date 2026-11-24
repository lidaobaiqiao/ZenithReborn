using Microsoft.Xna.Framework;
using Terraria.ID;

namespace ZenithReborn;

public readonly record struct PhaseSwordStyle(EarlySwordRule Rule, Color Color);

// 两档能力沿用图鉴的七色名册。颜色只决定剑光，同档共用一份冷却和主体预算。
public static class PhaseSwordRules
{
    public const int MeteorWindup=3, MeteorTravel=7, CrystalWindup=4, CrystalTravel=6, CrystalTurn=2;
    private static readonly EarlySwordRule Meteor = new(ItemID.BluePhaseblade, EarlySwordKind.MeteorPhase,
        "陨光贯线", "首次主攻命中后，剑光沿玩家到敌人的方向继续向前，跳过原敌人及其分节，命中最多一个其他敌人。遇墙截断，同档七色共用冷却。",
        false,.55f,.30f,42,84,1,1,1,15,96);
    private static readonly EarlySwordRule Crystal = new(ItemID.BluePhasesaber, EarlySwordKind.CrystalPhase,
        "晶光折返", "首次主攻命中后，在前方送出蓄光，短暂停顿后折返；只有回扫造成伤害，同一道剑光最多命中两个敌人主体。遇墙截断，同档七色共用冷却。",
        false,.68f,.38f,54,96,1,1,2,23,128);
    public static IReadOnlyList<EarlySwordRule> All { get; } = Array.AsReadOnly(new[]{Meteor,Crystal});

    private static readonly Color[] Colors = [new(74,153,255),new(255,82,91),new(86,221,127),new(186,116,255),
        new(204,225,245),new(254,218,74),new(255,151,69)];
    private static readonly Dictionary<int,PhaseSwordStyle> ByType = BuildStyles();

    private static Dictionary<int,PhaseSwordStyle> BuildStyles()
    {
        var styles = new Dictionary<int,PhaseSwordStyle>();
        foreach(var rule in All)
        {
            WeaponCatalogue.TryGet(rule.Type,out var entry);
            for(int index=0;index<entry.Types.Count;index++)styles.Add(entry.Types[index],new(rule,Colors[index]));
        }
        return styles;
    }

    public static bool TryGet(int type,out PhaseSwordStyle style)=>ByType.TryGetValue(type,out style);
    internal static EarlySwordRule For(EarlySwordKind kind)=>kind==EarlySwordKind.MeteorPhase?Meteor:Crystal;
}
