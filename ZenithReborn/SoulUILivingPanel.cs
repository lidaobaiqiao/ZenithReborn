using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;

namespace ZenithReborn;

// 剑灵详情面板只读取同一名册、成长与真实召唤体，不提供额外修改入口。
public partial class SoulUI
{
    private static int DrawLivingPanel(SoulItem soul,int x,int y,int width,bool render)
    {
        int start=y;var growth=LivingArmamentProgression.For(soul);Color accent=TraitColor(TraitCategory.Living);
        if(render)
        {
            Text("剑灵名册与成长",new(x,y),accent,.82f);
            string count=$"{growth.Count}/8";
            Vector2 size=FontAssets.MouseText.Value.MeasureString(count)*.72f;
            Text(count,new(x+width-size.X,y+2),InfoWhite,.72f);
        }
        y+=32;
        int columns=width>=420?4:2,rows=LivingArmamentFamily.MemberCount/columns;
        int cellWidth=width/columns;
        for(int i=0;i<LivingArmamentFamily.MemberCount;i++)
        {
            int type=LivingArmamentFamily.MemberAt(i);bool hosted=soul.TraitItems.Any(item=>item.type==type);
            var cell=new Rectangle(x+i%columns*cellWidth,y+i/columns*52,cellWidth-4,48);
            if(render)
            {
                RoundedBox(cell,hosted?new Color(30,47,61)*.72f:new Color(18,26,36)*.55f,5);
                if(hosted)Border(cell,accent*.25f);
                InfoItem(type,new(cell.X+22,cell.Y+23),27,hosted?1f:.35f);
                string name=Lang.GetItemNameValue(type);
                Text(Fit(name,cell.Width-48,.54f),new(cell.X+42,cell.Y+8),hosted?InfoWhite:InfoQuiet,.54f);
                Text(hosted?"已寄宿":"待收集",new(cell.X+42,cell.Y+28),hosted?accent:InfoQuiet,.45f);
            }
        }
        y+=rows*52+12;
        int stageWidth=width/LivingArmamentProgression.Thresholds.Length;
        for(int i=0;i<LivingArmamentProgression.Thresholds.Length;i++)
        {
            int tier=i+1;bool reached=growth.Tier>=tier;bool current=growth.Tier==tier;
            var cell=new Rectangle(x+i*stageWidth,y,stageWidth-3,48);
            if(render)
            {
                RoundedBox(cell,reached?new Color(39,59,72)*.76f:new Color(18,26,34)*.5f,4);
                if(current)Border(cell,accent*.65f);
                CenterText(LivingArmamentProgression.StageNames[tier],new(cell.Center.X,cell.Y+12),reached?accent:InfoQuiet,.56f);
                CenterText(LivingArmamentProgression.Thresholds[i]+" 种",new(cell.Center.X,cell.Y+32),reached?InfoWhite:InfoQuiet,.44f);
            }
        }
        y+=60;
        int active=Main.projectile.Count(p=>p.active&&p.owner==Main.myPlayer&&p.ModProjectile is LivingArmament);
        (string Label,string Value)[] metrics=[("索敌",growth.SearchRange+" 像素"),("攻速","×"+growth.AttackSpeed.ToString("0.00")),
            ("目标",growth.SpreadTargets?"分灵分配":"最近优先"),("出战",active+" 把")];
        for(int i=0;i<metrics.Length;i++)
        {
            int mx=x+i%2*(width/2),my=y+i/2*24;
            if(render)
            {
                Text(metrics[i].Label,new(mx,my),InfoQuiet,.52f);
                Text(metrics[i].Value,new(mx+48,my-1),InfoWhite,.58f);
            }
        }
        y+=56;
        if(render)Text(growth.Tier>=5?"当前构筑":"下一档",new(x,y),accent,.68f);
        int bottom=InfoLines(LivingArmamentProgression.NextDescription(soul),x,y+26,width,InfoQuiet*DetailReveal,.68f,draw:render);
        return bottom-start+12;
    }
}
