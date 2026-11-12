using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 羁绊合同检查：经过实际主攻碰撞/派发或服务器中继，观察扣血与自有DoT预算。
// 同进程服务器入口不等于真实网络送达；真实多人由三进程夹具另验。
internal static class WoodBondContractCheck
{
    private const byte RotKind=1;
    private static int identity;
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static int HeadlessText(TextOriginal original,Rectangle area,Color color,string text,bool dramatic,bool dot)=>
        Main.dedServ?100:original(area,color,text,dramatic,dot);
    private static bool Near(float a,float b)=>Math.Abs(a-b)<.01f;
    private static readonly MethodInfo Receive=typeof(SoulItem).Assembly.GetType("ZenithReborn.WoodBondRelay",true)
        .GetMethod("Receive",BindingFlags.Public|BindingFlags.Static);

    // 帧中没有D或主攻序号字段；D与序号只能由服务器找到的真实弹幕提供。
    private readonly record struct RelayFrame(byte Kind,short Target,int NetId,int Weapon,short Slot,int Identity,string SoulId,int Sender=0);
    private sealed class Scene
    {
        public Player Player;
        public SoulItem Soul,OtherSoul;
        public NPC Target;
        public Projectile Blade;
        public RelayFrame Frame;
        public SoulSource Source=>Blade.GetGlobalProjectile<SoulSource>();
        public float Budget=>WoodCombat.OwnDotBudget(Target,Player.whoAmI,Soul.SoulId);
    }
    private static SoulItem Soul()
    {
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Kills=SoulProgress.All;soul.Cores=63;
        // 仅恢复正常机制，不授予祝福，避免额外祝福斩击混入羁绊扣血测量。
        soul.Seals=0;soul.LegacyReleased=63;
        for(int i=0;i<6;i++)soul.Hosts[i]=new Item(WoodTypes.Types[i]);
        soul.Hosts[6]=new Item(ItemID.LightsBane);soul.Hosts[7]=new Item(ItemID.NightsEdge);
        soul.Hosts[8]=new Item(ItemID.Muramasa);soul.RefreshStats();return soul;
    }
    private static Scene Setup(int sourceWeapon=ItemID.LightsBane,int damage=100)
    {
        foreach(var q in Main.projectile)q.active=false;
        foreach(var n in Main.npc)n.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);
        // 地图外的临时对象不读取Tilemap；不加载或改写任何人物/世界文件。
        var player=new Player{whoAmI=0,active=true,position=new Vector2(-1000,-1000)};
        player.ResetEffects();player.statLifeMax2=player.statLife=400;Main.player[0]=player;
        var soul=Soul();player.inventory[0]=soul.Item;player.selectedItem=0;
        var target=new NPC();target.SetDefaults(NPCID.Zombie);target.active=true;target.whoAmI=20;
        target.life=target.lifeMax=1000000;target.defense=0;target.knockBackResist=0;target.HideStrikeDamage=true;
        target.width=80;target.height=120;target.Center=player.Center+new Vector2(120,0);Main.npc[20]=target;
        // 用真实木质施加建立瘴毒及施加节流，后续主命中不能在同帧刷新该快照。
        WoodCombat.Apply(target,player,soul,100);
        Item host=soul.Active.Single(i=>i.type==sourceWeapon);
        int ordinal=Array.FindIndex(soul.Active.ToArray(),i=>ReferenceEquals(i,host));
        Main.screenPosition=Vector2.Zero;Main.mouseX=(int)target.Center.X;Main.mouseY=(int)target.Center.Y;
        int index=soul.EmitBlade(player,host,ordinal,soul.Active.Count());
        if(index<0||index>=Main.maxProjectiles)throw new Exception("羁绊夹具未能生成真实主攻");
        var blade=Main.projectile[index];blade.identity=++identity;blade.damage=damage;blade.CritChance=0;
        var native=(SoulBlade)blade.ModProjectile;native.SpecialDamage=damage;native.ThinbladeDisabled=false;
        native.AI();blade.Center=target.Center;
        var source=blade.GetGlobalProjectile<SoulSource>();
        return new(){Player=player,Soul=soul,Target=target,Blade=blade,
            Frame=new(RotKind,(short)target.whoAmI,target.netID,source.SourceWeapon,(short)source.HostSlot,blade.identity,soul.SoulId)};
    }
    private static byte[] DotSnapshot(Scene scene)
    {
        using var bytes=new MemoryStream();
        scene.Target.GetGlobalNPC<WoodCombat>().SendExtraAI(scene.Target,default,new BinaryWriter(bytes));return bytes.ToArray();
    }
    private static int Relay(RelayFrame frame)
    {
        using var bytes=new MemoryStream();
        using(var writer=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true))
        {
            writer.Write(frame.Kind);writer.Write(frame.Target);writer.Write(frame.NetId);writer.Write(frame.Weapon);
            writer.Write(frame.Slot);writer.Write(frame.Identity);writer.Write(frame.SoulId);
        }
        bytes.Position=0;using var reader=new BinaryReader(bytes);
        Receive.Invoke(null,new object[]{reader,frame.Sender});return checked((int)(bytes.Length-bytes.Position));
    }
    private static void Alternate(Scene scene,bool hold)
    {
        scene.OtherSoul=Soul();scene.Player.inventory[1]=scene.OtherSoul.Item;
        WoodCombat.Apply(scene.Target,scene.Player,scene.OtherSoul,100);
        if(hold)scene.Player.selectedItem=1;
    }
    private static int EngineHit(Scene scene)
    {
        DamageBalanceCheck.Damage=DamageBalanceCheck.PrimaryDamage=0;
        DamageBalanceCheck.Hits=DamageBalanceCheck.PrimaryHits=0;DamageBalanceCheck.Recording=true;
        try
        {
            scene.Blade.Center=scene.Target.Center;Array.Clear(scene.Blade.localNPCImmunity);Array.Clear(scene.Target.immune);
            scene.Blade.Damage();return checked((int)DamageBalanceCheck.PrimaryDamage);
        }
        finally{DamageBalanceCheck.Recording=false;}
    }
    internal static void Run(Action<bool,string> check)
    {
        int oldMode=Main.netMode,oldPlayer=Main.myPlayer,oldMouseX=Main.mouseX,oldMouseY=Main.mouseY;
        Vector2 oldScreen=Main.screenPosition;Player oldOwner=Main.player[0];
        var oldView=Main.GameViewMatrix;
        var oldProbe=(DamageBalanceCheck.Recording,DamageBalanceCheck.Damage,DamageBalanceCheck.PrimaryDamage,DamageBalanceCheck.Hits,DamageBalanceCheck.PrimaryHits);
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),new[]{typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)}),
            typeof(WoodBondContractCheck).GetMethod(nameof(HeadlessText),BindingFlags.Static|BindingFlags.NonPublic));
        try
        {
            foreach(int weapon in new[]{ItemID.LightsBane,ItemID.NightsEdge})
            foreach(int damage in new[]{100,4000})
            {
                var scene=Setup(weapon,damage);float budget=scene.Budget;int life=scene.Target.life;
                int primary=EngineHit(scene);float used=budget-scene.Budget,expected=Math.Min(budget*.25f,primary*.5f);
                check(primary>0&&DamageBalanceCheck.PrimaryHits==1,"真实实体剑碰撞进入一次主命中："+weapon+"/"+damage);
                check(expected>0&&Near(used,expected),"魔光/永夜按实际本击D结算瘴毒预算，覆盖25%与50%D两档限制");
                check(life-scene.Target.life-primary==Math.Max(1,(int)expected),"羁绊追加扣血与被提前结算的预算一致");
                check(Main.projectile.Count(p=>p.active&&SoulPrimaryCombat.IsPrimary(p))==1,"凋蚀直伤不生成或递归派发新主攻");
            }
            {
                var scene=Setup(ItemID.Muramasa);float budget=scene.Budget;int life=scene.Target.life;
                int primary=EngineHit(scene);
                check(primary>0&&life-scene.Target.life==primary,"村正作为真实来源只有本击，不能冒领魔光的羁绊补斩");
                check(Near(scene.Budget,budget),"即使正确魔光/永夜组合在场，村正来源也不消耗瘴毒预算");
            }
            {
                var scene=Setup(ItemID.NightsEdge);scene.Soul.Hosts[6].TurnToAir();float budget=scene.Budget;
                int primary=EngineHit(scene);
                check(primary>0&&Near(scene.Budget,budget),"仅村正/永夜的旧误接组合不能经实际主攻结算凋蚀");
            }
            VerifyIndependentImmunity(check);VerifyEmberRoots(check);VerifyRelay(check);
        }
        finally
        {
            foreach(var q in Main.projectile)q.active=false;foreach(var n in Main.npc)n.active=false;
            Main.player[0]=oldOwner;Main.netMode=oldMode;Main.myPlayer=oldPlayer;Main.mouseX=oldMouseX;Main.mouseY=oldMouseY;Main.screenPosition=oldScreen;
            Main.GameViewMatrix=oldView;
            (DamageBalanceCheck.Recording,DamageBalanceCheck.Damage,DamageBalanceCheck.PrimaryDamage,DamageBalanceCheck.Hits,DamageBalanceCheck.PrimaryHits)=oldProbe;
        }
    }
    private static void VerifyIndependentImmunity(Action<bool,string> check)
    {
        foreach(bool flying in new[]{false,true})
        {
            var scene=Setup(ItemID.Muramasa);Projectile primary=scene.Blade;
            if(flying)
            {
                primary.active=false;
                int id=Projectile.NewProjectile(new SoulPrimarySpawn(scene.Player,scene.Soul,scene.Soul.Hosts[8]),
                    scene.Target.Center,Vector2.Zero,ModContent.ProjectileType<FlyingBladeShot>(),100,0,0,ItemID.Muramasa);
                primary=Main.projectile[id];
            }
            primary.Center=scene.Target.Center;scene.Target.immune[0]=60;int life=scene.Target.life;
            primary.Damage();
            check(scene.Target.life<life,"附属攻击占用原版拥有者免疫时，独立主攻仍能实际命中："+flying);
            life=scene.Target.life;primary.Damage();
            check(scene.Target.life==life&&primary.localNPCImmunity[scene.Target.whoAmI]>0,
                "独立主攻仍遵守自己的局部命中冷却，不会每次Damage都追加伤害："+flying);
            Array.Clear(primary.localNPCImmunity);scene.Target.friendly=true;
            check(SoulPrimaryCombat.IndependentHit(primary,scene.Target)==null,"独立主攻许可不强行放开友善目标："+flying);
            scene.Target.friendly=false;scene.Target.immortal=true;
            check(SoulPrimaryCombat.IndependentHit(primary,scene.Target)==null,"独立主攻许可不强行放开无敌目标："+flying);
            scene.Target.immortal=false;WoodContractNpcGate.Target=scene.Target;
            try
            {
                life=scene.Target.life;primary.Damage();
                check(scene.Target.life==life,"NPC独立阶段禁伤钩子仍可拒绝主攻，明确许可不会吞掉后续false："+flying);
            }
            finally{WoodContractNpcGate.Target=null;}
        }
    }
    private static void VerifyEmberRoots(Action<bool,string> check)
    {
        var scene=Setup();
        scene.Soul.Hosts[5]=new Item(ItemID.AshWoodSword);
        scene.Soul.Hosts[8]=new Item(ItemID.FieryGreatsword);scene.Soul.RefreshStats();
        WoodCombat.Apply(scene.Target,scene.Player,scene.Soul,100);
        // 同一蠕虫的头部在范围外、两个可受伤节段在范围内；另一个独立敌人仍应获得第三个名额。
        NPC Add(int index,Vector2 offset,int root=-1)
        {
            var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=index;npc.active=true;
            npc.life=npc.lifeMax=1000000;npc.defense=0;npc.HideStrikeDamage=true;
            npc.realLife=root;npc.Center=scene.Target.Center+offset;Main.npc[index]=npc;return npc;
        }
        var head=Add(21,new(500,0));var first=Add(22,new(10,0),21);var second=Add(23,new(20,0),21);
        var independent=Add(24,new(30,0));int life=scene.Target.life,rootLife=head.life,otherLife=independent.life;
        var ember=typeof(SoulItem).Assembly.GetType("ZenithReborn.WoodBondEmber",true);
        var hit=new WoodBondHit(scene.Player,scene.Soul,ItemID.FieryGreatsword,8,8,scene.Target,100,true);
        ember.GetMethod("Execute",BindingFlags.Public|BindingFlags.Static).Invoke(null,new object[]{hit});
        check(life-scene.Target.life==30,"灰烬繁生触发目标只结算一次30%D");
        check(rootLife-head.life==30,"同一敌人的多个有效节段仅结算一跳灰烬爆发");
        check(otherLife-independent.life==30,"重复节段不占用名额，第三个不同敌人仍获得爆发");
        check(Main.projectile.Count(p=>p.active&&SoulPrimaryCombat.IsPrimary(p))==1,"灰烬爆发没有生成新主攻或递归");
    }
    private static void VerifyRelay(Action<bool,string> check)
    {
        foreach(int weapon in new[]{ItemID.LightsBane,ItemID.NightsEdge})
        foreach(int damage in new[]{40,4000})
        {
            var scene=Setup(weapon,damage);float budget=scene.Budget;int life=scene.Target.life;
            // 将SpecialDamage故意设为另一数值，证明中继D取实际弹幕damage，而非面板/特技快照。
            ((SoulBlade)scene.Blade.ModProjectile).SpecialDamage=9999;
            Main.netMode=NetmodeID.Server;Main.myPlayer=255;int unread=Relay(scene.Frame);
            float expected=Math.Min(budget*.25f,damage*.5f);
            check(unread==0,"服务器读取完整中继帧，协议没有新增客户端D字段");
            check(Near(budget-scene.Budget,expected)&&expected>0,"合法服务器中继按真实弹幕伤害消耗DoT预算");
            check(life-scene.Target.life==Math.Max(1,(int)expected),"合法服务器中继造成对应实际NPC扣血");
            float after=scene.Budget;life=scene.Target.life;Relay(scene.Frame);
            check(Near(scene.Budget,after)&&scene.Target.life==life,"服务器重复中继仍受本目标凋蚀冷却约束");
        }
        Reject(check,"另一个有效持魂的帧不能借用旧魂弹幕",s=>Alternate(s,true),(s,f)=>f with{SoulId=s.OtherSoul.SoulId});
        Reject(check,"真实弹幕的魂身份必须与帧一致",s=>{Alternate(s,false);s.Source.SoulId=s.OtherSoul.SoulId;});
        Reject(check,"帧中的另一把合法武器及主槽不能借用当前弹幕",null,(s,f)=>f with{Weapon=ItemID.NightsEdge,Slot=7});
        Reject(check,"真实弹幕武器与帧武器不一致",s=>s.Source.SourceWeapon=ItemID.NightsEdge);
        Reject(check,"帧槽号不一致",null,(s,f)=>f with{Slot=7});
        Reject(check,"真实弹幕槽号必须与帧一致",s=>s.Source.HostSlot=7);
        Reject(check,"负槽号不能索引或结算",s=>s.Source.HostSlot=-1,(s,f)=>f with{Slot=-1});
        Reject(check,"真实主攻序号不得伪装其他有效主剑",s=>s.Source.PrimaryOrdinal=7);
        Reject(check,"负主攻序号拒绝",s=>s.Source.PrimaryOrdinal=-1);
        Reject(check,"不存在的弹幕身份拒绝",null,(s,f)=>f with{Identity=f.Identity+100000});
        Reject(check,"其他拥有者的弹幕身份不能借用",s=>s.Blade.owner=1);
        Reject(check,"已结束的真实弹幕不能结算",s=>s.Blade.active=false);
        Reject(check,"带合法元数据的非主攻弹幕仍不能中继",s=>{
            int id=s.Blade.identity;s.Blade.SetDefaults(ProjectileID.EnchantedBeam);s.Blade.active=true;s.Blade.owner=0;s.Blade.identity=id;s.Blade.damage=100;
            var source=s.Source;source.SoulId=s.Soul.SoulId;source.SourceWeapon=ItemID.LightsBane;source.HostSlot=6;source.PrimaryOrdinal=6;
        });
        Reject(check,"未手持来源剑魂不能触发",s=>{s.Player.inventory[1]=new Item(ItemID.WoodenSword);s.Player.selectedItem=1;});
        Reject(check,"当前持有另一枚魂时旧弹幕不能触发",s=>Alternate(s,true));
        Reject(check,"支援位武器不能冒充真实主攻",s=>{
            s.Soul.SupportHosts[0]=s.Soul.Hosts[6];s.Soul.Hosts[6]=new Item();s.Source.HostSlot=10;
        },(s,f)=>f with{Slot=10});
        Reject(check,"来源武器被取下不能沿用旧命中",s=>s.Soul.Hosts[6].TurnToAir());
        Reject(check,"组合条件失效时重判失败",s=>s.Soul.Hosts[7].TurnToAir());
        Reject(check,"村正不能伪装凋蚀来源",null,(s,f)=>f with{Weapon=ItemID.Muramasa,Slot=8});
        Reject(check,"未知羁绊种类拒绝",null,(s,f)=>f with{Kind=255});
        Reject(check,"已死亡玩家拒绝",s=>s.Player.dead=true);
        Reject(check,"未在位玩家拒绝",s=>s.Player.active=false);
        Reject(check,"目标类型被替换时拒绝",null,(s,f)=>f with{NetId=NPCID.Skeleton});
        Reject(check,"过远目标拒绝",s=>s.Target.Center=s.Player.Center+new Vector2(5000,0));
    }
    private static void Reject(Action<bool,string> check,string name,Action<Scene> arrange=null,Func<Scene,RelayFrame,RelayFrame> packet=null)
    {
        // 每个拒绝场景新建玩家、魂、目标和真实弹幕，正例冷却不能把错误接受伪装成拒绝。
        var scene=Setup();arrange?.Invoke(scene);
        var frame=packet==null?scene.Frame:packet(scene,scene.Frame);
        byte[] before=DotSnapshot(scene);int life=scene.Target.life;
        Main.netMode=NetmodeID.Server;Main.myPlayer=255;int unread=Relay(frame);
        check(unread==0&&before.SequenceEqual(DotSnapshot(scene))&&scene.Target.life==life,"中继拒绝且所有贡献快照/预算和生命不变："+name);
    }
}

// 只在本合同场景临时拒绝指定目标，模拟其他模组的NPC阶段禁伤，不改变生产目标类型。
public class WoodContractNpcGate : GlobalNPC
{
    internal static NPC Target;
    public override bool? CanBeHitByProjectile(NPC npc,Projectile projectile)=>ReferenceEquals(npc,Target)?false:null;
}
