using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 记录生产命中框再回放点击，不在生产代码增加测试坐标、状态或导航副本。
internal static class JourneyUiRenderCheck
{
    internal delegate void Frame(string name,int width,int height,Point? click,bool continuation=false);
    private delegate bool PressOriginal(Rectangle r);
    private delegate void TargetOriginal(SoulBossTarget target,Rectangle r,int ordinal);
    private static bool bluntTargetVisible;
    private static readonly List<Rectangle> captured=[];
    private static int wantedHeight;
    private const BindingFlags Hidden=BindingFlags.Static|BindingFlags.NonPublic;
    private static bool Press(PressOriginal original,Rectangle r)
    {if(r.Height==wantedHeight)captured.Add(r);return original(r);}
    internal static Rectangle CaptureBounds(Action draw,int height)
    {
        captured.Clear();wantedHeight=height;
        using var hook=new MonoMod.RuntimeDetour.Hook(typeof(SoulUI).GetMethod("InfoPressed",Hidden),typeof(JourneyUiRenderCheck).GetMethod(nameof(Press),Hidden));
        draw();return captured.FirstOrDefault();
    }
    private static int Field(string name)=>(int)typeof(SoulUI).GetField(name,Hidden).GetValue(null);
    private static void Target(TargetOriginal original,SoulBossTarget target,Rectangle r,int ordinal)
    {
        var visible=typeof(SoulUI).GetMethod("InfoVisible",Hidden).CreateDelegate<Func<Rectangle,bool>>();
        if((target.Seal&(SoulCurses.Flesh|SoulCurses.Queen|SoulCurses.Empress))!=0&&visible(r))bluntTargetVisible=true;
        original(target,r,ordinal);
    }
    internal static object Run(SoulItem original,Player player,Frame frame,out bool passed)
    {
        Item[] inventory=player.inventory;player.inventory=inventory.Select(i=>i.Clone()).ToArray();
        bool readOnly=true,targetsFit=true,host=false,core=false,seals=false,catalogue=false,environments=false;
        int scenes=0;
        SoulItem New(bool attached=true,int kills=0,int cores=0)
        {
            var s=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;s.Attached=attached;s.KingMemory=attached;s.Kills=kills;s.Cores=cores;
            if(attached)s.Hosts[0]=new Item(ItemID.WoodenSword);
            player.inventory[0]=s.Item;SoulUI.Open(s);return s;
        }
        byte[] Snapshot(SoulItem s){using var stream=new MemoryStream();s.NetSend(new BinaryWriter(stream));return stream.ToArray();}
        Rectangle Scene(string name,SoulItem soul,int width=1440,int height=900)
        {
            byte[] before=Snapshot(soul);
            var bounds=CaptureBounds(()=>frame(name,width,height,null),36);
            readOnly&=before.SequenceEqual(Snapshot(soul));scenes++;
            if(soul.Attached)targetsFit&=!bounds.IsEmpty&&SoulUI.ContentBounds().Contains(bounds);
            return bounds;
        }
        try
        {
            var soul=New(false);Scene("journey-01-before-attachment",soul);Scene("journey-02-before-attachment-compact",soul,640,720);
            soul=New();soul.Hosts[0].TurnToAir();var bounds=Scene("journey-03-no-primary",soul);
            Scene("journey-04-no-primary-compact",soul,640,720);
            frame("journey-05-open-hosting",1440,900,bounds.Center);host=Field("page")==SoulUIPages.Weapons&&soul.Hosts.All(i=>i.IsAir);
            soul=New(kills:SoulProgress.Eye);bounds=Scene("journey-06-core-ready",soul);
            frame("journey-07-accept-core",1440,900,bounds.Center);core=soul.Cores==1&&soul.Capacity==2;
            soul=New(kills:SoulProgress.Eye|SoulProgress.Evil|SoulProgress.Skeleton|SoulProgress.Flesh,cores:3);bounds=Scene("journey-08-next-challenge",soul);
            byte[] sealsBefore=Snapshot(soul);frame("journey-09-open-seal",1440,900,bounds.Center);
            seals=Field("memoryTab")==2&&Field("sealFocus")== (int)SoulCurse.Solitude&&sealsBefore.SequenceEqual(Snapshot(soul));
            soul=New(kills:SoulProgress.All,cores:63);bounds=Scene("journey-10-awakening-materials",soul);
            byte[] catalogueBefore=Snapshot(soul);frame("journey-11-open-missing-weapon",1440,900,bounds.Center);
            catalogue=Field("page")==SoulUIPages.Catalogue&&Field("weaponFocus")==1&&catalogueBefore.SequenceEqual(Snapshot(soul));
            for(int i=0;i<10;i++)soul.Hosts[i]=new Item(SoulProgress.ZenithWeapons[i]);soul.RefreshStats();soul.Seals=SoulCurses.All;SoulUI.Open(soul);
            bounds=Scene("journey-12-environment-exploration",soul);frame("journey-13-open-environments",1440,900,bounds.Center);environments=Field("page")==SoulUIPages.Environments;
            soul.EnvironmentCollection=EnvironmentRules.All;SoulUI.Open(soul);Scene("journey-14-free-build",soul);
            soul=New(kills:SoulProgress.All,cores:63);
            for(int i=0;i<10;i++)soul.Hosts[i]=new Item(SoulProgress.ZenithWeapons[i]);soul.RefreshStats();
            soul.Seals=SoulCurses.All&~(SoulCurses.Flesh|SoulCurses.Queen|SoulCurses.Empress);SoulUI.Open(soul);
            bounds=Scene("journey-15-narrow-last-seal",soul,640,720);byte[] focusBefore=Snapshot(soul);
            frame("journey-16-narrow-seal-click",640,720,bounds.Center);
            frame("journey-17-new-seal-layout",640,720,null,true);
            bluntTargetVisible=false;
            using(var hook=new MonoMod.RuntimeDetour.Hook(typeof(SoulUI).GetMethod("DrawBossTarget",Hidden),typeof(JourneyUiRenderCheck).GetMethod(nameof(Target),Hidden)))
                frame("journey-18-last-seal-visible",640,720,null,true);
            bool narrowFocus=Field("memoryTab")==2&&Field("sealFocus")==5&&Field("pendingSealFocus")==-1&&Field("growthScroll")>0&&bluntTargetVisible&&focusBefore.SequenceEqual(Snapshot(soul));
            passed=readOnly&&targetsFit&&host&&core&&seals&&catalogue&&environments&&narrowFocus;
            return new{passed,readOnly,targetsFit,host,core,seals,catalogue,environments,narrowFocus,bluntTargetVisible,scenes,syntheticProductionInput=true,naturalGameplay=false};
        }
        finally{player.inventory=inventory;SoulUI.Open(original);}
    }
}
