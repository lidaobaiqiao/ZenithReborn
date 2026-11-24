using System.Reflection;
using Microsoft.Xna.Framework;
using MonoMod.RuntimeDetour;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 通过实际绘制入口的按钮和滚轮操作验收，正式角色与武器对象不参与。
internal static class BuildNotesUiRenderCheck
{
    internal delegate void Frame(string name,int width,int height,Point? click,Point? hover,int wheel);
    private delegate bool ActionOriginal<TGlyph>(Rectangle bounds,string label,Color color,bool enabled,TGlyph glyph);
    private const BindingFlags Hidden=BindingFlags.Static|BindingFlags.NonPublic;
    private static readonly List<(string Label, Rectangle Bounds)> actions=[];
    private static readonly Func<Rectangle,bool> Visible=typeof(SoulUI).GetMethod("InfoVisible",Hidden).CreateDelegate<Func<Rectangle,bool>>();

    private static bool ReadAction<TGlyph>(ActionOriginal<TGlyph> original,Rectangle bounds,string label,Color color,bool enabled,TGlyph glyph)
    {
        if(enabled && Visible(bounds) && SoulUI.ContentBounds().Contains(bounds.Center)) actions.Add((label,bounds));
        return original(bounds,label,color,enabled,glyph);
    }

    private static T Field<T>(string name)=>(T)typeof(SoulUI).GetField(name,Hidden).GetValue(null);

    internal static object Run(SoulItem original,Player player,Frame render,out bool passed)
    {
        Item[] inventory=player.inventory;
        player.inventory=inventory.Select(item=>item.Clone()).ToArray();
        var soul=(SoulItem)player.inventory[0].ModItem;
        var review=player.GetModPlayer<SoulCombatReview>();
        var notebook=player.GetModPlayer<SoulBuildNotes>();
        var action=typeof(SoulUI).GetMethod("InfoAction",Hidden);
        var reader=typeof(BuildNotesUiRenderCheck).GetMethod(nameof(ReadAction),Hidden).MakeGenericMethod(action.GetParameters()[4].ParameterType);
        using var hook=new Hook(action,reader);
        int width=640,height=720;
        void Paint(string name,Point? click=null,Point? hover=null,int wheel=0)
        {actions.Clear();render("build-notes/"+name,width,height,click,hover,wheel);}
        Rectangle Button(string text)=>actions.FirstOrDefault(a=>a.Label==text).Bounds;
        void Click(string label,string name)
        {
            Rectangle bounds=Button(label);
            if(bounds.IsEmpty)throw new InvalidOperationException("找不到可点的构筑按键："+label+"，截图"+name);
            Paint(name,bounds.Center);
        }
        byte[] Snapshot()
        {using var stream=new MemoryStream();soul.NetSend(new BinaryWriter(stream));return stream.ToArray();}

