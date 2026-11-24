using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulJourneyCheck
{
    internal static void Run(Action<bool,string> check)
    {
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        byte[] Snapshot(){using var s=new MemoryStream();soul.NetSend(new BinaryWriter(s));return s.ToArray();}
        check(SoulJourney.Read(soul).Action==JourneyAction.Attachment,"未附着旅程先解释友善相遇");
        soul.Attached=true;soul.KingMemory=true;
        check(SoulJourney.Read(soul).Key=="first-host","空魂不把支援或祝福当作实际主攻");
        soul.Hosts[10]=new Item(ItemID.CopperShortsword);soul.SupportHosts[5]=new Item(ItemID.TinBroadsword);
        check(SoulJourney.Read(soul).Action==JourneyAction.Hosting,"停用取回区不掩盖缺主攻的原因");
        soul.Hosts[0]=new Item(ItemID.WoodenSword);
        var before=Snapshot();var current=SoulJourney.Read(soul);
        check(current.Key=="gate-1"&&current.Curse==SoulCurse.Binding&&current.Description.Contains("克苏鲁之眼"),"已有主攻后引导真实个人主线目标");
        check(before.SequenceEqual(Snapshot()),"旅程查询不会改写物品或个人进度");
        soul.Kills=SoulProgress.Eye;before=Snapshot();current=SoulJourney.Read(soul);
        check(current.Key=="core-0"&&current.Action==JourneyAction.Core&&before.SequenceEqual(Snapshot()),"铭刻后提示融入或补办，但查询不自动授予魂芯");
        soul.Cores=1;current=SoulJourney.Read(soul);
        check(current.Key=="gate-2"&&current.Curse==null&&current.Description.Contains("邪恶Boss"),"邪恶分支不强制固定脑或世吞顺序");
        soul.Kills=SoulProgress.Eye|SoulProgress.Evil|SoulProgress.Skeleton|SoulProgress.Flesh;soul.Cores=3;
        check(SoulJourney.Read(soul).Curse==SoulCurse.Solitude,"机械阶段导航到独行组的实际铭刻");
        soul.Kills|=SoulProgress.Destroyer|SoulProgress.Retinazer|SoulProgress.Prime;
        check(SoulJourney.Read(soul).Description.Contains("魔焰眼")&&SoulJourney.Read(soul).Action==JourneyAction.Seals,"双子半完成仍提示缺失的一只，不能补办机魂");
        soul.Kills=SoulProgress.All;soul.Cores=63;current=SoulJourney.Read(soul);
        check(current.Key=="awakening"&&current.ItemType==ItemID.CopperShortsword,"十槽后指向真实缺少的天顶材料剑");
        soul.SupportHosts[0]=new Item(ItemID.CopperShortsword);
        check(SoulJourney.Read(soul).ItemType==ItemID.CopperShortsword&&!soul.Awakened,"支援中的材料不能冒充十个普通主槽");
        for(int i=0;i<10;i++)soul.Hosts[i]=new Item(SoulProgress.ZenithWeapons[i]);
        soul.RefreshStats();check(soul.Awakened&&SoulJourney.Read(soul).Action==JourneyAction.Seals,"永久复生后继续补齐自己的封印回忆");
        soul.Hosts[0]=new Item(ItemID.WoodenSword);
        check(soul.Awakened&&SoulJourney.Read(soul).Key!="awakening","永久复生不要求一直保留材料阵容");
        soul.Seals=SoulCurses.All;check(SoulJourney.Read(soul).Action==JourneyAction.Environments,"六封印完成后给出可执行的环境探索目标");
        current=SoulJourney.Read(soul);check(current.Description.Contains("手持这枚剑魂")&&current.Description.Contains("用剑魂攻击击败有效敌人"),"环境探索提示与实际手持及击败条件一致");
        soul.EnvironmentCollection=EnvironmentRules.All;check(SoulJourney.Read(soul).Key=="free-build","当前成长齐全后回到真实武器构筑，不显示未实现试炼入口");
        foreach(SoulCurse curse in Enum.GetValues<SoulCurse>())
        {
            var group=SoulCurses.Groups[(int)curse];
            for(int mask=0;mask<(1<<group.Length);mask++)
            {
                soul.LegacyReleased=0;soul.Seals=group.Where((_,i)=>(mask&(1<<i))!=0).Aggregate(0,(a,b)=>a|b);
                before=Snapshot();var view=SoulBossUnlocks.Read(soul,curse);var chapter=SoulMemoryStories.Read(view);
                check(chapter.RecordedStage==SoulCurses.StageForCount(System.Numerics.BitOperations.PopCount((uint)mask),group.Length)&&chapter.Story.Length>20,"六章回忆按任意真实击败顺序推进");
                check(before.SequenceEqual(Snapshot()),"章节阅读不改写铭刻或寄宿");
            }
            soul.Seals=0;soul.LegacyReleased=1<<(int)curse;
            var legacy=SoulMemoryStories.Read(SoulBossUnlocks.Read(soul,curse));
            check(legacy.LegacyAbility&&legacy.RecordedStage==CurseStage.Cursed,"旧档能力保留不伪造叙事回忆");
        }
        soul.LegacyReleased=0;soul.Seals=SoulCurses.Retinazer;
        check(SoulMemoryStories.Read(SoulBossUnlocks.Read(soul,SoulCurse.Solitude)).RecordedStage==CurseStage.Cursed,"单只双子不能让章节提前推进");
    }
}
