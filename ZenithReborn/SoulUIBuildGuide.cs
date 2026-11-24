using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static int buildGuideIndex, buildGuideScroll, buildGuideContentHeight, buildGuideReturnPage = -1;
    private static readonly string[] buildGuideTabs = ["续航", "清场", "追击"];

    private static void ResetBuildGuide()
    {
        buildGuideIndex = buildGuideScroll = buildGuideContentHeight = 0;
        buildGuideReturnPage = -1;
    }

    private static int DrawBuildGuide(SoulItem soul, Rectangle body)
    {
        int x = body.X + 14, width = Math.Max(1, body.Width - 28);
        var guide = SoulBuildGuide.Read(soul, Main.LocalPlayer);
        int y = InfoTitle(body,"构筑推荐","",SoulGlyph.Book,Champagne);
        int returnWidth = Math.Min(176, width / 2);
        if (InfoAction(new(x, y, returnWidth, 32), "返回配阵笔记", Accent, glyph: SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.BuildNotes);
            return body.Bottom;
        }
        Text(Fit(guide.Stage,width-returnWidth-14,.72f),new(x+returnWidth+12,y+6),InfoQuiet,.72f);
        y += 42;
        int tabWidth = Math.Max(1,(width-16)/buildGuideTabs.Length);
        for(int index=0;index<buildGuideTabs.Length;index++)
        {
            bool current=index==buildGuideIndex;
            string label=buildGuideTabs[index]+(current?" · 当前":"");
            if(!InfoAction(new(x+index*(tabWidth+8),y,tabWidth,32),label,current?Champagne:InfoQuiet,glyph:SoulGlyph.Blade))continue;
            buildGuideIndex=index;
            buildGuideScroll=buildGuideContentHeight=0;
        }
        y += 42;
        var panel=new Rectangle(x,y,width,Math.Max(0,body.Bottom-y-10));
        if(panel.Height<=28)return body.Bottom;
        InfoSurface(panel,Accent);
        var viewport=new Rectangle(panel.X+10,panel.Y+14,Math.Max(1,panel.Width-20),panel.Height-28);
        buildGuideScroll=InfoScroll(viewport,buildGuideScroll,buildGuideContentHeight);
        InfoClip(viewport,()=>DrawBuildSuggestion(soul,guide,viewport));
        InfoScrollMark(viewport,buildGuideScroll,buildGuideContentHeight,Accent);
        return body.Bottom;
    }

    private static void DrawBuildSuggestion(SoulItem soul,SoulBuildRecommendations guide,Rectangle viewport)
    {
        var suggestion=guide.Suggestions[buildGuideIndex];
        int x=viewport.X+3,width=Math.Max(1,viewport.Width-10),top=viewport.Y-buildGuideScroll;
        int y=InfoLines(suggestion.Name,x,top,width,Champagne,.96f)+3;
        y=InfoLines(suggestion.Use,x,y,width,InfoWhite,.69f)+14;
        bool leadReady=guide.Weapons[(suggestion.Lead,true)].Status==BuildWeaponStatus.Effective;
        if(DrawGuideWeapon(soul,guide.Weapons[(suggestion.Lead,true)],true,suggestion.Lead,leadReady,x,width,ref y)||
            DrawGuideWeapon(soul,guide.Weapons[(suggestion.Companion,false)],false,suggestion.Lead,leadReady,x,width,ref y))return;
        buildGuideContentHeight=y-top;
        buildGuideScroll=Math.Clamp(buildGuideScroll,0,Math.Max(0,buildGuideContentHeight-viewport.Height));
    }

    private static bool DrawGuideWeapon(SoulItem soul, BuildWeapon weapon, bool lead, int leadType, bool leadReady, int x, int width, ref int y)
    {
        if (!WeaponCatalogue.TryGet(weapon.Type, out var entry)) return false;
        string status = weapon.Status switch
        {
            BuildWeaponStatus.Effective => "当前生效",
            BuildWeaponStatus.NeedsMainSlot => "当前是支援，这套构筑需要它做主攻",
            BuildWeaponStatus.WaitingForMain => "支援位已启用，仍缺出战主剑",
            BuildWeaponStatus.StoredHere => "在本魂的暂停槽或取回位",
            BuildWeaponStatus.Backpack => "在随身剑库",
            BuildWeaponStatus.OtherSoul => "在另一枚随身剑魂里",
            _ => "随身未找到"
        };
        Color tint = weapon.Status == BuildWeaponStatus.Effective ? Accent : Champagne;
        y = InfoLines((lead ? "主攻 · " : "补强 · ") + entry.Name + " · " + status, x + 6, y, width - 12, tint, .7f) + 5;
        if (weapon.Status == BuildWeaponStatus.Missing)
            y = InfoLines(entry.Acquisition, x + 6, y, width - 12, InfoQuiet, .62f) + 5;
        if (!lead && !leadReady && weapon.Status != BuildWeaponStatus.Effective)
            y = InfoLines($"先把{Lang.GetItemNameValue(leadType)}放入有效主攻剑位。", x + 6, y, width - 12, InfoQuiet, .62f) + 5;

        int actionWidth = Math.Max(1, Math.Min(160, (width - 18) / 2));
        if (InfoAction(new(x + 6, y, actionWidth, 30), "查看图鉴", InfoQuiet, glyph: SoulGlyph.Book))
        {
            OpenWeaponCatalogue(weapon.Type);
            buildGuideReturnPage=SoulUIPages.Catalogue;
            return true;
        }
        if (weapon.Status == BuildWeaponStatus.Backpack &&
            InfoAction(new(x + 12 + actionWidth, y, actionWidth, 30), DomainMode ? "预览寄宿" : "定位寄宿位",
                Accent, soul.Attached && (lead || leadReady), SoulGlyph.Blade))
        {
            var item = Main.LocalPlayer.inventory[weapon.BackpackSlot];
            int slot = item.type == weapon.Type ? SoulBuildGuide.FindPlacement(soul, item, lead, leadType) : -1;
            if (slot >= 0)
            {
                SelectPage(SoulUIPages.Weapons);
                SelectSlot(slot);
                if (DomainMode)
                {
                    SelectArmoryCandidate(weapon.BackpackSlot);
                    buildGuideReturnPage=SoulUIPages.Weapons;
                }
                return true;
            }
            feedback = "当前没有能放入此剑的合适剑位。请检查剑位解锁、暂停武器和同种限制。";
            feedbackUntil = Main.GameUpdateCount + 240;
        }
        y += 42;
        return false;
    }
}