        try
        {
            soul.SoulId=Guid.NewGuid().ToString("N");
            soul.Kills=SoulProgress.All;soul.Cores=63;soul.Seals=SoulCurses.All;
            int[] weapons=[ItemID.WoodenSword,ItemID.CopperShortsword,ItemID.TinBroadsword,ItemID.EnchantedSword,ItemID.Starfury,
                ItemID.Katana,ItemID.Muramasa,ItemID.LightsBane,ItemID.NightsEdge,ItemID.StarWrath];
            for(int index=0;index<weapons.Length;index++)soul.Hosts[index]=new Item(weapons[index]);
            soul.RefreshStats();
            player.selectedItem=0;
            SoulUI.Open(soul);SoulUI.SelectSlot(0);SoulUI.SelectArmoryPane(2);
            Paint("01-entry");Click("查看配阵笔记","02-open");
            bool opened=Field<int>("page")==SoulUIPages.BuildNotes;
            Paint("03-empty");Click("方案 2","04-plan-two");
            byte[] before=Snapshot();
            Click("记录当前配阵","05-record");
            var plan=notebook.Read(soul,1);
            bool saved=plan.Count>=8 && notebook.Read(soul,0).Count==0 && before.SequenceEqual(Snapshot());

            Paint("06-top");
            Rectangle recordTop=Button("用当前配阵更新方案"),tabTop=Button("方案 2 · 当前");
            Rectangle first=Button("定位剑位");
            if(first.IsEmpty)throw new InvalidOperationException("配阵笔记列表首屏没有剑位");
            Paint("07-header-stays",hover:tabTop.Center,wheel:-120);
            bool headerWheel=Field<int>("buildNoteScroll")==0;
            Paint("08-list-bottom",hover:first.Center,wheel:-120*30);
            bool fixedControls=headerWheel && Field<int>("buildNoteScroll")>0 && recordTop==Button("用当前配阵更新方案") &&
                tabTop==Button("方案 2 · 当前") && Field<int>("scroll")==0;
            var last=actions.Last(a=>a.Label=="定位剑位").Bounds;
            Paint("09-locate-slot",last.Center);
            bool located=Field<int>("page")==SoulUIPages.Weapons && SoulUI.SelectedSlot==plan[^1].Slot;

            SoulUI.SelectPage(SoulUIPages.BuildNotes);Paint("10-before-overwrite");
            Click("用当前配阵更新方案","11-request-overwrite");
            bool needsConfirmation=Field<bool>("confirmBuildNoteOverwrite") && ReferenceEquals(plan,notebook.Read(soul,1));
            var other=(SoulItem)new Item(soul.Type).ModItem;
            other.Attached=true;other.Hosts[0]=new Item(ItemID.WoodenSword);other.RefreshStats();
            player.inventory[3]=other.Item;
            SoulUI.Open(other);SoulUI.SelectPage(SoulUIPages.BuildNotes);Paint("12-other-soul");
            bool switchResets=Field<int>("buildNoteIndex")==0 && Field<int>("buildNoteScroll")==0 &&
                !Field<bool>("confirmBuildNoteOverwrite") && notebook.Read(other,1).Count==0 && ReferenceEquals(plan,notebook.Read(soul,1));

            SoulUI.Open(soul);SoulUI.SelectPage(SoulUIPages.BuildNotes);Paint("13-return-to-original");
            Click("方案 2","14-reselect-plan");
            var originalFirst=soul.Hosts[0];var replacement=player.inventory[1];
            soul.Hosts[0]=replacement;player.inventory[1]=originalFirst;soul.RefreshStats();
            byte[] replaced=Snapshot();
            Click("用当前配阵更新方案","15-request-new-build");Paint("16-confirmation");
            bool oldBuildRetained=ReferenceEquals(plan,notebook.Read(soul,1));
            Click("确认覆盖此方案","17-confirm-new-build");
            bool confirmed=oldBuildRetained && !Field<bool>("confirmBuildNoteOverwrite") &&
                notebook.Read(soul,1).First(entry=>entry.Slot==0).Weapon==ItemID.Search.GetName(replacement.type) &&
                replaced.SequenceEqual(Snapshot()) && ReferenceEquals(player.inventory[1],originalFirst);
            soul.Hosts[0]=originalFirst;player.inventory[1]=replacement;soul.RefreshStats();
            // 换入铁阔剑本身已合法登记矿石材料，后续页面从恢复武器后的真实收藏状态对照。
            byte[] beforeNavigation=Snapshot();
            Click("构筑推荐","18-open-guide");
            bool guideOpened=Field<int>("page")==SoulUIPages.BuildGuide;
            int lead=SoulBuildGuide.Read(soul,player).Suggestions[1].Lead;
            Paint("19-guide-default");Click("清场","20-guide-select-group");
            Paint("21-guide-group");Click("查看图鉴","22-open-catalogue");
            bool guideLinks=guideOpened && WeaponCatalogue.TryGet(lead,out var entry) && Field<int>("page")==SoulUIPages.Catalogue &&
                Field<int>("weaponFocus")==entry.Number;
            Paint("23-catalogue-from-guide");Click("返回构筑推荐","24-guide-return");
            Paint("25-guide-returned");
            bool guideReturn=Field<int>("page")==SoulUIPages.BuildGuide && Field<int>("buildGuideIndex")==1 && !Button("清场 · 当前").IsEmpty;
            SoulUI.SelectPage(SoulUIPages.Catalogue);Paint("26-catalogue-direct");
            guideReturn&=Button("返回构筑推荐").IsEmpty;

            SoulUI.Open(other);SoulUI.SelectPage(SoulUIPages.BuildNotes);
            Paint("27-second-soul");Click("构筑推荐","28-second-soul-guide");
            Paint("29-support-backpack");Click("预览寄宿","30-support-preview");
            bool exactPreview=Field<int>("page")==SoulUIPages.Weapons && SoulUI.SelectedSlot==10 && SoulUI.CandidateInventorySlot==1 &&
                other.SupportHosts[0].IsAir && ReferenceEquals(player.inventory[1],replacement);
            Paint("31-compact-preview");Click("返回构筑推荐","32-back-without-confirm");
            bool previewReadOnly=exactPreview && Field<int>("page")==SoulUIPages.BuildGuide && SoulUI.CandidateInventorySlot==-1 &&
                other.SupportHosts[0].IsAir && ReferenceEquals(player.inventory[1],replacement);
            Paint("33-back-to-support");Click("预览寄宿","34-preview-again");
            Paint("35-confirm-preview");Click("寄宿到剑位 S1","36-confirm-real-item");
            bool exactSwap=ReferenceEquals(other.SupportHosts[0],replacement) && player.inventory[1].IsAir &&
                SoulBuildGuide.Read(other,player).Weapons[(ItemID.IronBroadsword,false)].Status==BuildWeaponStatus.Effective;
            Paint("37-after-swap");
            bool fixedReturnAfterCommit=!Button("返回构筑推荐").IsEmpty;
            Click("取回背包","38-return-real-item");
            bool previewRoundtrip=previewReadOnly && exactSwap && fixedReturnAfterCommit && other.SupportHosts[0].IsAir &&
                ReferenceEquals(player.inventory[1],replacement);
            SoulUI.Open(soul);width=1440;height=900;

            SoulUI.SelectPage(SoulUIPages.BuildNotes);Paint("39-notes");Click("实战记录","40-open-review");
            Paint("41-review");Click("开始记录并返回战斗","42-start-review");
            bool started=review.IsRunning(soul) && SoulUI.EditingSoul==null;
            SoulUI.Open(soul);SoulUI.SelectPage(SoulUIPages.CombatReview);Paint("43-review-running");
            Click("取消本次记录","44-stop-review");
            bool reviewControls=started && !review.IsRunning(soul);

            SoulUI.DomainMode=false;SoulUI.SelectPage(SoulUIPages.BuildNotes);width=640;height=720;
            Paint("45-window");
            bool windowControls=SoulUI.ContentBounds().Contains(Button("返回武器寄宿")) &&
                SoulUI.ContentBounds().Contains(Button("记录当前配阵"));
            bool navigationReadOnly=beforeNavigation.SequenceEqual(Snapshot()) && ReferenceEquals(soul.Hosts[0],originalFirst) &&
                ReferenceEquals(player.inventory[1],replacement);
            passed=opened && saved && fixedControls && located && needsConfirmation && switchResets && confirmed && guideLinks && guideReturn && previewRoundtrip &&
                reviewControls && windowControls && navigationReadOnly;
            return new {opened,saved,fixedControls,located,needsConfirmation,switchResets,confirmed,guideLinks,guideReturn,previewRoundtrip,reviewControls,windowControls,navigationReadOnly};
        }
        finally
        {
            review.Cancel(soul);
            player.inventory=inventory;
            SoulUI.DomainMode=true;SoulUI.Open(original);
        }
    }
}
