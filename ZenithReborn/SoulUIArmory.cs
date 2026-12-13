using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;

namespace ZenithReborn;

// 配阵主页只负责协调剑库、剑阵和详情。其他三个信息工作区沿用原入口。
public partial class SoulUI
{
    private static int DrawArmory(SoulItem soul,Rectangle body)
    {
        var layout=ArmoryLayout;EnsureEffects();
        if(layout.Compact)
        {
            string[] names=["剑阵","随身剑库","剑位详情"];
            for(int i=0;i<3;i++)
            {
                var r=layout.Mode(i);if(i==armoryPane)RoundedBox(r,SoulPalette.CardHover,7);
                CenterText(names[i],new(r.Center.X,r.Y+6),i==armoryPane?Accent:InfoQuiet,.69f);
                if(InfoPressed(r))armoryPane=i;
            }
        }
        // 先绘制列表，让当前帧的候选选择立刻反映到剑阵和详情里。
        if(!layout.Compact||armoryPane==1)DrawArmoryLibrary(soul,layout);
        if(!layout.Compact||armoryPane==0)DrawArmoryScene(soul,layout);
        if((!layout.Compact&&layout.DetailOpen)||(layout.Compact&&armoryPane==2))DrawArmoryDetails(soul,layout);
        if(!layout.Compact||armoryPane==0)DrawArmoryAttunement(layout);
        if(!layout.Compact||armoryPane==0)DrawCoreFlow(soul,layout);
        // 宽屏：舞台右上角放详情开关（收起/展开都可点）；收起时舞台底部补一行选中剑位简讯。
        if(!layout.Compact)
        {
            DrawArmoryDetailToggle(layout);
            if(!layout.DetailOpen)DrawArmoryDetailStrip(soul,layout);
        }
        return body.Bottom;
    }
    // 舞台右上角的「详情」展开/收起开关；纯绘制 + 命中判定，不改剑阵命中区。
    // 「▸」剑宿的上游字体没有这个字形；旧界面用游戏字体画它，所以不进剑宿字集
    private const string DetailMark=" ▸"; // 诊断文字不上屏
    private static void DrawArmoryDetailToggle(SoulArmoryLayout layout)
    {
        var stage=layout.Stage;if(stage.Width<200)return;
        var r=new Rectangle(stage.Right-104,stage.Y+6,92,28);
        bool hover=InfoHovered(r);
        RoundedBox(r,hover?SoulPalette.CardHover:SoulPalette.Card,7);
        Text((layout.DetailOpen?"收起详情":"详情")+DetailMark,new(r.X+14,r.Y+5),hover?Accent:SoulPalette.TextSub,.66f);
        if(InfoPressed(r)){armoryDetailOpen=!armoryDetailOpen;armoryDetailScroll=0;}
    }
    // 详情收起时，舞台底部一行显示当前选中剑位的名字、角色与伤害，保证基础信息可视。
    // 名字靠左、属性靠右：整条读作一条状态栏，而不是左侧挤一堆、右侧空三分之二。
    private static void DrawArmoryDetailStrip(SoulItem soul,SoulArmoryLayout layout)
    {
        var stage=layout.Stage;if(stage.Width<200||stage.Height<120)return;
        Item item=soul.ItemAt(selected);bool unlocked=Available(soul,selected);
        var bar=new Rectangle(stage.X+14,stage.Bottom-34,stage.Width-28,26);
        RoundedBox(bar,SoulPalette.Card*.85f,7);
        string role=SoulItem.SupportOrdinal(selected)>=0?"共鸣支援":selected==SoulItem.LegendarySlotId?"传奇主攻":
            SoulItem.IsCrownSlot(selected)?"圣林之冠":selected is 15 or 16?"矿石奖励":"主攻";
        string head=$"{ArmorySlotCode(selected)} · {(item.IsAir?"空位":item.Name)}";
        string tail=item.IsAir?(unlocked?"可寄宿":"未解锁"):$"{role} · 伤害 {item.damage} · 暴击 {item.crit}%";
        const float pad=12f,headScale=.68f,tailScale=.66f;
        // 两端各留 pad；中间空隙至少 24，窄舞台下按可用宽度截断。
        float room=bar.Width-pad*2-24;
        string headText=Fit(head,room*.55f,headScale);
        string tailText=Fit(tail,room*.45f,tailScale);
        Text(headText,new(bar.X+pad,bar.Y+4),unlocked?SoulPalette.TextMain:SoulPalette.Disabled,headScale);
        float tailWidth=FontAssets.MouseText.Value.MeasureString(tailText).X*tailScale;
        Text(tailText,new(bar.Right-pad-tailWidth,bar.Y+4),unlocked?Accent:SoulPalette.TextDim,tailScale);
    }
    private static Rectangle JiansuEntry
    {
        get
        {
            bool small = Main.screenWidth < 700;
            int width = small ? 90 : 126;
            int x = Main.screenWidth - (small ? 236 : 380) - width - 10;
            return x >= (small ? 157 : 290) ? new(x, 20, width, 30) : Rectangle.Empty;
        }
    }
    private static void DrawArmoryHeader(Point mouse)
    {
        bool small=Main.screenWidth<700;
        Glyph(SoulGlyph.Blade,new(37,35),23,Accent);
        Text(small?"天顶剑魂":"天 顶 剑 魂  /  众剑归位",new(58,21),InfoWhite,small?.87f:1.02f);
        var empty=new Rectangle(Math.Max(24,Main.screenWidth-(small?236:380)),20,small?80:118,30);
        var entry = JiansuEntry;
        if (!entry.IsEmpty)
        {
            bool over = entry.Contains(mouse);
            RoundedBox(entry, over ? SoulPalette.CardHover : SoulPalette.Card, 7);
            CenterText(small ? "进入剑宿" : $"进入剑宿 · {JiansuAssignedKey() ?? "F6"}",
                new(entry.Center.X, entry.Y + 6), Champagne, .62f);
        }
        RoundedBox(empty,SoulPalette.Card,7);
        CenterText(small?"找空位":"定位空剑位",new(empty.Center.X,empty.Y+6),Accent,.62f);
        if(empty.Contains(mouse)&&Main.mouseLeft&&Main.mouseLeftRelease)
        {Main.mouseLeftRelease=false;bool found=SelectNextEmptyArmorySlot();DomainNote(false,found?"已定位开放空位 · "+SlotName(selected):"当前已开放的剑位都已寄宿。");}
        DrawDomainDifficulty(mouse,small);
        DrawNavigation(false);
    }
}
