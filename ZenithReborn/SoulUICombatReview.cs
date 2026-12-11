using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static int combatReviewIndex, combatReviewScroll, combatReviewHeight;

    private static void ResetCombatReview() => combatReviewIndex = combatReviewScroll = combatReviewHeight = 0;

    private static int DrawCombatReview(SoulItem soul, Rectangle body)
    {
        int x = body.X + 14, width = Math.Max(1, body.Width - 28);
        int y = InfoTitle(body,"实战记录","",SoulGlyph.Blade,Champagne);
        int buttonWidth = Math.Max(1,(width-10)/2);
        if (InfoAction(new(x, y, buttonWidth, 34), "返回配阵笔记", Accent, glyph: SoulGlyph.Return))
        {
            SelectPage(SoulUIPages.BuildNotes);
            return body.Bottom;
        }
        var player = Main.LocalPlayer;
        var review = player.GetModPlayer<SoulCombatReview>();
        bool running = review.IsRunning(soul);
        bool ready = !player.dead && ReferenceEquals(player.HeldItem.ModItem, soul) && soul.Attached && soul.Active.Any();
        if (InfoAction(new(x+buttonWidth+10, y, buttonWidth, 34), running ? "取消本次记录" : "开始记录并返回战斗", Accent, running || ready, SoulGlyph.Blade))
        {
            if (running) review.Cancel(soul);
            else if (review.Begin(soul))
            {
                Toggle(soul);
                Main.playerInventory = false;
                return body.Bottom;
            }
        }
        y += 43;
        y = InfoLines(ready || running ? review.Status(soul) : "先持用这枚已附着且有有效主攻的剑魂。",x,y,width,Accent,.72f)+7;
        y = InfoLines("首次命中后记录20秒。统计可归属的弹体伤害，两场结果保留至退出世界。",x,y,width,InfoQuiet,.64f)+10;

        var results = review.Recent(soul);
        if(results.Count==0)
        {
            InfoLines("还没有完整记录。死亡、换剑魂或改变配阵会结束本次记录。",x,y,width,InfoQuiet,.68f);
            return body.Bottom;
        }
        combatReviewIndex=Math.Min(combatReviewIndex,results.Count-1);
        for (int index = 0; index < results.Count; index++)
        {
            var button=new Rectangle(x+index*(buttonWidth+10),y,buttonWidth,32);
            string label=index==0?"最近一阵":"上一阵";
            bool active=combatReviewIndex==index;
            if(InfoAction(button,label+(active && !JNavigation?" · 当前":""),active?Champagne:InfoQuiet,glyph:SoulGlyph.Book))
            {
                combatReviewIndex=index;
                combatReviewScroll=combatReviewHeight=0;
            }
            if (active && JNavigation) JActiveTab(button);
            var result=results[index];
            InfoLines($"均伤 {result.DamagePerSecond:N1}/秒\n有命中的秒数 {result.HitSeconds}/{SoulCombatReview.DurationSeconds}",
                button.X+4,button.Bottom+5,button.Width-8,InfoWhite,.67f);
        }
        y+=88;
        if(results.Count>1)
            y=InfoLines(results[0].TargetTypes.SequenceEqual(results[1].TargetTypes)?"两场命中的敌人种类相同，实际战况可能有差异。":
                "两场命中的敌人种类不同，比较伤害时请留意。",x,y,width,InfoQuiet,.64f)+9;

        var panel=new Rectangle(x,y,width,Math.Max(0,body.Bottom-y-10));
        if(panel.Height<=28)return body.Bottom;
        InfoSurface(panel,Accent);
        var viewport=new Rectangle(panel.X+10,panel.Y+14,Math.Max(1,panel.Width-20),panel.Height-28);
        combatReviewScroll=InfoScroll(viewport,combatReviewScroll,combatReviewHeight);
        InfoClip(viewport,()=>DrawCombatReviewResult(results[combatReviewIndex],viewport));
        InfoScrollMark(viewport,combatReviewScroll,combatReviewHeight,Accent);
        return body.Bottom;
    }

    private static void DrawCombatReviewResult(SoulCombatReviewResult result,Rectangle viewport)
    {
        int top=viewport.Y-combatReviewScroll,x=viewport.X+3,width=Math.Max(1,viewport.Width-10);
        var targets=result.TargetTypes.Take(4).Select(Lang.GetNPCNameValue);
        string targetInfo="交战目标 · "+string.Join("、",targets)+(result.TargetTypes.Count>4?$" 等{result.TargetTypes.Count}种":"");
        int y=InfoLines($"弹体伤害 {result.TotalDamage:N0} · 主攻 {result.PrimaryDamage:N0} · 附属 {result.DerivedDamage:N0}",
            x,top,width,Champagne,.74f)+6;
        y=InfoLines(targetInfo,x,y,width,InfoQuiet,.67f)+9;
        foreach(var slot in result.Build)
        {
            var line=result.Lines.FirstOrDefault(entry=>entry.Slot==slot.Slot);
            string figures=slot.Support?"支援 · 伤害归实际主槽":$"主攻 {line.Primary:N0} · 附属 {line.Derived:N0} · {line.Hits}次";
            bool link = JNavigation && WeaponCatalogue.TryGet(slot.Weapon, out _);
            int button = link ? Math.Min(124, width / 3) : 0;
            int start = y;
            y=InfoLines($"{SlotName(slot.Slot)} · {Lang.GetItemNameValue(slot.Weapon)}（面板{slot.Damage}） · {figures}",
                x,y,width-button-8,InfoWhite,.65f)+5;
            if (link)
            {
                if (InfoAction(new(x+width-button-6,start,button,30), "查看图鉴", Accent, glyph:SoulGlyph.Book))
                {
                    OpenWeaponCatalogue(slot.Weapon);
                    return;
                }
                y = Math.Max(y, start + 38);
            }
        }
        combatReviewHeight=y-top;
        combatReviewScroll=Math.Clamp(combatReviewScroll,0,Math.Max(0,combatReviewHeight-viewport.Height));
    }
}
