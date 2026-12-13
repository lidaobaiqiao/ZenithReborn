using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static int buildGuideIndex, buildGuideScroll, buildGuideContentHeight, buildGuideReturnPage = -1;
    private sealed record GuidePlacement(int BagSlot, int Target, Item Incoming, Item Outgoing, int Type, bool Lead);
    private static GuidePlacement guidePlacement;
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
            string label=buildGuideTabs[index]+(current && !JNavigation?" · 当前":"");
            var tab = new Rectangle(x+index*(tabWidth+8),y,tabWidth,32);
            bool pressed = InfoAction(tab,label,current?Champagne:InfoQuiet,glyph:SoulGlyph.Blade);
            if (current && JNavigation) JActiveTab(tab);
            if (!pressed) continue;
            guidePlacement = null;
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
        y = InfoLines((lead ? "主攻 · " : "补强 · ") + CatalogueName(weapon.Type) + " · " + status, x + 6, y, width - 12, tint, .7f) + 5;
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
        if (JNavigation && weapon.Status is BuildWeaponStatus.Effective or BuildWeaponStatus.NeedsMainSlot or BuildWeaponStatus.WaitingForMain or BuildWeaponStatus.StoredHere)
        {
            var present = JiansuSlots(soul).FirstOrDefault(star => star.Item.type == weapon.Type);
            if (present != null && InfoAction(new(x + 12 + actionWidth, y, actionWidth, 30), "定位剑星", Accent, glyph:SoulGlyph.Blade))
            {
                LocateInJiansu();
                jiansuLibraryFilter = 0;
                FocusJiansuStar(soul, present.Id);
                return true;
            }
        }
        if (weapon.Status == BuildWeaponStatus.Backpack &&
            InfoAction(new(x + 12 + actionWidth, y, actionWidth, 30), DomainMode ? "预览寄宿" : "定位寄宿位",
                Accent, soul.Attached && (lead || leadReady), SoulGlyph.Blade))
        {
            var item = Main.LocalPlayer.inventory[weapon.BackpackSlot];
            int slot = item.type == weapon.Type ? SoulBuildGuide.FindPlacement(soul, item, lead, leadType) : -1;
            if (slot >= 0)
            {
                if (JNavigation)
                {
                    guidePlacement = new(weapon.BackpackSlot, slot, item, soul.ItemAt(slot), item.type, lead);
                    return true;
                }
                SelectPage(SoulUIPages.Weapons);
                SelectSlot(slot);
                if (DomainMode)
                {
                    // 推荐页的确认与取消由原有候选预览处理。
                    jiansuPreview = false;
                    SelectArmoryCandidate(weapon.BackpackSlot);
                    buildGuideReturnPage=SoulUIPages.Weapons;
                }
                return true;
            }
            feedback = "当前没有能放入此剑的合适剑位。请检查剑位解锁、暂停武器和同种限制。";
            feedbackUntil = Main.GameUpdateCount + 240;
        }
        y += 42;
        if (guidePlacement is not { } plan || plan.Type != weapon.Type || plan.Lead != lead) return false;
        if (weapon.Status != BuildWeaponStatus.Backpack || !ReferenceEquals(plan.Incoming, Main.LocalPlayer.inventory[plan.BagSlot]) ||
            plan.Incoming.type != plan.Type || !soul.VisibleSlotIds.Contains(plan.Target) ||
            (plan.Outgoing.IsAir ? !soul.ItemAt(plan.Target).IsAir : !ReferenceEquals(soul.ItemAt(plan.Target), plan.Outgoing)))
        {
            guidePlacement = null;
            DomainNote(false, "背包或剑位已变化，请重新预览。");
            return false;
        }
        string result = plan.Outgoing.IsAir ? "移入空位" : $"换下{plan.Outgoing.Name}，原剑回到背包";
        y = InfoLines($"{SlotName(plan.Target)} · {plan.Incoming.Name} · {result}", x+6, y, width-12, Champagne, .72f) + 8;
        if (InfoAction(new(x+6,y,actionWidth,32), "确认寄宿", Accent, glyph:SoulGlyph.Check))
        {
            guidePlacement = null;
            if (SoulBuildGuide.FindPlacement(soul, plan.Incoming, lead, leadType) != plan.Target)
                DomainNote(false, "可用剑位已变化，请重新预览。");
            else
            {
                bool done = EquipFromInventory(Main.LocalPlayer, plan.BagSlot, plan.Target, null, out string error);
                if (done) { jiansuUndo = null; SelectSlot(plan.Target); }
                DomainNote(done, done ? "已寄宿 · " + SlotName(plan.Target) : error);
            }
            return true;
        }
        if (InfoAction(new(x+12+actionWidth,y,actionWidth,32), "取消预览", InfoQuiet, glyph:SoulGlyph.Return))
            guidePlacement = null;
        y += 44;
        return false;
    }
}
