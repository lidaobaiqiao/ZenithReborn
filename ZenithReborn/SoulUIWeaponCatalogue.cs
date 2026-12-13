using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 武器资料拥有自己的筛选、选择和滚动状态；这里只读物品，不生成或交换寄宿武器。
public partial class SoulUI
{
    private static bool revealWeapon;
    private static SwordEnvironment catalogueRegion;
    private static int catalogueType;
    private static SwordFamily catalogueFamily;

    private static TraitCategory FamilyCategory(SwordFamily family) => family switch
    {
        SwordFamily.Ore => TraitCategory.Ore,
        SwordFamily.Wood => TraitCategory.Wood,
        SwordFamily.Holy => TraitCategory.Heaven,
        SwordFamily.Living => TraitCategory.Living,
        SwordFamily.Flying => TraitCategory.Flying,
        _ => TraitCategory.Sword
    };

    private static IReadOnlyList<WeaponCatalogueEntry> CataloguePool()
    {
        if (catalogueRegion == SwordEnvironment.None && catalogueFamily == SwordFamily.None) return WeaponCatalogue.All;
        return WeaponCatalogue.All.Where(entry => entry.Types.Any(type =>
            (catalogueFamily == SwordFamily.None || (WeaponFamilyTags.Membership(type) & catalogueFamily) != 0) &&
            (catalogueRegion == SwordEnvironment.None || WeaponEnvironmentAttributes.ForType(type).Any(e => e.Id == catalogueRegion)))).ToArray();
    }


    private static bool MatchesRegion(WeaponCatalogueEntry entry, SwordEnvironment region) =>
        entry.Types.Any(type => WeaponEnvironmentAttributes.ForType(type).Any(binding => binding.Id == region));

    private static void OpenRegionCatalogue(SwordEnvironment region)
    {
        ResetWeaponCatalogue();
        catalogueRegion = region;
        SelectPage(SoulUIPages.Catalogue);
    }
    private static int weaponScope,weaponEra=-1,weaponFocus,weaponListScroll,weaponDetailScroll;
    private static readonly string[] weaponScopes=["全部武器","当前持有","有效寄宿","尚未持有"];
    private static void ResetWeaponCatalogue(){ChangeJQuery(SoulUIPages.Catalogue,"");catalogueFamily=SwordFamily.None;catalogueType=0;catalogueRegion=SwordEnvironment.None;revealWeapon=false;weaponScope=weaponFocus=weaponListScroll=weaponDetailScroll=0;weaponEra=-1;}
    // 图鉴里一把剑的显示名：按真实 type 取当前语言的原版物品名，和剑籍、物品提示同时出现时同名。
    // WeaponCatalogueEntry.Name 是登记时的历史名称，只留作搜索别名，界面上不再直接显示它。
    private static string CatalogueName(int type) => Lang.GetItemNameValue(type);

