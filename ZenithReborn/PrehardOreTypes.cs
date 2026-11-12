using Terraria;
using Terraria.ID;

namespace ZenithReborn;

public readonly record struct PrehardOreTrait(int Type,string Title,string Description);
public readonly record struct PrehardOreLoadout(int Mask)
{
    public bool Has(int type)=>PrehardOreTypes.Index(type) is int index&&index>=0&&(Mask&(1<<index))!=0;
}

// 肉前十六剑的规则与参数。铜锡既有材质联动保留，新能力按具体剑型去重激活。
public static class PrehardOreTypes
{
    public const int GuardFrames=180,GuardCooldown=180,ReturnFrames=180,ReturnCooldown=120;
    public static IReadOnlyList<PrehardOreTrait> All {get;}=Array.AsReadOnly(new[]{
        new PrehardOreTrait(ItemID.CopperShortsword,"初心","保留近身180像素内主攻伤害+20%，并参与铜质剑的实体剑影百炼积攒。"),
        new PrehardOreTrait(ItemID.CopperBroadsword,"导流","已登记的附属能力冷却缩短5%：附魔/星怒剑气、支援专属射弹和肉后矿石能力；不缩短命中免疫或状态施加节流。保留铜质叠影入阵。"),
        new PrehardOreTrait(ItemID.TinShortsword,"延展","新施加的本剑魂瘴毒与烬燃持续时间+10%，最多8秒；不反复延长旧快照。保留锡质阵内增辉。"),
        new PrehardOreTrait(ItemID.TinBroadsword,"保温","本剑魂飞刃印记的续期时间+20%，从3秒变为3.6秒；不延长爆发冷却。保留锡质阵内增辉。"),
        new PrehardOreTrait(ItemID.IronShortsword,"穿孔","本剑魂主攻额外固定穿甲+3，按引擎通道与其他穿甲合并。"),
        new PrehardOreTrait(ItemID.IronBroadsword,"锻芯","合法主攻命中时获得一次铁护：抵挡下次受伤的部分伤害，至少保留1点；额度为来源主剑伤害40%，最多生命上限8%且不超过40。持续3秒，同魂3秒冷却，换魂或特性失效清除。"),
        new PrehardOreTrait(ItemID.LeadShortsword,"压甲","本剑魂主攻额外忽略5%防御，先比例后固定穿甲；不修改敌人基础防御。"),
        new PrehardOreTrait(ItemID.LeadBroadsword,"咬合","目标有本剑魂的盐蚀或蚀枯时，主攻来源伤害+6%；不按状态数量叠加。"),
        new PrehardOreTrait(ItemID.SilverShortsword,"锐银","本剑魂主攻暴击伤害增加10个百分点：基础2倍变为2.10倍。"),
        new PrehardOreTrait(ItemID.SilverBroadsword,"精准","每把主攻武器在自身暴击率基础上增加3个百分点，不影响其他手持武器。"),
        new PrehardOreTrait(ItemID.TungstenShortsword,"锚击","主攻击退+20%；目标完全不能被击退时，改为额外固定穿甲+2。"),
        new PrehardOreTrait(ItemID.TungstenBroadsword,"淬毒","新施加的本剑魂瘴毒/烬燃强度通道+10%，与森林成长、蚀枯和众彩加法合并；不放大转移来的预算。"),
        new PrehardOreTrait(ItemID.GoldShortsword,"催化","对同一目标每第四次合法施加本剑魂瘴毒或烬燃，该次新伤害快照增强20%。两通道同批算一次；不累乘旧快照，状态全部过期后重新计数。"),
        new PrehardOreTrait(ItemID.GoldBroadsword,"众彩","本剑魂当前每种伤害通道（瘴毒、烬燃）使新施加的自有DoT强度通道+3%，最多+6%；纯弱化印记不计数，转移预算不放大。"),
        new PrehardOreTrait(ItemID.PlatinumShortsword,"镀锋","有真实来源的附属弹幕来源伤害+10%；不增强主攻、实体剑影、DoT或直伤型印记爆发。"),
        new PrehardOreTrait(ItemID.PlatinumBroadsword,"回火","本剑魂附属弹幕命中后，给同一来源主槽保存一次下次主攻伤害+8%，3秒失效。每个来源独立2秒冷却，不能把奖励转给其他主剑。")
    });
    private static readonly IReadOnlyDictionary<int,int> byType=All.Select((e,i)=>(e.Type,Index:i)).ToDictionary(p=>p.Type,p=>p.Index);
    public static int Index(int type)=>byType.GetValueOrDefault(type,-1);
    public static PrehardOreLoadout For(SoulItem soul)
    {
        int mask=0;if(soul?.Attached!=true||!soul.Active.Any())return new(0);
        foreach(var item in soul.TraitItems){int index=Index(item.type);if(index>=0)mask|=1<<index;}
        return new(mask);
    }
    public static bool Enabled(SoulItem soul,int type)=>For(soul).Has(type);
    // 帧数用整数比例向上取整，避免180×1.2的浮点误差多延长一帧。
    public static int Cooldown(SoulItem soul,int frames)=>Math.Max(1,Enabled(soul,ItemID.CopperBroadsword)?(int)(((long)frames*95+99)/100):frames);
    public static int DotFrames(SoulItem soul,int frames)=>DotFrames(For(soul),frames);
    public static int DotFrames(PrehardOreLoadout loadout,int frames)=>(int)Math.Clamp(loadout.Has(ItemID.TinShortsword)?((long)frames*11+9)/10:frames,1,480);
    public static int MarkFrames(SoulItem soul,int frames)=>Enabled(soul,ItemID.TinBroadsword)?(int)(((long)frames*6+4)/5):frames;
    public static int CritBonus(SoulItem soul)=>Enabled(soul,ItemID.SilverBroadsword)?3:0;
}
