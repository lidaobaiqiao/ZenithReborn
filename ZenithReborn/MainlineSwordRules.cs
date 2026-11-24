using Terraria;
using Terraria.ID;

namespace ZenithReborn;

public enum MainlineSwordRole : byte { None,NightArc,NightSpin,DayArc,DayVisual,TerraCore,TerraEcho,DuskArc }
public readonly record struct MainlineSwordRule(int Type,string Name,int OwnCooldown,int SupportCooldown)
{
    public string Description=>Type switch{
        ItemID.NightsEdge=>"释放以玩家为中心的永夜护弧；自身40%D，支援25%D，至多命中2个不同主体，每个主体一次。",
        ItemID.TrueNightsEdge=>"释放以玩家为中心的护身夜弧与回旋刃；自身55%/30%D，支援30%/15%D。夜弧至多2主体、旋刃至多3主体，每个弹体对同一主体一次。",
        ItemID.TrueExcalibur=>"释放以玩家为中心的破晓金弧及零伤辅助弧；自身70%D与15穿甲，支援40%D与8穿甲。伤害弧至多4主体，每个主体一次。",
        _=>"从本次主剑出刃点向选点释放一发50%D泰拉剑气，至多3主体，沿原版每命中后后续伤害乘75%。自身泰拉主攻与两把真剑同时有效寄宿时，核心第8帧分出两道各18%D侧向余波，各至多2主体；余波不再分裂。"};
    public string FullDescription=>$"{Description} 基础间隔自身{OwnCooldown/60f:0.##}秒、支援{SupportCooldown/60f:0.##}秒；D取实际发射主剑的出生伤害快照，暴击继承实际来源。"+
        (Type==ItemID.TerraBlade?"支援泰拉不触发合流，换魂、撤下组合或核心撞墙会取消未释放余波。":"")+"衍生不产生新的主攻收益。";
}

// 永夜、真永夜、真断钢与泰拉的唯一规则表；原生外观/AI保留，提供者预算与升级合流归本模块。
public static class MainlineSwordRules
{
    public const int EchoDelay=8;
    public const float EchoSpread=.12f,TerraSpeed=60f,NightSpinSpeed=14f,EchoOwnPower=.18f;
    public static readonly MainlineSwordRule[] All=[
        new(ItemID.NightsEdge,"永夜护弧",45,90),
        new(ItemID.TrueNightsEdge,"暮夜护环",60,120),
        new(ItemID.TrueExcalibur,"破晓金锋",45,90),
        new(ItemID.TerraBlade,"双曜合流",30,45)];
    public static bool IsMember(int type)=>All.Any(r=>r.Type==type);
    public static bool HasConfluence(SoulItem soul)=>soul?.Attached==true&&
        soul.TraitItems.Any(i=>i.type==ItemID.TrueNightsEdge)&&soul.TraitItems.Any(i=>i.type==ItemID.TrueExcalibur);
    public static int NativeType(MainlineSwordRole role)=>role switch{
        MainlineSwordRole.DuskArc or MainlineSwordRole.NightArc=>972,MainlineSwordRole.NightSpin=>973,
        MainlineSwordRole.DayArc=>983,MainlineSwordRole.DayVisual=>982,
        MainlineSwordRole.TerraCore or MainlineSwordRole.TerraEcho=>985,_=>0};
    public static bool UsesNativeType(int type)=>type is 972 or 973 or 982 or 983 or 985;
    public static int TargetLimit(MainlineSwordRole role)=>role switch{
        MainlineSwordRole.DuskArc or MainlineSwordRole.NightArc or MainlineSwordRole.TerraEcho=>2,
        MainlineSwordRole.DayArc=>4,MainlineSwordRole.DayVisual or MainlineSwordRole.None=>0,_=>3};
    public static float Power(MainlineSwordRole role,bool support)=>role switch{
        MainlineSwordRole.DuskArc=>support?.25f:.40f,
        MainlineSwordRole.NightArc=>support?.30f:.55f,MainlineSwordRole.NightSpin=>support?.15f:.30f,
        MainlineSwordRole.DayArc=>support?.40f:.70f,MainlineSwordRole.DayVisual=>0,
        MainlineSwordRole.TerraCore=>.50f,MainlineSwordRole.TerraEcho=>EchoOwnPower,_=>0};
}
