using Microsoft.Xna.Framework;

namespace ZenithReborn;

// 旅程卡提供当前可执行的入口；具体进度和补办仍调用原有权威模块。
public partial class SoulUI
{
    private static void FocusSealMemory(int index)
    {
        SelectMemoryGroup(2);
        pendingSealFocus = sealFocus = index;
        growthScroll = growthContentHeight = 0;
        bossAnimationStarted = UiTime;
    }

    private static int DrawJourneyObjective(SoulItem soul,int x,int y,int width)
    {
        var objective=SoulJourney.Read(soul);
        y=InfoBlock(objective.Title,objective.Description,x,y,width,Champagne,SoulGlyph.Memory);
        if(InfoAction(new(x,y,width,36),objective.Button,Champagne))
        {
            switch(objective.Action)
            {
                case JourneyAction.Hosting:
                    LocateInJiansu();
                    if (JNavigation) { jiansuHosting=true; jiansuLibraryFilter=1; jiansuLibraryScroll=0; }
                    break;
                case JourneyAction.Core:SoulProgress.RequestCoreRecovery(soul);break;
                case JourneyAction.Seals:
                    FocusSealMemory(objective.Curse.HasValue ? (int)objective.Curse.Value : -1);break;
                case JourneyAction.Catalogue:
                    OpenWeaponCatalogue(objective.ItemType);break;
                case JourneyAction.Environments:SelectPage(SoulUIPages.Environments);break;
            }
        }
        return y+52;
    }
    private static int DrawMemoryStory(SoulBossUnlockView view,int x,int y,int width,bool draw)
    {
        var chapter=SoulMemoryStories.Read(view);
        if(draw)Text("记忆 · "+chapter.Title,new(x,y),Champagne*DetailReveal,.78f);
        y=InfoLines(chapter.Story,x,y+30,width,InfoWhite*DetailReveal,.71f,draw:draw)+18;
        if(chapter.LegacyAbility)y=InfoLines("旧档保留了解咒能力；这一章仍只随实际个人铭刻展开，不会补写未曾记录的胜利。",x,y,width,InfoQuiet*DetailReveal,.61f,draw:draw)+18;
        return y;
    }
}
