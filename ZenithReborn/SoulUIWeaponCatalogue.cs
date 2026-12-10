using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 武器资料拥有自己的筛选、选择和滚动状态；这里只读物品，不生成或交换寄宿武器。
public partial class SoulUI
{
    private static int weaponScope,weaponEra=-1,weaponFocus,weaponListScroll,weaponDetailScroll;
    private static readonly string[] weaponScopes=["全部武器","当前持有","有效寄宿","尚未持有"];
    private static void ResetWeaponCatalogue(){weaponScope=weaponFocus=weaponListScroll=weaponDetailScroll=0;weaponEra=-1;}
    private static void OpenWeaponCatalogue(int itemType)
    {
        ResetWeaponCatalogue();
        if (WeaponCatalogue.TryGet(itemType, out var entry)) weaponFocus=entry.Number;
        SelectPage(SoulUIPages.Catalogue);
    }
    private static int DrawWeaponCatalogue(SoulItem soul,Rectangle b)
    {
        Color accent=SoulUIPages.Color(SoulUIPages.Catalogue);
        var possessed=WeaponCatalogue.Possessed(Main.LocalPlayer);
        var effective=(soul.Attached?soul.Active.Concat(soul.Supports):[]).Select(i=>i.type).ToHashSet();
        bool Owned(WeaponCatalogueEntry e)=>WeaponCatalogue.IsPossessed(e,possessed);
        bool Equipped(WeaponCatalogueEntry e)=>e.Types.Any(effective.Contains);
        int y=InfoTitle(b,"武器图鉴",$"当前持有 {WeaponCatalogue.All.Count(Owned)} / 91 项",SoulGlyph.Book,accent);
        bool fromGuide=buildGuideReturnPage==SoulUIPages.Catalogue;
        int actionWidth=Math.Max(1,fromGuide?(b.Width-54)/4:(b.Width-44)/3);
        if(InfoAction(new(b.X+12,y,actionWidth,34),weaponScopes[weaponScope],accent,true,SoulGlyph.Book))
        {weaponScope=(weaponScope+1)%weaponScopes.Length;weaponListScroll=weaponDetailScroll=0;}
        if(InfoAction(new(b.X+22+actionWidth,y,actionWidth,34),weaponEra<0?"阶段：全部":WeaponCatalogue.EraName((WeaponEra)weaponEra),accent,true,SoulGlyph.Memory))
        {weaponEra=weaponEra==7?-1:weaponEra+1;weaponListScroll=weaponDetailScroll=0;}
        if(InfoAction(new(b.X+32+actionWidth*2,y,actionWidth,34),"重置筛选",InfoQuiet,true,SoulGlyph.Return))ResetWeaponCatalogue();
        if(fromGuide && InfoAction(new(b.X+42+actionWidth*3,y,actionWidth,34),"返回构筑推荐",accent,glyph:SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.BuildGuide);
            return b.Bottom;
        }
        y+=46;
        var entries=WeaponCatalogue.All.Where(e=>(weaponEra<0||(int)e.Era==weaponEra)&&
            (weaponScope==0||weaponScope==1&&Owned(e)||weaponScope==2&&Equipped(e)||weaponScope==3&&!Owned(e))).ToArray();
        if(entries.Length==0){InfoLines("当前筛选没有武器。切换范围或阶段查看其他资料。",b.X+18,y+18,b.Width-36,Muted);return b.Bottom;}
        if(!entries.Any(e=>e.Number==weaponFocus)){weaponFocus=entries[0].Number;weaponDetailScroll=0;}
        var panes=SoulInfoLayout.MasterDetail(new(b.X+12,y,b.Width-24,Math.Max(1,b.Bottom-y-12)));
        weaponListScroll=InfoScroll(panes.List,weaponListScroll,entries.Length*62);
        InfoSurface(panes.List,accent);
        InfoClip(panes.List,()=>
        {
            for(int i=0;i<entries.Length;i++)
            {
                var e=entries[i];var row=new Rectangle(panes.List.X+6,panes.List.Y+i*62-weaponListScroll,panes.List.Width-14,58);
                if(!row.Intersects(panes.List))continue;
                bool selected=e.Number==weaponFocus;
                if(selected||InfoHovered(row))RoundedBox(row,SoulPalette.CardHover*.8f,7);
                if(selected)Box(new(row.X,row.Y+10,2,38),accent);
                InfoItem(e.Type,new(row.X+26,row.Center.Y),30,Owned(e)?1:.48f);
                Text(Fit(e.Name,row.Width-66,.78f),new(row.X+51,row.Y+7),Owned(e)?InfoWhite:Muted,.78f);
                InfoBadge((Equipped(e)?"有效寄宿":Owned(e)?"当前持有":"尚未持有")+" · "+WeaponCatalogue.EraName(e.Era),new(row.X+51,row.Y+33),Equipped(e)?accent:InfoQuiet,false);
                if(InfoPressed(row)){weaponFocus=e.Number;weaponDetailScroll=0;detailStarted=UiTime;}
            }
        });
        InfoScrollMark(panes.List,weaponListScroll,entries.Length*62,accent);
        var entry=entries.First(e=>e.Number==weaponFocus);
        InfoSurface(panes.Detail,accent);
        var viewport=new Rectangle(panes.Detail.X+16,panes.Detail.Y+12,Math.Max(1,panes.Detail.Width-32),Math.Max(1,panes.Detail.Height-24));
        int height=0;
        void Detail(bool render)
        {
            int top=viewport.Y-weaponDetailScroll,x=viewport.X,w=viewport.Width;
            if(render){InfoItem(entry.Type,new(x+22,top+23),36);Text(Fit(entry.Name,w-54,1f),new(x+48,top+6),InfoWhite,1f);}
            string families=WeaponFamilyTags.Of(entry.Type);
            int end=InfoLines((entry.Unusual?"非常规武器":"常规刀剑")+" · "+WeaponCatalogue.EraName(entry.Era)+
                (entry.Types.Count>1?$" · {entry.Types.Count}种颜色合组":""),x,top+56,w,InfoQuiet,.68f,draw:render)+20;
            void Section(string title,string body)
            {
                if(render)Text(title,new(x,end),accent,.8f);
                end=InfoLines(body,x,end+30,w,Ink,.75f,draw:render)+22;
            }
            Section("获取途径",entry.Acquisition+" 合成材料与站点请将对应材料交给指南查询当前配方。");
            Section("所属体系",families.Length==0?"当前没有族级加成；可作为独立主剑寄宿。":families+"。族级效果与激活条件可在「剑魂特性」中查看。");
            Section("基础攻击",WeaponFamilies.Description(entry.Type)+"。保留本剑的独立伤害；族与环境效果按当前有效寄宿组合结算。");
            var ore=PrehardOreTypes.All.FirstOrDefault(t=>t.Type==entry.Type);
            if(ore.Type>0)Section("矿石特性 · "+ore.Title,ore.Description+" 需有效寄宿，可放主攻或支援槽。短剑和阔剑各有独立能力。");
            var early=EarlySwordRules.ForItem(entry.Type);
            if(early.Type>0)Section("专属能力 · "+early.Name,early.Description+" 需有效寄宿；残缺刃不触发。");
            var cavern=CavernSwordRules.All.FirstOrDefault(t=>t.Type==entry.Type);
            if(cavern.Type>0)Section("专属能力 · "+cavern.Name,cavern.Description+" 需有效寄宿；残缺刃不触发。");
            var mainline=MainlineSwordRules.All.FirstOrDefault(t=>t.Type==entry.Type);
            if(mainline.Type>0)Section("专属能力 · "+mainline.Name,mainline.FullDescription+" 需有效寄宿；残缺刃不触发。");
            var environment=WeaponEnvironmentAttributes.ForType(entry.Type);
            Section("环境共鸣",environment.Count==0?"本剑没有固定环境绑定，可通过实际环境战斗发现与收集共鸣。":string.Join("、",environment.Select(e=>e.Name))+"。强度、收集与领域操作见「环境之力」。");
            Section("当前状态",Equipped(entry)?"已在当前剑魂的有效主攻或支援槽中。":Owned(entry)?"背包或剑魂中持有真实物品；当前剑魂尚未有效寄宿。暂停槽中的物品需要重新安排。":"当前背包与剑魂中没有这项武器；图鉴查阅不会授予物品或伪造收集记录。");
            height=end-top;
        }
        Detail(false);weaponDetailScroll=InfoScroll(viewport,weaponDetailScroll,height);
        InfoClip(viewport,()=>Detail(true));InfoScrollMark(panes.Detail,weaponDetailScroll,height,accent);
        return b.Bottom;
    }
}
