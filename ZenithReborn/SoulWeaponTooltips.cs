using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 具名单剑物品提示与游戏内特性/图鉴共用同一份规则说明，不维护另一份效果或数值。
public class SoulWeaponTooltips : GlobalItem
{
    public override void ModifyTooltips(Item item,List<TooltipLine> tooltips)
    {
        var rule=EarlySwordRules.ForItem(item.type);
        var cavern=CavernSwordRules.All.FirstOrDefault(r=>r.Type==item.type);
        var mainline=MainlineSwordRules.All.FirstOrDefault(r=>r.Type==item.type);
        if(rule.Type<=0&&cavern.Type<=0&&mainline.Type<=0)return;
        string title=rule.Type>0?rule.Name:cavern.Type>0?cavern.Name:mainline.Name;
        string description=rule.Type>0?rule.Description:cavern.Type>0?cavern.Description:mainline.FullDescription;
        string text="寄宿能力 · "+title+"："+description;
        var lines=new List<string>();
        for(int start=0;start<text.Length;start+=34)lines.Add(text.Substring(start,Math.Min(34,text.Length-start)));
        tooltips.Add(new(Mod,"SoulWeaponAbility",string.Join("\n",lines)){OverrideColor=new Color(175,205,177)});
    }
}
