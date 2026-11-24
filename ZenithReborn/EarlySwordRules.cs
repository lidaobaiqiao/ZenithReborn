using Terraria;
using Terraria.ID;

namespace ZenithReborn;

public enum EarlySwordKind : byte { None,Cactus,Ice,Grass,Volcano,Antlion,Gladius,Katana,Candy,Scimitar,Muramasa,LightsBane,MeteorPhase,CrystalPhase,Falcon,Breaker,Cutlass,Keybrand,Frostbrand,IceSickle }
public readonly record struct EarlySwordRule(int Type,EarlySwordKind Kind,string Name,string Action,bool Release,
    float OwnPower,float SupportPower,int OwnCooldown,int SupportCooldown,int OwnCount,int SupportCount,int Targets,int Life,float Range,
    int OwnHeal=0,int SupportHeal=0)
{
    public string Description=>OwnHeal>0
        ? $"{Action} 自身回复{OwnHeal}点、间隔{OwnCooldown/60f:0.##}秒，支援回复{SupportHeal}点、间隔{SupportCooldown/60f:0.##}秒。"
        : $"{Action} 自身{OwnCount}次×{OwnPower*100:0}%D、间隔{OwnCooldown/60f:0.##}秒；支援{SupportCount}次×{SupportPower*100:0}%D、间隔{SupportCooldown/60f:0.##}秒。D取发射主剑伤害快照，衍生不触发新的主攻收益。";
}
public readonly record struct EarlySwordProvider(EarlySwordRule Rule,bool Support)
{
    public float Power=>Support?Rule.SupportPower:Rule.OwnPower;
    public int Count=>Support?Rule.SupportCount:Rule.OwnCount;
    public int Cooldown=>Support?Rule.SupportCooldown:Rule.OwnCooldown;
    public int Heal=>Support?Rule.SupportHeal:Rule.OwnHeal;
}

// 肉前单剑的唯一参数与说明来源；不是新种族，不改变既有Swift/Frost/Nature和木矿规则。
public static class EarlySwordRules
{
    public const float NeedleSpeed=8f,NeedleRange=240f,GrassSpeed=16f,GrassCurve=.12f;
    public const float GrassAiLength=4f,VolcanoAiScale=2f;
    public const float AntlionSpeed=12f,AntlionSpread=.12f,AntlionGravity=.06f;
    public const float GladiusSpeed=12f,GladiusOffset=32f;
    public const float ScimitarSpeed=11f,ScimitarRange=176f;
    public const int MuramasaFirstCut=6,MuramasaSecondCut=10,MuramasaCutFrames=2;
    public const int LightsBaneWindup=5,LightsBaneCloseFrames=8;
    public static readonly EarlySwordRule[] All=[
        new(ItemID.CactusSword,EarlySwordKind.Cactus,"棘刺贯后","首次主攻命中向目标后方射出短距棘刺，跳过该次主目标。",false,.4f,.25f,45,90,2,1,1,(int)Math.Ceiling(NeedleRange/NeedleSpeed),NeedleRange),
        new(ItemID.IceBlade,EarlySwordKind.Ice,"寒光冰箭","飞行中发出原版冰箭，补直线中距攻击。",true,.5f,.3f,45,90,1,1,1,60,600),
        new(ItemID.BladeofGrass,EarlySwordKind.Grass,"回旋草叶","飞行中放出弯曲草叶，可穿过两个不同敌人主体。",true,.35f,.25f,45,90,1,1,2,60,640),
        new(ItemID.FieryGreatsword,EarlySwordKind.Volcano,"火山迸裂","首次主攻命中引发近身爆裂，至多伤及三个不同敌人主体。",false,.6f,.3f,45,90,1,1,3,30,80),
        new(ItemID.AntlionClaw,EarlySwordKind.Antlion,"砂牙散射","首次主攻命中后，从玩家身边向目标方向发射会下坠的短程砂牙；每枚命中一个敌人后消失。",false,.20f,.15f,60,120,3,2,1,50,600),
        new(ItemID.Gladius,EarlySwordKind.Gladius,"短锋突刺","首次主攻命中后朝目标刺出短程剑锋，命中一个敌人后消失。",false,.65f,.40f,45,90,1,1,1,14,48),
        new(ItemID.Katana,EarlySwordKind.Katana,"掠阵横斩","首次主攻命中后，以目标为起点扫过前方，最多伤及两个其他敌人主体；同一敌人的分节不会多计。",false,.45f,.25f,45,90,1,1,2,10,88),
        new(ItemID.CandyCaneSword,EarlySwordKind.Candy,"回甘","受伤时首次主攻命中有效敌人会回复生命。禁疗、满血和雕像敌人不消耗次数。",false,0,0,180,300,0,0,0,0,0,3,2),
        new(ItemID.DyeTradersScimitar,EarlySwordKind.Scimitar,"牵线回刃","首次主攻命中后，回刃从目标朝当时的玩家位置掠回，遇墙停止，最多伤及沿途两个其他敌人主体。",false,.50f,.30f,45,90,1,1,2,(int)(ScimitarRange/ScimitarSpeed)+1,ScimitarRange),
        new(ItemID.Muramasa,EarlySwordKind.Muramasa,"交锋留痕","首次主攻命中会在原处留下蓝色预兆，随后沿两条交叉方向先后斩出。斩线被墙截断，两道共命中至多两个敌人主体，各一次。",false,.55f,.30f,54,90,1,1,2,16,56),
        new(ItemID.LightsBane,EarlySwordKind.LightsBane,"幽影合刃","首次主攻命中后，两侧幽刃向原落点加速合拢，墙体限制各侧起点，合刃共伤及一个敌人主体。",false,.65f,.35f,48,90,1,1,1,18,54)];
    public static EarlySwordRule For(EarlySwordKind kind)=>kind switch
    {
        EarlySwordKind.MeteorPhase or EarlySwordKind.CrystalPhase=>PhaseSwordRules.For(kind),
        EarlySwordKind.Falcon or EarlySwordKind.Breaker=>FalconBreakerRules.For(kind),
        EarlySwordKind.Cutlass or EarlySwordKind.Keybrand=>SequenceBladeRules.For(kind),
        EarlySwordKind.Frostbrand or EarlySwordKind.IceSickle=>ColdSwordRules.For(kind),
        _=>All.FirstOrDefault(r=>r.Kind==kind)
    };
    public static EarlySwordRule ForItem(int type)=>PhaseSwordRules.TryGet(type,out var phase)
        ? phase.Rule : WeaponRules.FirstOrDefault(r=>r.Type==type);
    public static IEnumerable<EarlySwordRule> WeaponRules=>All.Concat(FalconBreakerRules.All).Concat(SequenceBladeRules.All).Concat(ColdSwordRules.All);
    public static IEnumerable<EarlySwordProvider> Providers(SoulItem soul,int host)
    {
        foreach(var rule in All)
        {
            if(SoulWeaponProvider.Provides(soul,host,rule.Type,out bool support))yield return new(rule,support);
        }
    }
}
