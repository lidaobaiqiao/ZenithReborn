using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 双剑实际碰撞与权威协议候选；造魂、主攻生成和命中复用已存在的四剑辅助。
internal static class CavernSwordCheck
{
    private static (Player Player,SoulItem Soul,Projectile Parent) Setup(int type,bool support=false,bool flying=false)
    {
        int host=support?ItemID.WoodenSword:type;
        int[] hosts=flying?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,host]:[host];
        var (player,soul)=EarlySwordCheck.Setup(hosts);
        if(support){soul.SupportHosts[0]=new Item(type);soul.RefreshStats();}
        var parent=flying?EarlySwordCheck.Flying(player,soul,host):EarlySwordCheck.Native(player,soul);
        return(player,soul,parent);
    }
    private static NPC Target(Player player,int slot=20,bool half=true)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.active=true;npc.whoAmI=slot;
        npc.lifeMax=1000000;npc.life=half?400000:750000;npc.defense=0;npc.knockBackResist=.7f;
        npc.noGravity=npc.noTileCollide=false;npc.HideStrikeDamage=true;npc.width=80;npc.height=120;
        npc.Center=player.Center+new Vector2(120,0);Main.npc[slot]=npc;
        npc.GetGlobalNPC<CavernSwordTarget>().OnSpawn(npc,new EntitySource_Misc("双剑目标出生"));
        return npc;
    }
    private static Projectile[] Cuts()=>Main.projectile.Where(p=>p.active&&p.ModProjectile is CavernBloodCut).ToArray();
    private static void HideTargets(){foreach(var n in Main.npc)n.active=false;}
    private static void Disable(Projectile parent)
    {
        if(parent.ModProjectile is SoulBlade blade){blade.ThinbladeDisabled=true;return;}
        var shot=(FlyingBladeShot)parent.ModProjectile;using var stream=new MemoryStream();shot.SendExtraAI(new BinaryWriter(stream));
        var bytes=FlyingBirthCheck.ReplaceBirth(stream.ToArray(),new(shot.Birth.Offset,true));using var incoming=new MemoryStream(bytes);shot.ReceiveExtraAI(new BinaryReader(incoming));
    }
    internal static void Run(Action<bool,string> check)
    {
        var oldOwner=Main.player[0];var oldRand=Main.rand;var oldView=Main.GameViewMatrix;var oldScreen=Main.screenPosition;
        int oldMode=Main.netMode,oldMy=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY;
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(EarlySwordCheck).GetMethod("HeadlessText",BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            foreach(bool support in new[]{false,true})foreach(bool flying in new[]{false,true})
            {Bone(check,support,flying);Blood(check,support,flying);}
            BoneRejectedTargets(check);PausedAndDisabled(check);Tokens(check);BoneServer(check);BloodCancelled(check);SharedBudget(check);DummyFirst(check);BoneEcho(check);
        }
        finally
        {
            foreach(var p in Main.projectile)p.active=false;HideTargets();Main.player[0]=oldOwner;Main.rand=oldRand;Main.GameViewMatrix=oldView;
            Main.screenPosition=oldScreen;Main.netMode=oldMode;Main.myPlayer=oldMy;Main.mouseX=oldX;Main.mouseY=oldY;
        }
    }
    private static void Bone(Action<bool,string> check,bool support,bool flying)
    {
        var (player,soul,parent)=Setup(ItemID.BoneSword,support,flying);var npc=Target(player);var state=npc.GetGlobalNPC<CavernSwordTarget>();
        int hp=npc.life,frames=support?6:12;string label=(support?"支援":"自身")+(flying?"飞刃":"实体剑");
        EarlySwordCheck.Hit(parent,npc);
        check(npc.life<hp&&state.BoneLeft==frames&&state.BoneResistanceLeft==150,"真实Damage派发骨控与共享抗控："+label);
        bool preserved=true;
        for(int i=0;i<frames;i++){npc.velocity=new Vector2(3,5);state.PostAI(npc);preserved&=npc.velocity.X==0&&npc.velocity.Y==5;}
        check(preserved&&state.BoneLeft==0&&state.BoneResistanceLeft==150-frames,"骨控逐帧仅钳X、保Y且时长精确："+label);
        player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();HideTargets();var second=Target(player,21);hp=second.life;
        EarlySwordCheck.Hit(parent,second);
        check(second.life<hp&&second.GetGlobalNPC<CavernSwordTarget>().BoneLeft==0,"清提供者冷却后同主攻再命中新主体仍不重复："+label);
        second.active=false;npc.active=true;
        while(state.BoneResistanceLeft>1)state.PostAI(npc);
        var before=EarlySwordCheck.Native(player,soul,flying?4:0);EarlySwordCheck.Hit(before,npc);
        check(state.BoneLeft==0&&state.BoneResistanceLeft==1,"抗控剩1帧仍拒绝其他真实主攻："+label);
        state.PostAI(npc);player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();
        var after=EarlySwordCheck.Native(player,soul,flying?4:0);EarlySwordCheck.Hit(after,npc);
        check(state.BoneLeft==frames&&state.BoneResistanceLeft==150,"抗控150帧结束后新主攻可重新授控："+label);
    }
    private static void BoneRejectedTargets(Action<bool,string> check)
    {
        foreach(string invalid in new[]{"Boss","分节","免击退","悬浮","穿墙","友善","无敌"})
        {
            var (player,soul,parent)=Setup(ItemID.BoneSword);var npc=Target(player);
            switch(invalid)
            {
                case "Boss":npc.boss=true;break;
                case "分节":var root=Target(player,30);root.Center+=new Vector2(1000,0);npc.realLife=30;break;
                case "免击退":npc.knockBackResist=0;break;
                case "悬浮":npc.noGravity=true;break;
                case "穿墙":npc.noTileCollide=true;break;
                case "友善":npc.friendly=true;break;
                case "无敌":npc.dontTakeDamage=true;break;
            }
            EarlySwordCheck.Hit(parent,npc);
            check(npc.GetGlobalNPC<CavernSwordTarget>().BoneLeft==0&&npc.GetGlobalNPC<CavernSwordTarget>().BoneResistanceLeft==0,"实际命中路径不授予非法骨控："+invalid);
        }
    }
    private static void PausedAndDisabled(Action<bool,string> check)
    {
        foreach(int type in new[]{ItemID.BoneSword,ItemID.BloodButcherer})
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);soul.SupportHosts[4]=new Item(type);soul.RefreshStats();
            var npc=Target(player);EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),npc);
            check(!soul.TraitSupports.Any(i=>i.type==type)&&npc.GetGlobalNPC<CavernSwordTarget>().BoneLeft==0&&Cuts().Length==0,"暂停支援不参与双剑派发："+type);
            foreach(bool flying in new[]{false,true})
            {
                var scenario=Setup(type,false,flying);player=scenario.Player;soul=scenario.Soul;var parent=scenario.Parent;
                npc=Target(player);int hp=npc.life;Disable(parent);EarlySwordCheck.Hit(parent,npc);
                check(npc.life==hp&&npc.GetGlobalNPC<CavernSwordTarget>().BoneLeft==0&&Cuts().Length==0,"残缺父真实Damage不消费双剑首击："+type+(flying?"飞刃":"实体剑"));
            }
        }
    }
    private static byte[] TargetPacket(NPC npc)
    {using var stream=new MemoryStream();npc.GetGlobalNPC<CavernSwordTarget>().SendExtraAI(npc,null,new BinaryWriter(stream));return stream.ToArray();}
    private static bool ReadTarget(NPC npc,byte[] bytes)
    {using var stream=new MemoryStream(bytes);npc.GetGlobalNPC<CavernSwordTarget>().ReceiveExtraAI(npc,null,new BinaryReader(stream));return stream.Position==stream.Length;}
    private static byte[] TargetPacket(long token,short left,short resistance)
    {using var stream=new MemoryStream();var writer=new BinaryWriter(stream);writer.Write(token);writer.Write(left);writer.Write(resistance);return stream.ToArray();}
    private static void Tokens(Action<bool,string> check)
    {
        var (player,soul,parent)=Setup(ItemID.BoneSword);var npc=Target(player);var state=npc.GetGlobalNPC<CavernSwordTarget>();
        long first=state.Token;EarlySwordCheck.Hit(parent,npc);byte[] bytes=TargetPacket(npc);
        check(first>0,"显式OnSpawn产生权威非零Token");
        Main.netMode=NetmodeID.MultiplayerClient;var observed=Target(player,21);var remote=observed.GetGlobalNPC<CavernSwordTarget>();
        check(remote.Token==0&&!remote.ApplyBone(observed,12),"客户端出生尚无Token且不能自行授控");
        check(ReadTarget(observed,bytes)&&remote.Token==first&&remote.BoneLeft==12&&remote.BoneResistanceLeft==150,"NPC Token/控制/抗控对称往返");
        observed.velocity=new Vector2(4,6);remote.PostAI(observed);
        check(observed.velocity.X==0&&observed.velocity.Y==6&&remote.BoneLeft==11,"观测端仅重放服务器授予的水平控制");
        check(ReadTarget(observed,TargetPacket(-1,1000,-1))&&remote.Token==0&&remote.BoneLeft==0&&remote.BoneResistanceLeft==0,"非法出生令牌使状态收敛为空");
        check(ReadTarget(observed,TargetPacket(first,1000,1000))&&remote.BoneLeft==12&&remote.BoneResistanceLeft==150,"网络过大帧数收敛到唯一规则上限");
        check(ReadTarget(observed,TargetPacket(first,12,0))&&remote.BoneLeft==0,"控制时长不能超出剩余抗控窗口");
        Main.netMode=NetmodeID.Server;check(ReadTarget(npc,TargetPacket(0,0,0))&&state.Token==first&&state.BoneLeft==12,"服务器消费伪造NPC帧但不接受覆盖权威状态");
        Main.netMode=NetmodeID.SinglePlayer;state.OnSpawn(npc,new EntitySource_Misc("同槽重生"));
        check(state.Token>0&&state.Token!=first&&state.BoneLeft==0,"同槽同netID再次出生取得不同Token并清旧控");
    }
    private static byte[] BonePacket(Projectile p,NPC npc,int? identity=null,int? netId=null,long? token=null)
    {
        using var stream=new MemoryStream();var writer=new BinaryWriter(stream);writer.Write(identity??p.identity);writer.Write((short)npc.whoAmI);
        writer.Write(netId??npc.netID);writer.Write(token??npc.GetGlobalNPC<CavernSwordTarget>().Token);return stream.ToArray();
    }
    private static void Receive(byte[] bytes,int who=0)
    {using var stream=new MemoryStream(bytes);BoneSwordRelay.Receive(new BinaryReader(stream),who);}
    private static void BoneServer(Action<bool,string> check)
    {
        foreach(bool support in new[]{false,true})
        {
            var (player,soul,parent)=Setup(ItemID.BoneSword,support);var npc=Target(player);Main.netMode=NetmodeID.Server;int hp=npc.life;
            EarlySwordCheck.Hit(parent,npc);check(npc.life<hp&&npc.GetGlobalNPC<CavernSwordTarget>().BoneLeft==0,"服务器真实命中不预先占用本机派发预算");
            byte[] packet=BonePacket(parent,npc);Receive(packet);var state=npc.GetGlobalNPC<CavernSwordTarget>();
            check(state.BoneLeft==(support?6:12)&&state.BoneResistanceLeft==150,"合法骨控服务器包按真实提供者施加："+(support?"支援":"自身"));
            Receive(packet);check(state.BoneLeft==(support?6:12)&&state.BoneResistanceLeft==150,"服务器立即重放包不再次授控");
            for(int i=0;i<150;i++)state.PostAI(npc);player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();Receive(packet);
            check(state.BoneLeft==0&&state.BoneResistanceLeft==0,"抗控/冷却结束后的同主攻旧包仍被一次预算挡住");
        }
        foreach(string invalid in new[]{"owner","identity","魂","来源武器","主槽","序号","netID","Token","零Token","距离","残缺","换持物","槽复用"})
        {
            var (player,soul,parent)=Setup(ItemID.BoneSword);var npc=Target(player);parent.Center=npc.Center;
            var source=parent.GetGlobalProjectile<SoulSource>();string id=source.SoulId;int weapon=source.SourceWeapon,slot=source.HostSlot,ordinal=source.PrimaryOrdinal;
            byte[] packet=BonePacket(parent,npc);int who=0;Vector2 center=parent.Center;
            switch(invalid)
            {
                case "owner":who=1;break;
                case "identity":packet=BonePacket(parent,npc,identity:parent.identity+10000);break;
                case "魂":source.SoulId=Guid.NewGuid().ToString("N");break;
                case "来源武器":source.SourceWeapon=ItemID.IronBroadsword;break;
                case "主槽":source.HostSlot=9;break;
                case "序号":source.PrimaryOrdinal=9;break;
                case "netID":packet=BonePacket(parent,npc,netId:npc.netID+1);break;
                case "Token":packet=BonePacket(parent,npc,token:npc.GetGlobalNPC<CavernSwordTarget>().Token+10000);break;
                case "零Token":packet=BonePacket(parent,npc,token:0);break;
                case "距离":parent.Center+=new Vector2(181,0);break;
                case "残缺":Disable(parent);break;
                case "换持物":player.inventory[1]=new Item(ItemID.IronBroadsword);player.selectedItem=1;break;
                case "槽复用":npc.GetGlobalNPC<CavernSwordTarget>().OnSpawn(npc,new EntitySource_Misc("服务端目标重生"));break;
            }
            Main.netMode=NetmodeID.Server;Receive(packet,who);var state=npc.GetGlobalNPC<CavernSwordTarget>();
            check(state.BoneLeft==0&&state.BoneResistanceLeft==0,"独立新场景服务器拒绝非法骨控包："+invalid);
            source.SoulId=id;source.SourceWeapon=weapon;source.HostSlot=slot;source.PrimaryOrdinal=ordinal;parent.Center=center;
            ((SoulBlade)parent.ModProjectile).ThinbladeDisabled=false;player.selectedItem=0;
            Receive(BonePacket(parent,npc));check(state.BoneLeft==12&&state.BoneResistanceLeft==150,"非法包未消费合法请求的预算或提供者CD："+invalid);
        }
    }
    private static void Blood(Action<bool,string> check,bool support,bool flying)
    {
        var (player,soul,parent)=Setup(ItemID.BloodButcherer,support,flying);var npc=Target(player);int hp=npc.life;
        EarlySwordCheck.Hit(parent,npc);var cuts=Cuts();string label=(support?"支援":"自身")+(flying?"飞刃":"实体剑");
        check(npc.life<hp&&cuts.Length==1,"半血目标真实父体命中生成唯一追斩："+label);
        var cut=cuts[0];var source=cut.GetGlobalProjectile<SoulSource>();var parentSource=parent.GetGlobalProjectile<SoulSource>();
        int expected=Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*(support?.25f:.45f)));
        check(cut.damage==expected&&cut.CritChance==37&&cut.DamageType==DamageClass.Melee,"追斩45%/25%D快照与暴击继承："+label);
        check(source.SoulId==soul.SoulId&&source.SourceWeapon==parentSource.SourceWeapon&&source.HostSlot==parentSource.HostSlot&&source.PrimaryOrdinal==parentSource.PrimaryOrdinal&&!SoulPrimaryCombat.IsPrimary(cut),"追斩真实槽位归属且不成为主攻："+label);
        player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();EarlySwordCheck.Hit(parent,npc);
        check(Cuts().Length==1,"清提供者冷却后同父体再命中不生成第二追斩："+label);
        var other=Target(player,21);hp=npc.life;int otherLife=other.life;bool quiet=!cut.friendly;
        for(int frame=1;frame<10;frame++){cut.ModProjectile.AI();cut.Damage();quiet&=npc.life==hp&&other.life==otherLife&&!cut.friendly;}
        check(quiet,"10帧出刀节点以前实际Damage始终不扣血："+label);
        cut.ModProjectile.AI();cut.Damage();check(npc.life<hp&&other.life==otherLife,"第10帧真实追斩只伤锁定原主体："+label);
        hp=npc.life;cut.localNPCImmunity[npc.whoAmI]=0;npc.immune[0]=0;cut.Damage();cut.ModProjectile.AI();cut.Damage();
        check(npc.life==hp&&other.life==otherLife&&!cut.friendly,"清局部免疫也不能让已消费追斩再次伤害或转火："+label);
        using var bytes=new MemoryStream();((CavernBloodCut)cut.ModProjectile).SendExtraAI(new BinaryWriter(bytes));
        var copy=new Projectile();copy.SetDefaults(cut.type);copy.owner=0;bytes.Position=0;((CavernBloodCut)copy.ModProjectile).ReceiveExtraAI(new BinaryReader(bytes));
        using var round=new MemoryStream();((CavernBloodCut)copy.ModProjectile).SendExtraAI(new BinaryWriter(round));
        check(bytes.Position==bytes.Length&&bytes.ToArray().SequenceEqual(round.ToArray())&&copy.CritChance==37,"追斩Token/落点/年龄/消费/暴击网络往返精确："+label);
    }
    private static void BloodCancelled(Action<bool,string> check)
    {
        foreach(string invalid in new[]{"非半血","死亡","越距","换持物","换魂","同槽新Token","来源撤下"})
        {
            var (player,soul,parent)=Setup(ItemID.BloodButcherer);var npc=Target(player,half:invalid!="非半血");
            EarlySwordCheck.Hit(parent,npc);
            if(invalid=="非半血"){check(Cuts().Length==0,"非半血目标实际父命中不生成追斩");continue;}
            var cut=Cuts()[0];long token=npc.GetGlobalNPC<CavernSwordTarget>().Token;int netId=npc.netID;
            switch(invalid)
            {
                case "死亡":npc.life=0;npc.active=false;break;
                case "越距":npc.Center+=new Vector2(161,0);break;
                case "换持物":player.inventory[1]=new Item(ItemID.IronBroadsword);player.selectedItem=1;break;
                case "换魂":var replacement=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;replacement.Attached=true;player.inventory[0]=replacement.Item;break;
                case "同槽新Token":npc.GetGlobalNPC<CavernSwordTarget>().OnSpawn(npc,new EntitySource_Misc("追斩目标复用"));break;
                case "来源撤下":soul.Hosts[0]=new Item();soul.RefreshStats();break;
            }
            int hp=npc.life;cut.ModProjectile.AI();if(cut.active)cut.Damage();
            check(!cut.active&&npc.life==hp,"实际追斩AI取消且无追加扣血："+invalid);
            if(invalid=="同槽新Token")check(npc.netID==netId&&npc.GetGlobalNPC<CavernSwordTarget>().Token!=token,"同槽同类型仅Token变化也足以取消旧追斩");
        }
    }
    private static void SharedBudget(Action<bool,string> check)
    {
        foreach(int type in new[]{ItemID.CactusSword,ItemID.FieryGreatsword})
        {
            var (player,soul)=EarlySwordCheck.Setup(type,ItemID.WoodenSword,ItemID.RichMahoganySword,ItemID.BorealWoodSword,ItemID.PalmWoodSword);
            soul.SupportHosts[0]=new Item(ItemID.BoneSword);soul.SupportHosts[1]=new Item(ItemID.BloodButcherer);soul.RefreshStats();
            var npc=Target(player);EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),npc);
            var kind=type==ItemID.CactusSword?EarlySwordKind.Cactus:EarlySwordKind.Volcano;
            int expected=type==ItemID.CactusSword?2:1;
            check(Main.projectile.Count(p=>p.active&&p.GetGlobalProjectile<EarlySwordPayload>().Kind==kind)==expected,"公共预算迁移不吞旧四剑真实首击："+kind);
            check(npc.GetGlobalNPC<CavernSwordTarget>().BoneLeft==6&&Cuts().Length==1,"同一真实首击还能并列派发骨剑和屠刀支援："+kind);
        }
    }
    private static void DummyFirst(Action<bool,string> check)
    {
        foreach(bool flying in new[]{false,true})
        {
            var (player,soul,parent)=Setup(ItemID.BoneSword,false,flying);var dummy=Target(player);
            dummy.SetDefaults(NPCID.TargetDummy);dummy.whoAmI=20;dummy.active=true;dummy.realLife=-1;
            dummy.life=dummy.lifeMax=1000000;dummy.friendly=dummy.dontTakeDamage=dummy.immortal=false;
            dummy.width=80;dummy.height=120;dummy.HideStrikeDamage=true;dummy.Center=player.Center+new Vector2(120,0);
            bool recording=DamageBalanceCheck.Recording;int hits=DamageBalanceCheck.Hits,primaryHits=DamageBalanceCheck.PrimaryHits;
            long damage=DamageBalanceCheck.Damage,primaryDamage=DamageBalanceCheck.PrimaryDamage;
            try
            {
                DamageBalanceCheck.Recording=true;DamageBalanceCheck.Hits=0;DamageBalanceCheck.Damage=0;
                EarlySwordCheck.Hit(parent,dummy);
                check(DamageBalanceCheck.Hits>0&&DamageBalanceCheck.Damage>0,"实际引擎先命中可受伤假人，反例并非漏碰撞："+(flying?"飞刃":"实体剑"));
            }
            finally
            {
                DamageBalanceCheck.Recording=recording;DamageBalanceCheck.Hits=hits;DamageBalanceCheck.Damage=damage;
                DamageBalanceCheck.PrimaryHits=primaryHits;DamageBalanceCheck.PrimaryDamage=primaryDamage;
            }
            dummy.active=false;var actual=Target(player,21);int hp=actual.life;EarlySwordCheck.Hit(parent,actual);
            check(actual.life<hp&&actual.GetGlobalNPC<CavernSwordTarget>().BoneLeft==12,"先假人后真敌不吞同主攻首个合格触发："+(flying?"飞刃":"实体剑"));
        }
    }
    private static void BoneEcho(Action<bool,string> check)
    {
        foreach(bool server in new[]{false,true})
        {
            var (player,soul,parent)=Setup(ItemID.BoneSword);var blade=(SoulBlade)parent.ModProjectile;
            blade.TargetOffset=new Vector2(600,0);blade.Vertical=0;var npc=Target(player);npc.width=npc.height=12;
            bool found=false;int unit=-1;
            // 沿真实AI历史寻找远剑影，不移动父弹体去假造主剑中心邻近。
            for(int update=1;update<=70&&!found;update++)
            {
                blade.AI();if(update<24)continue;
                for(int echo=1;echo<=3;echo++)
                {
                    if(!blade.TryGetEchoPose(echo,out var center,out _,out _)||Vector2.Distance(parent.Center,center)<=180)continue;
                    npc.Center=center;unit=blade.ResolveHitUnit(npc.Hitbox);if(unit==echo){found=true;break;}
                }
            }
            check(found&&Vector2.Distance(parent.Center,npc.Center)>180,"实际轨迹产生本体180像素以外、独立命中的可见骨剑影");
            if(!found)continue;
            Main.netMode=server?NetmodeID.Server:NetmodeID.SinglePlayer;int hp=npc.life;
            parent.localNPCImmunity[npc.whoAmI]=0;Array.Clear(npc.immune);parent.Damage();
            check(npc.life<hp&&blade.HitUnit==unit,"远剑影通过真实Projectile.Damage形成正确命中单元");
            if(server)Receive(BonePacket(parent,npc));
            check(npc.GetGlobalNPC<CavernSwordTarget>().BoneLeft==12,"真实远剑影命中能够获得骨控："+(server?"服务器中继":"本机"));
        }
    }
}
