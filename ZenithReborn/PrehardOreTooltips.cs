using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 物品提示只读取权威资料，不参与激活判断或修改面板伤害。
public class PrehardOreTooltips : GlobalItem
{
    public override void ModifyTooltips(Item item,List<TooltipLine> tooltips)
    {
        var entry=PrehardOreTypes.All.FirstOrDefault(t=>t.Type==item.type);
        if(entry.Type<=0)return;
        string text="寄宿特性 · "+entry.Title+"："+entry.Description;
        // 在完整说明上定宽换行，避免长说明把背包提示撑出屏幕。
        var lines=new List<string>();
        for(int start=0;start<text.Length;start+=34)lines.Add(text.Substring(start,Math.Min(34,text.Length-start)));
        tooltips.Add(new(Mod,"PrehardOreTrait",string.Join("\n",lines)){OverrideColor=new Color(182,203,217)});
    }
}
