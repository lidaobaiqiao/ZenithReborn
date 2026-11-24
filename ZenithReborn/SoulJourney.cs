using Terraria;

namespace ZenithReborn;

public enum JourneyAction { Hosting, Core, Seals, Catalogue, Environments, Attachment }
public sealed record SoulJourneyObjective(string Key,string Title,string Description,string Button,JourneyAction Action,int ItemType=0,SoulCurse? Curse=null);

// 旅程只组织这枚剑魂已经拥有的事实，不读取世界击败标记，不保存另一套任务进度。
public static class SoulJourney
{
    public static SoulJourneyObjective Read(SoulItem soul)
    {
        if(!soul.Attached)return new("attachment","先让微光站稳","白天地表携带残魂，使用不消耗的凝胶信物；与友善史莱姆王对话，接受「附着」。没有信物时，可在工作台用凝胶10和坠落之星1制作。","聆听史莱姆王",JourneyAction.Attachment);
        if(!soul.Active.Any())return new("first-host","给剑魂一把能出战的剑","附着已经完成，但当前没有有效主攻。进入武器寄宿，选择已解锁的普通剑位，再从随身剑库放入真实武器。支援提供特性，需要主攻才能出手；暂停槽中的物品可空手取回。","安排主攻武器",JourneyAction.Hosting);
        int core=SoulProgress.RecoverableCore(soul);
        if(core>=0)return new("core-"+core,"让胜利化作剑位",$"{SoulProgress.CoreNames[core]}魂芯的胜利已由这枚剑魂亲自铭刻。可以融入背包中的魂芯；若已遗失，可凭这份胜利补办并融入，不需要重新刷取。","融入"+SoulProgress.CoreNames[core]+"魂芯",JourneyAction.Core);
        if(soul.Capacity<10)
        {
            var gate=SoulProgress.SlotGates[soul.Capacity-1];
            int missing=gate.Kills&~soul.Kills;
            SoulCurse? curse=(missing&SoulProgress.Eye)!=0?SoulCurse.Binding:
                (missing&SoulProgress.Evil)!=0?null:(missing&SoulProgress.Skeleton)!=0?SoulCurse.Sheathing:
                (missing&SoulProgress.Flesh)!=0?SoulCurse.Bluntness:(missing&SoulProgress.Mechanical)!=0?SoulCurse.Solitude:
                (missing&(SoulProgress.Flower|SoulProgress.Temple))!=0?SoulCurse.Thinblade:
                (missing&SoulProgress.Cultist)!=0?SoulCurse.Switching:SoulCurse.Binding;
            return new("gate-"+soul.Capacity,"下一段旅程 · "+gate.Name,SoulProgress.Missing(soul,soul.Capacity)+"。让这枚剑魂参与战斗并留在背包中；世界原有胜利不会替它取得个人铭刻。普通剑位与六封印有各自条件，可在下方路线和封印页分别查看。","查看挑战与铭刻",JourneyAction.Seals,Curse:curse);
        }
        if(!soul.Awakened)
        {
            int[] missing=SoulProgress.ZenithWeapons.Where(type=>!soul.Hosts.Take(soul.Capacity).Any(i=>i.type==type)).ToArray();
            string names=string.Join("、",missing.Select(Lang.GetItemNameValue));
            return new("awakening","十把剑，拼回同一个名字","十个普通剑位已经解封。将十把天顶材料剑同时放入这十个普通主槽，完成永久复生；支援或奖励位不能替代。当前还缺："+names+"。复生后可自由更换寄宿武器，不必一直保留材料阵容。","查阅缺少的材料剑",JourneyAction.Catalogue,missing.FirstOrDefault());
        }
        foreach(SoulCurse curse in Enum.GetValues<SoulCurse>())
            if(SoulCurses.Count(soul,curse)<SoulCurses.Groups[(int)curse].Length)
                return new("seal-"+curse,"复生之后 · 找回剩下的回声","永久复生已经完成，仍可更换构筑继续冒险。"+SoulCurses.Names[(int)curse]+"还有未铭刻的挑战；旧档保留的能力不等于亲自取得这些回忆。组内击败顺序自由，新的胜利会补全这一章。","翻开这段记忆",JourneyAction.Seals,Curse:curse);
        int environments=EnvironmentRules.Count(soul.EnvironmentCollection);
        if(environments<21)return new("exploration","把大陆也带进剑魂",$"六封印的个人铭刻已经齐全。当前发现{environments}/21种环境共鸣；手持这枚剑魂，在尚未收集的自然环境用剑魂攻击击败有效敌人，或以死亡时仍有效的剑魂持续伤害参与击败，继续探索。收集、常驻祝福和主动领域有不同用途，环境页会说明当前条件。","查看环境共鸣",JourneyAction.Environments);
        return new("free-build","带着完整的记忆继续前行","复生、六封印与环境发现已齐全。可以自由更换主攻与支援，试验木质、矿石、飞刃、剑灵和神圣天堂的混编；每把主剑仍保留自己的伤害。武器图鉴可查询获取来源、特性和当前持有情况。","查阅武器与构筑",JourneyAction.Catalogue);
    }
}
