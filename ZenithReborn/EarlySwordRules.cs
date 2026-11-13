using Terraria;
using Terraria.ID;

namespace ZenithReborn;

public enum EarlySwordKind : byte { None,Cactus,Ice,Grass,Volcano }
public readonly record struct EarlySwordRule(int Type,EarlySwordKind Kind,string Name,string Action,bool Release,
    float OwnPower,float SupportPower,int OwnCooldown,int SupportCooldown,int OwnCount,int SupportCount,int Targets,int Life,float Range)
{
    public string Description=>$"{Action} 自身{OwnCount}次×{OwnPower*100:0}%D、间隔{OwnCooldown/60f:0.##}秒；支援{SupportCount}次×{SupportPower*100:0}%D、间隔{SupportCooldown/60f:0.##}秒。D取发射主剑伤害快照，衍生不触发新的主攻收益。";
}
public readonly record struct EarlySwordProvider(EarlySwordRule Rule,bool Support)
{
    public float Power=>Support?Rule.SupportPower:Rule.OwnPower;
    public int Count=>Support?Rule.SupportCount:Rule.OwnCount;
    public int Cooldown=>Support?Rule.SupportCooldown:Rule.OwnCooldown;
}

// 肉前四剑的唯一参数与说明来源；不是新种族，不改变既有Swift/Frost/Nature和木矿规则。
public static class EarlySwordRules
{
    public const float NeedleSpeed=8f,NeedleRange=240f,GrassSpeed=16f,GrassCurve=.12f;
    public const float GrassAiLength=4f,VolcanoAiScale=2f;
    public static readonly EarlySwordRule[] All=[
        new(ItemID.CactusSword,EarlySwordKind.Cactus,"棘刺贯后","首次主攻命中向目标后方射出短距棘刺，跳过该次主目标。",false,.4f,.25f,45,90,2,1,1,(int)Math.Ceiling(NeedleRange/NeedleSpeed),NeedleRange),
        new(ItemID.IceBlade,EarlySwordKind.Ice,"寒光冰箭","飞行中发出原版冰箭，补直线中距攻击。",true,.5f,.3f,45,90,1,1,1,60,600),
        new(ItemID.BladeofGrass,EarlySwordKind.Grass,"回旋草叶","飞行中放出弯曲草叶，可穿过两个不同敌人主体。",true,.35f,.25f,45,90,1,1,2,60,640),
        new(ItemID.FieryGreatsword,EarlySwordKind.Volcano,"火山迸裂","首次主攻命中引发近身爆裂，至多伤及三个不同敌人主体。",false,.6f,.3f,45,90,1,1,3,30,80)];
    public static EarlySwordRule For(EarlySwordKind kind)=>All.FirstOrDefault(r=>r.Kind==kind);
    public static IEnumerable<EarlySwordProvider> Providers(SoulItem soul,int host)
    {
        foreach(var rule in All)
        {
            bool own=host==rule.Type&&soul.TraitEnabled(host);
            if(own)yield return new(rule,false);
            else if(soul.TraitSupports.Any(i=>i.type==rule.Type))yield return new(rule,true);
        }
    }
}
