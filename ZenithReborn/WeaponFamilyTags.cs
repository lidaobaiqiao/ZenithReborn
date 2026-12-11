namespace ZenithReborn;

[Flags]
internal enum SwordFamily { None = 0, Flying = 1, Holy = 2, Living = 4, Wood = 8, Ore = 16 }

// 武器族归属的唯一来源：tooltip 的「所属种族」行、图鉴或其他展示都从这里取，避免各处各写一套名册。
// 只读查询，不读写任何战斗状态、不缓存寄宿结果，任何界面调用都安全。
// 拼接顺序固定为 飞刃族 → 神圣天堂族 → 剑灵 → 木质族 → 矿石族，
// 多族武器（例如珍珠木剑同时是木质与神圣天堂）保证显示顺序与文本稳定。
public static class WeaponFamilyTags
{
    private static readonly SwordFamily[] FamilyOrder =
        [SwordFamily.Flying, SwordFamily.Holy, SwordFamily.Living, SwordFamily.Wood, SwordFamily.Ore];

    internal static SwordFamily Membership(int type)
    {
        if (type <= 0) return SwordFamily.None;
        SwordFamily result = SwordFamily.None;
        if (FlyingBladeFamily.IsMember(type)) result |= SwordFamily.Flying;
        if (HolyHeavenFamily.IsMember(type)) result |= SwordFamily.Holy;
        if (LivingArmamentFamily.IsMember(type)) result |= SwordFamily.Living;
        if (WoodTypes.IsWood(type)) result |= SwordFamily.Wood;
        if (OreFamily.IsOre(type)) result |= SwordFamily.Ore;
        return result;
    }

    internal static string Name(SwordFamily family) => family switch
    {
        SwordFamily.Flying => "飞刃族",
        SwordFamily.Holy => "神圣天堂族",
        SwordFamily.Living => "剑灵",
        SwordFamily.Wood => "木质族",
        SwordFamily.Ore => "矿石族",
        _ => "",
    };

    internal static SwordFamily FirstFamily(SwordFamily families) =>
        FamilyOrder.FirstOrDefault(family => (families & family) != 0);

    public static string Of(int type)
    {
        SwordFamily families = Membership(type);
        return families == SwordFamily.None ? "" :
            string.Join("、", FamilyOrder.Where(family => (families & family) != 0).Select(Name));
    }

    public static bool IsAny(int type) => Membership(type) != SwordFamily.None;

    // 界面与 tooltip 共用的说明行；不属于任何族时返回空串，调用方据此跳过这一行。
    // 传入 soul 时会补一句"为什么没生效"——族成员寄宿了但条件没满足时，不说明会被当成功能坏了。
    public static string Line(int type,SoulItem soul=null)
    {
        string names=Of(type);
        if(names.Length==0)return "";
        return "所属种族："+names+ActivationHint(type,soul);
    }

    // 飞刃族按数量分阶（1/2/4/6/8/10），这里顺带显示当前阶位与下一个门槛，省得玩家猜。
    private static string ActivationHint(int type,SoulItem soul)
    {
        if(soul==null || !soul.Attached || !FlyingBladeFamily.IsMember(type))return "";
        int stage=FlyingBladeFamily.Stage(soul);
        if(stage<=0)return "";
        int count=FlyingBladeFamily.Count(soul);
        return stage<FlyingBladeFamily.Stages.Length
            ?$"（第{stage}阶 · {count}/{FlyingBladeFamily.Stages[stage]}把）"
            :$"（第{stage}阶 · 满阶）";
    }
}