    private static void OpenWeaponCatalogue(int itemType)
    {
        ResetWeaponCatalogue();
        if (WeaponCatalogue.TryGet(itemType, out var entry)) { catalogueType=itemType; weaponFocus=entry.Number; revealWeapon=true; }
        SelectPage(SoulUIPages.Catalogue);
    }
    private static int DrawWeaponCatalogue(SoulItem soul,Rectangle b)
    {
        Color accent=SoulUIPages.Color(SoulUIPages.Catalogue);
        var possessed=WeaponCatalogue.Possessed(Main.LocalPlayer);
        var effective=(soul.Attached?soul.Active.Concat(soul.Supports):[]).Select(i=>i.type).ToHashSet();
        bool Owned(WeaponCatalogueEntry e)=>WeaponCatalogue.IsPossessed(e,possessed);
        bool Equipped(WeaponCatalogueEntry e)=>e.Types.Any(effective.Contains);
        if (!JNavigation) catalogueFamily = SwordFamily.None;
        var pool = CataloguePool();
        string regionLabel = catalogueRegion == SwordEnvironment.None ? "" : EnvironmentAttributes.Get(catalogueRegion).Name + " · ";
        int y=InfoTitle(b,"武器图鉴",$"{regionLabel}当前持有 {pool.Count(Owned)} / {pool.Count} 项",SoulGlyph.Book,accent);
        bool fromGuide = !JNavigation && buildGuideReturnPage == SoulUIPages.Catalogue;
        int actionWidth = Math.Max(1, fromGuide || JNavigation ? (b.Width-54)/4 : (b.Width-44)/3);
        Rectangle Filter(int index) => new(b.X+12+(actionWidth+10)*index,y,actionWidth,34);
        int Step(int index, string label, SoulGlyph glyph)
        {
            var button = Filter(index);
            if (InfoAction(button,label,accent,true,glyph)) return 1;
            if (!JNavigation || !InfoHovered(button) || !Main.mouseRight || !Main.mouseRightRelease) return 0;
            Main.mouseRightRelease = false;
            return -1;
        }
        int scope = Step(0,weaponScopes[weaponScope],SoulGlyph.Book);
        int era = Step(1,weaponEra<0?"阶段：全部":WeaponCatalogue.EraName((WeaponEra)weaponEra),SoulGlyph.Memory);
        int family = JNavigation ? Step(2,catalogueFamily == SwordFamily.None ? "全部种族" : WeaponFamilyTags.Name(catalogueFamily),SoulGlyph.Spark) : 0;
        if (scope != 0 || era != 0 || family != 0)
        {
            weaponScope = (weaponScope+scope+weaponScopes.Length)%weaponScopes.Length;
            weaponEra = (weaponEra+1+era+9)%9-1;
            if (family != 0)
            {
                int count = JFamilyOrder.Length + 1;
                int next = (Array.IndexOf(JFamilyOrder,catalogueFamily)+1+family+count)%count;
                catalogueFamily = next == 0 ? SwordFamily.None : JFamilyOrder[next-1];
                pool = CataloguePool();
            }
            revealWeapon = true;
            weaponListScroll = weaponDetailScroll = 0;
        }
        if (InfoAction(Filter(JNavigation ? 3 : 2),catalogueRegion == SwordEnvironment.None ? "重置筛选" : "清除筛选 · "+EnvironmentAttributes.Get(catalogueRegion).Name,InfoQuiet,true,SoulGlyph.Return))
        {
            ResetWeaponCatalogue();
            pool = WeaponCatalogue.All;
        }
        if(fromGuide && InfoAction(new(b.X+42+actionWidth*3,y,actionWidth,34),"返回构筑推荐",accent,glyph:SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.BuildGuide);
            return b.Bottom;
        }
        y+=46;
        string query = JQuery(SoulUIPages.Catalogue).Trim();
        var entries=pool.Where(e=>(query.Length == 0 || HasText(e.Name,query) || e.Types.Any(type => JMatchesWeapon(type,query))) &&
            (weaponEra<0||(int)e.Era==weaponEra)&&
            (weaponScope==0||weaponScope==1&&Owned(e)||weaponScope==2&&Equipped(e)||weaponScope==3&&!Owned(e))).ToArray();
        if(entries.Length==0){InfoLines("当前筛选没有武器。请调整筛选条件或重置筛选。",b.X+18,y+18,b.Width-36,Muted);return b.Bottom;}
        if(!entries.Any(e=>e.Number==weaponFocus)){catalogueType=0;weaponFocus=entries[0].Number;weaponDetailScroll=0;}
        var panes=SoulInfoLayout.MasterDetail(new(b.X+12,y,b.Width-24,Math.Max(1,b.Bottom-y-12)));
        if (revealWeapon)
        {
            weaponListScroll = Array.FindIndex(entries, row => row.Number == weaponFocus) * 62 - (panes.List.Height - 62) / 2;
            revealWeapon = false;
        }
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
                Text(Fit(CatalogueName(e.Type),row.Width-66,.78f),new(row.X+51,row.Y+7),Owned(e)?InfoWhite:Muted,.78f);
                InfoBadge((Equipped(e)?"有效寄宿":Owned(e)?"当前持有":"尚未持有")+" · "+WeaponCatalogue.EraName(e.Era),new(row.X+51,row.Y+33),Equipped(e)?accent:InfoQuiet,false);
                if(InfoPressed(row)){if (weaponFocus != e.Number) catalogueType = 0; weaponFocus=e.Number;weaponDetailScroll=0;detailStarted=UiTime;}
            }
        });
        InfoScrollMark(panes.List,weaponListScroll,entries.Length*62,accent);
        var entry=entries.First(e=>e.Number==weaponFocus);
        InfoSurface(panes.Detail,accent);
        var viewport=new Rectangle(panes.Detail.X+16,panes.Detail.Y+12,Math.Max(1,panes.Detail.Width-32),Math.Max(1,panes.Detail.Height-24));
        int foundType = query.Length > 0 && entry.Types.Count > 1 && !HasText(entry.Name,query)
            ? entry.Types.FirstOrDefault(type => HasText(Lang.GetItemNameValue(type),query)) : 0;
        int selectedType = foundType > 0 ? foundType : catalogueType;
        bool exact = entry.Contains(selectedType);
        bool Match(int type) => exact ? type == selectedType : entry.Contains(type);
        var hosted = JNavigation ? JiansuSlots(soul).FirstOrDefault(s => Match(s.Item.type)) : null;
        int bagSlot = JNavigation ? LibraryItems(Main.LocalPlayer).FirstOrDefault(i => Match(Main.LocalPlayer.inventory[i].type), -1) : -1;
        int displayed = exact ? selectedType : entry.Type;
        var environments = WeaponEnvironmentAttributes.ForType(displayed);
        int height=0;
        void Detail(bool render)
        {
            int top=viewport.Y-weaponDetailScroll,x=viewport.X,w=viewport.Width;
            if(render){InfoItem(displayed,new(x+22,top+23),36);Text(Fit(CatalogueName(displayed),w-54,1f),new(x+48,top+6),InfoWhite,1f);}
            string families=WeaponFamilyTags.Of(displayed);
            int end=InfoLines((entry.Unusual?"非常规武器":"常规刀剑")+" · "+WeaponCatalogue.EraName(entry.Era)+
                (entry.Types.Count>1?$" · {entry.Types.Count}种颜色合组":""),x,top+56,w,InfoQuiet,.68f,draw:render)+20;
            if (hosted != null || bagSlot >= 0)
            {
                bool both = hosted != null && bagSlot >= 0;
                int button = Math.Min(246, both ? (w - 20) / 2 : w - 12);
                if (render && hosted != null && InfoAction(new(x,end,button,34), "定位阵中剑星", accent, glyph:SoulGlyph.Blade))
                {
                    LocateInJiansu();
                    jiansuLibraryFilter = 0;
                    FocusJiansuStar(soul,hosted.Id);
                }
                if (render && bagSlot >= 0 && InfoAction(new(both ? x+button+8 : x,end,button,34), "定位随身剑库", accent, glyph:SoulGlyph.Blade))
                {
                    LocateInJiansu();
                    RevealBackpackSword(soul, bagSlot);
                }
                end += 46;
            }
            void Section(string title,string body)
            {
                if(render)Text(title,new(x,end),accent,.8f);
                end=InfoLines(body,x,end+30,w,Ink,.75f,draw:render)+22;
            }
            Section("获取途径",entry.Acquisition+" 合成材料与站点请将对应材料交给指南查询当前配方。");
            Section("所属体系",families.Length==0?"当前没有族级加成；可作为独立主剑寄宿。":families+"。族级效果与激活条件可在「剑魂特性」中查看。");
            if (JNavigation)
            {
                // 能由当前展示的剑唯一确定一条逐剑特性时，先切页再按 Key 定位展开；
                // 多条或只确定所属族时保留原来的分类入口，family-* 不做通用兜底。
                string traitKey = JTraitKeyFor(displayed);
                if (render && traitKey.Length > 0 && InfoAction(new(x,end,Math.Min(w-12,274),34),
                    "查看特性",accent,glyph:SoulGlyph.Spark))
                {
                    SelectPage(SoulUIPages.Traits);
                    RevealTrait(traitKey);
                }
                if (render && traitKey.Length > 0) end += 44;
                else if (render && traitKey.Length == 0)
                {
                    SwordFamily tags = WeaponFamilyTags.Membership(displayed);
                    foreach (SwordFamily member in JFamilyOrder)
                    {
                        if ((tags & member) == 0) continue;
                        if (render && InfoAction(new(x,end,Math.Min(w-12,274),34),
                            "查看特性 · " + WeaponFamilyTags.Name(member),accent,glyph:SoulGlyph.Spark))
                        {
                            SelectPage(SoulUIPages.Traits);
                            ChangeJQuery(SoulUIPages.Traits, "");
                            SelectTraitScope(false);
                            SelectTraitCategory(1 + (int)FamilyCategory(member));
                        }
                        end += 44;
                    }
                }
            }
            Section("基础攻击",WeaponFamilies.Description(entry.Type)+"。保留本剑的独立伤害；族与环境效果按当前有效寄宿组合结算。");
            var ore=PrehardOreTypes.All.FirstOrDefault(t=>t.Type==entry.Type);
            if(ore.Type>0)Section("矿石特性 · "+ore.Title,ore.Description+" 需有效寄宿，可放主攻或支援槽。短剑和阔剑各有独立能力。");
            var early=EarlySwordRules.ForItem(entry.Type);
            if(early.Type>0)Section("专属能力 · "+early.Name,early.Description+" 需有效寄宿；残缺刃不触发。");
            var cavern=CavernSwordRules.All.FirstOrDefault(t=>t.Type==entry.Type);
            if(cavern.Type>0)Section("专属能力 · "+cavern.Name,cavern.Description+" 需有效寄宿；残缺刃不触发。");
            var mainline=MainlineSwordRules.All.FirstOrDefault(t=>t.Type==entry.Type);
            if(mainline.Type>0)Section("专属能力 · "+mainline.Name,mainline.FullDescription+" 需有效寄宿；残缺刃不触发。");
            var environment=environments;
            Section("环境共鸣",environment.Count==0?"本剑没有固定环境绑定，可通过实际环境战斗发现与收集共鸣。":string.Join("、",environment.Select(e=>e.Name))+"。强度、收集与领域操作见「环境之力」。");
            foreach (var region in environments)
            {
                if (render && InfoAction(new(x,end,Math.Min(w-12,292),32), "查看环境 · " + region.Name, accent, glyph:SoulGlyph.World))
                    OpenEnvironment(region.Id);
                end += 42;
            }
            bool activeType = exact ? effective.Contains(displayed) : Equipped(entry);
            bool ownedType = exact ? possessed.Contains(displayed) : Owned(entry);
            Section("当前状态",activeType?"已在当前剑魂的有效主攻或支援槽中。":ownedType?"背包或剑魂中持有真实物品；当前剑魂尚未有效寄宿。暂停槽中的物品需要重新安排。":"当前背包与剑魂中没有这项武器；图鉴查阅不会授予物品或伪造收集记录。");
            height=end-top;
        }
        Detail(false);weaponDetailScroll=InfoScroll(viewport,weaponDetailScroll,height);
        InfoClip(viewport,()=>Detail(true));InfoScrollMark(viewport,weaponDetailScroll,height,accent);
        return b.Bottom;
    }
}
