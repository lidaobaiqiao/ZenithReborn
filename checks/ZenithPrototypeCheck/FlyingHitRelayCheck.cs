using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 内存协议候选：真实Hand提供弹体身份，Receive负责服务器报告账本；不是实际网络传输证明。
internal static class FlyingHitRelayCheck
{
    private static FieldInfo clock;
    private static ulong start;
    private static void At(ulong offset)=>clock.SetValue(null,Convert.ChangeType(start+offset,clock.FieldType));
    private static (Player Player,SoulItem Soul,Projectile P,NPC N) Setup(bool sigil=false,int blunt=0)
    {
        int[] types=sigil?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade]:[ItemID.BluePhaseblade];
        var (player,soul)=EarlySwordCheck.Setup(types);
        soul.Seals=(SoulCurses.All&~(SoulCurses.Flesh|SoulCurses.Queen|SoulCurses.Empress))|blunt;
        var p=EarlySwordCheck.Flying(player,soul,ItemID.BluePhaseblade);var npc=Target(player);p.Center=npc.Center;
        Main.netMode=NetmodeID.Server;Main.myPlayer=255;At(0);return(player,soul,p,npc);
    }
    private static NPC Target(Player player,int slot=20)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.active=true;npc.whoAmI=slot;npc.life=npc.lifeMax=1000000;
        npc.defense=0;npc.knockBackResist=0;npc.HideStrikeDamage=true;npc.width=80;npc.height=120;
        npc.Center=player.Center+new Vector2(120,0);Main.npc[slot]=npc;
        npc.GetGlobalNPC<HardOreTarget>().OnSpawn(npc,new EntitySource_Misc("上报目标新出生"));return npc;
    }
    private static byte[] Frame(Projectile p,NPC npc,int? identity=null,int? netId=null)
    {
        using var data=new MemoryStream();var writer=new BinaryWriter(data);writer.Write(identity??p.identity);
        writer.Write((short)npc.whoAmI);writer.Write(netId??npc.netID);return data.ToArray();
    }
    private static bool Receive(byte[] frame,int who=0,bool legacy=false)
    {
        using var data=new MemoryStream(frame);var reader=new BinaryReader(data);
        if(legacy)FlyingBladeMarks.Receive(reader,who);
        else if(frame.Length>10)FlyingBladeHitRelay.ReceiveSequenced(reader,who);
        else FlyingBladeHitRelay.Receive(reader,who);
        return data.Position==data.Length;
    }
    private static byte[] ShotPacket(Projectile p)
    {using var data=new MemoryStream();((FlyingBladeShot)p.ModProjectile).SendExtraAI(new BinaryWriter(data));return data.ToArray();}
    private static void ReadShot(Projectile p,byte[] bytes)
    {using var data=new MemoryStream(bytes);((FlyingBladeShot)p.ModProjectile).ReceiveExtraAI(new BinaryReader(data));}
    private static int Hits(Projectile p,NPC n)=>((FlyingBladeShot)p.ModProjectile).Combat.Hits(n);
    private static int Layers(NPC n,SoulItem soul)=>WoodCombat.Root(n).GetGlobalNPC<FlyingBladeMarks>().Ledger.Layers(0,soul.SoulId,Main.GameUpdateCount);
    internal static void Run(Action<bool,string> check)
    {
        clock=typeof(Main).GetField("_gameUpdateCount",BindingFlags.NonPublic|BindingFlags.Static)??throw new Exception("未找到Main._gameUpdateCount，不能假造8帧边界验证");
        object oldClock=clock.GetValue(null);start=Convert.ToUInt64(oldClock)+1000;
        var oldOwner=Main.player[0];var oldRand=Main.rand;var oldView=Main.GameViewMatrix;var oldScreen=Main.screenPosition;
        int oldMode=Main.netMode,oldMy=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY;
        try
        {
            Counts(check);Boundary(check);Rejected(check);Roots(check);MarksAndAlias(check);
            SequencedCounts(check);JitterAndSequence(check);SequencedRejected(check);PartsAndWrap(check);
            MixedProtocols(check);MarkServerClock(check);RetireSync(check);
        }
        finally
        {
            clock.SetValue(null,oldClock);clock=null;foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;
            Main.player[0]=oldOwner;Main.rand=oldRand;Main.GameViewMatrix=oldView;Main.screenPosition=oldScreen;
            Main.netMode=oldMode;Main.myPlayer=oldMy;Main.mouseX=oldX;Main.mouseY=oldY;
        }
    }
    private static void Counts(Action<bool,string> check)
    {
        foreach(var (name,blunt,count) in new[]{("诅咒3次",0,3),("削弱5次",SoulCurses.Flesh,5),("解除超过5次",SoulCurses.Flesh|SoulCurses.Queen,9)})
        {
            var (player,soul,p,npc)=Setup(blunt:blunt);int hp=npc.life;p.Damage();
            check(npc.life==hp&&Hits(p,npc)==0,"服务器myPlayer255的Damage不替owner0代打，也不冒充报告计数："+name);
            bool exact=true;for(int i=0;i<count;i++){At((ulong)i*8);exact&=Receive(Frame(p,npc))&&Hits(p,npc)==i+1;}
            check(exact&&npc.life==hp,"真实Receive入口按合法报告逐次记账，不接管原版伤害包："+name);
            At((ulong)count*8);Receive(Frame(p,npc));
            check(Hits(p,npc)==(count==9?10:count),"断锋3/5上限和解除后不限由服务器报告账本执行："+name);
            check(Layers(npc,soul)==0&&((FlyingBladeShot)p.ModProjectile).MarkTier==0,"FP1报告仍计数但不偷开印记："+name);
        }
    }
    private static void Boundary(Action<bool,string> check)
    {
        var (player,soul,p,npc)=Setup(blunt:SoulCurses.Flesh|SoulCurses.Queen);byte[] frame=Frame(p,npc);
        Receive(frame);Receive(frame);check(Hits(p,npc)==1,"同帧重放只计一次");
        At(7);Receive(frame);check(Hits(p,npc)==1,"7帧边界拒绝同根重放");
        At(8);Receive(frame);check(Hits(p,npc)==2,"恰好8帧允许第二次报告");
        At(7);Receive(frame);check(Hits(p,npc)==2,"倒退时钟不会绕过已记录的报告时间");
        At(15);Receive(frame);check(Hits(p,npc)==2,"第二次报告之后仍独立执行8帧门");
        At(16);Receive(frame);check(Hits(p,npc)==3,"第二个8帧边界可再次记账");
    }
    private static void Rejected(Action<bool,string> check)
    {
        foreach(string invalid in new[]{"who","identity","源魂","来源武器","外观来源不符","slot","ordinal","无FP","targetnetID","死亡","远距","薄刃","Retired"})
        {
            var (player,soul,p,npc)=Setup();var shot=(FlyingBladeShot)p.ModProjectile;var source=p.GetGlobalProjectile<SoulSource>();
            string id=source.SoulId;int weapon=source.SourceWeapon,slot=source.HostSlot,ordinal=source.PrimaryOrdinal;
            Item host=soul.Hosts[0];Vector2 center=p.Center;int hp=npc.life;byte[] live=ShotPacket(p),frame=Frame(p,npc);int who=0;
            switch(invalid)
            {
                case "who":who=1;break;
                case "identity":frame=Frame(p,npc,identity:p.identity+10000);break;
                case "源魂":source.SoulId=Guid.NewGuid().ToString("N");break;
                case "来源武器":source.SourceWeapon=ItemID.IronBroadsword;break;
                case "外观来源不符":p.ai[0]=ItemID.WoodenSword;break;
                case "slot":source.HostSlot=9;break;
                case "ordinal":source.PrimaryOrdinal=9;break;
                case "无FP":soul.Hosts[0]=new Item(ItemID.WoodenSword);source.SourceWeapon=ItemID.WoodenSword;p.ai[0]=ItemID.WoodenSword;soul.RefreshStats();break;
                case "targetnetID":frame=Frame(p,npc,netId:npc.netID+1);break;
                case "死亡":npc.life=0;break;
                case "远距":p.Center+=new Vector2(1000,0);break;
                case "薄刃":ReadShot(p,FlyingBirthCheck.ReplaceBirth(live,new FlyingBladeBirth(shot.Birth.Offset,true)));break;
                case "Retired":int damage=p.damage;shot.Retire();p.damage=damage;p.friendly=true;break;
            }
            if(invalid=="无FP")check(source.TryResolve(p,out _,out _)&&!FlyingBladeFamily.Enabled(soul),"无FP反例仍有合法主槽来源，单独验证族授权门");
            check(Receive(frame,who)&&Hits(p,npc)==0,"独立新场景拒绝非法报告且未消费次数："+invalid);
            if(invalid=="Retired")
            {
                ReadShot(p,live);Receive(Frame(p,npc));check(shot.Retired&&Hits(p,npc)==0,"退休不可逆，旧活跃包不能被用作伪造修复正例");
                Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;var existing=Main.projectile.Where(q=>q.active).ToHashSet();
                var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=1;hand.AimOverride=player.Center+new Vector2(300,0);
                if(!hand.Launch(soul))throw new Exception("退休拒绝后真实新主攻无法出生");
                var fresh=Main.projectile.First(q=>q.active&&q.ModProjectile is FlyingBladeShot&&!existing.Contains(q));fresh.Center=npc.Center;
                Main.netMode=NetmodeID.Server;Main.myPlayer=255;Receive(Frame(fresh,npc));check(Hits(fresh,npc)==1,"不可逆退休反例之后，真实新主攻仍能合法报告");continue;
            }
            source.SoulId=id;source.SourceWeapon=weapon;source.HostSlot=slot;source.PrimaryOrdinal=ordinal;soul.Hosts[0]=host;soul.RefreshStats();
            p.ai[0]=weapon;p.Center=center;npc.life=hp;ReadShot(p,live);
            check(Receive(Frame(p,npc))&&Hits(p,npc)==1,"修复原同体后同帧合法报告可收，拒绝未吞8帧门或次数："+invalid);
        }
    }
    private static void Roots(Action<bool,string> check)
    {
        var (player,soul,p,first)=Setup();Receive(Frame(p,first));
        var second=Target(player,21);Receive(Frame(p,second));
        check(Hits(p,first)==1&&Hits(p,second)==1,"同帧不同根的计数与重放门相互独立");
        long oldId=first.GetGlobalNPC<HardOreTarget>().Id;int oldNetId=first.netID;var replacement=Target(player);
        check(replacement.netID==oldNetId&&replacement.GetGlobalNPC<HardOreTarget>().Id!=oldId&&Hits(p,replacement)==0,"同槽同类型新出生代有独立账本");
        Receive(Frame(p,replacement));check(Hits(p,replacement)==1&&Hits(p,first)==1,"新代同帧可接收首次报告，不继承前代8帧门");
        var worm=Setup();Receive(Frame(worm.P,worm.N));
        var part=Target(worm.Player,21);part.realLife=worm.N.whoAmI;Receive(Frame(worm.P,part));
        check(Hits(worm.P,worm.N)==2,"同帧不同蠕虫段各自报告可收，但共享同一根次数账本");
        Receive(Frame(worm.P,part));check(Hits(worm.P,worm.N)==2,"同段重放仍被8帧门拦截");
        // 旧action13没有目标出生token；这里证明新代独立，不声称可辨认所有跨代迟到旧帧。
    }
    private static void MarksAndAlias(Action<bool,string> check)
    {
        var (player,soul,p,npc)=Setup(sigil:true,blunt:SoulCurses.Flesh|SoulCurses.Queen);byte[] frame=Frame(p,npc);
        Receive(frame);check(Hits(p,npc)==1&&Layers(npc,soul)==1,"Sigil有效阶报告在记账后施加一层印记");
        Receive(frame,legacy:true);check(Hits(p,npc)==1&&Layers(npc,soul)==1,"旧Receive别名也服从同帧去重，不重复加层");
        At(8);check(Receive(frame,legacy:true)&&Hits(p,npc)==2&&Layers(npc,soul)==2,"旧Receive别名在8帧后与新入口一致计数和叠印");
        At(16);check(Receive(frame)&&Hits(p,npc)==3&&Layers(npc,soul)==3,"新入口和旧别名共享同一账本及印记状态");
    }
    private static byte[] Sequenced(Projectile p,NPC npc,int sequence,uint ownerTick,uint marker=0x4852465A)
    {
        using var data=new MemoryStream();var writer=new BinaryWriter(data);writer.Write(Frame(p,npc));
        writer.Write(marker);writer.Write(sequence);writer.Write(ownerTick);return data.ToArray();
    }
    private static void SequencedCounts(Action<bool,string> check)
    {
        foreach(var (blunt,limit) in new[]{(0,3),(SoulCurses.Flesh,5),(SoulCurses.Flesh|SoulCurses.Queen,9)})
        {
            var s=Setup(blunt:blunt);bool counted=true;
            for(int i=1;i<=limit;i++)counted&=Receive(Sequenced(s.P,s.N,i,(uint)(100+(i-1)*8)))&&Hits(s.P,s.N)==i;
            check(counted,"同arrival批量ownerTick每次+8的新帧仍逐次计数："+limit);
            Receive(Sequenced(s.P,s.N,limit+1,(uint)(100+limit*8)));
            check(Hits(s.P,s.N)==(limit==9?10:limit)&&Layers(s.N,s.Soul)==0,"新帧继续执行3/5上限，解除超过5次，FP1不叠印");
        }
    }
    private static void JitterAndSequence(Action<bool,string> check)
    {
        var s=Setup(sigil:true,blunt:SoulCurses.Flesh|SoulCurses.Queen);
        Receive(Sequenced(s.P,s.N,1,100));At(7);Receive(Sequenced(s.P,s.N,2,108));
        check(Hits(s.P,s.N)==2&&Layers(s.N,s.Soul)==2,"arrival仅隔7但owner隔8的真实Receive不丢次数或印记");
        Receive(Sequenced(s.P,s.N,3,116));Receive(Sequenced(s.P,s.N,4,124));
        check(Hits(s.P,s.N)==4&&Layers(s.N,s.Soul)==4,"压缩到同arrival的连续根命中仍按owner8帧累计印记");
        Receive(Sequenced(s.P,s.N,4,132));Receive(Sequenced(s.P,s.N,2,132));
        check(Hits(s.P,s.N)==4&&Layers(s.N,s.Soul)==4,"重复或倒序seq不能通过新的ownerTick重放");
    }
    private static void SequencedRejected(Action<bool,string> check)
    {
        foreach(string invalid in new[]{"7帧","倒退","跨段倒退","跨根倒退","超过间隔寿命","重复seq","倒序seq","零seq","负seq"})
        {
            var s=Setup(blunt:SoulCurses.Flesh|SoulCurses.Queen);int first=invalid=="倒序seq"?3:1;
            Receive(Sequenced(s.P,s.N,first,100));NPC target=s.N;int badSequence=first+1;uint tick=108;
            switch(invalid)
            {
                case "7帧":tick=107;break;
                case "倒退":tick=99;break;
                case "跨段倒退":target=Target(s.Player,21);target.realLife=20;tick=99;break;
                case "跨根倒退":target=Target(s.Player,21);tick=99;break;
                case "超过间隔寿命":tick=100+(uint)((FlyingBladeShot)s.P.ModProjectile).Flight.Lifetime+1;break;
                case "重复seq":badSequence=first;break;
                case "倒序seq":badSequence=2;break;
                case "零seq":badSequence=0;break;
                case "负seq":badSequence=-1;break;
            }
            Receive(Sequenced(s.P,target,badSequence,tick));
            check(Hits(s.P,s.N)==1&&(target==s.N||target.realLife==20||Hits(s.P,target)==0),"新帧拒绝非法时钟/序号且不推进账本："+invalid);
            Receive(Sequenced(s.P,target,first+1,108));
            check(target.realLife==20?Hits(s.P,s.N)==2:target==s.N?Hits(s.P,s.N)==2:Hits(s.P,target)==1,"相同seq修为合法后原同体仍能收，拒绝未吞预算："+invalid);
        }
        for(int extra=1;extra<=12;extra++)
        {
            var s=Setup();byte[] full=Sequenced(s.P,s.N,1,100);int prefix=Frame(s.P,s.N).Length;
            byte[] bad=extra<12?full.Take(prefix+extra).ToArray():Sequenced(s.P,s.N,1,100,0x4852465B);
            Receive(bad);check(Hits(s.P,s.N)==0,"未知标记/截短拒绝而不吞预算："+extra);
            check(Receive(full)&&Hits(s.P,s.N)==1,"修复完整12字节扩展后首个seq仍合法："+extra);
        }
        foreach(bool sequenced in new[]{false,true})
        {
            var s=Setup();byte[] own=sequenced?Sequenced(s.P,s.N,1,100):Frame(s.P,s.N);
            using var buffer=new MemoryStream();buffer.Write(new byte[37]);buffer.Write(own);buffer.Write(new byte[4096]);buffer.Position=37;
            var reader=new BinaryReader(buffer);
            if(sequenced)FlyingBladeHitRelay.ReceiveSequenced(reader,0);else FlyingBladeHitRelay.Receive(reader,0);
            check(Hits(s.P,s.N)==1&&buffer.Position==37+own.Length,"共享大缓冲区按独立消息格式仅消费本条字段，后续数据保持未读："+sequenced);
        }
        {
            var s=Setup(blunt:SoulCurses.Flesh|SoulCurses.Queen);uint life=(uint)((FlyingBladeShot)s.P.ModProjectile).Flight.Lifetime;
            Receive(Sequenced(s.P,s.N,1,100));Receive(Sequenced(s.P,s.N,2,100+life));
            check(Hits(s.P,s.N)==2,"ownerTick累计跨度恰好Lifetime边界仍可接收");
            Receive(Sequenced(s.P,s.N,3,108+life));check(Hits(s.P,s.N)==2,"每步间隔合法但累计超过首次报告Lifetime仍被拒绝");
            var part=Target(s.Player,21);part.realLife=20;Receive(Sequenced(s.P,part,3,100+life));
            check(Hits(s.P,s.N)==3,"累计越界拒绝没有吞seq，边界同tick另一段仍可合法记账");
        }
    }
    private static void PartsAndWrap(Action<bool,string> check)
    {
        var s=Setup(sigil:true,blunt:SoulCurses.Flesh|SoulCurses.Queen);var part=Target(s.Player,21);part.realLife=20;
        Receive(Sequenced(s.P,s.N,1,100));Receive(Sequenced(s.P,part,2,100));
        check(Hits(s.P,s.N)==2&&Layers(s.N,s.Soul)==1,"同root不同part同tick各记次数，根印记仍只加一层");
        Receive(Sequenced(s.P,part,3,100));check(Hits(s.P,s.N)==2&&Layers(s.N,s.Soul)==1,"增加seq不能绕过同part的owner8帧门");
        Receive(Sequenced(s.P,part,3,108));check(Hits(s.P,s.N)==3&&Layers(s.N,s.Soul)==2,"跨段下一owner8帧可正常贡献根印记");
        s=Setup(sigil:true,blunt:SoulCurses.Flesh|SoulCurses.Queen);
        Receive(Sequenced(s.P,s.N,1,uint.MaxValue-3));Receive(Sequenced(s.P,s.N,2,4));
        check(Hits(s.P,s.N)==2&&Layers(s.N,s.Soul)==2,"uint自然回绕仍识别真实8帧间隔及累计跨度");
    }
    private static void MixedProtocols(Action<bool,string> check)
    {
        foreach(bool newFirst in new[]{false,true})
        {
            var s=Setup(sigil:true,blunt:SoulCurses.Flesh|SoulCurses.Queen);
            Receive(newFirst?Sequenced(s.P,s.N,1,100):Frame(s.P,s.N));
            Receive(newFirst?Frame(s.P,s.N):Sequenced(s.P,s.N,1,100));
            check(Hits(s.P,s.N)==1&&Layers(s.N,s.Soul)==1,"首个成功帧锁定协议，混用不能双记次数或印记："+newFirst);
            if(newFirst)Receive(Sequenced(s.P,s.N,2,108));else{At(8);Receive(Frame(s.P,s.N));}
            check(Hits(s.P,s.N)==2&&Layers(s.N,s.Soul)==2,"混帧拒绝后下一合法同模式报告仍可接收："+newFirst);
        }
    }
    private static void MarkServerClock(Action<bool,string> check)
    {
        var s=Setup(sigil:true,blunt:SoulCurses.Flesh|SoulCurses.Queen);
        for(int i=1;i<=5;i++)Receive(Sequenced(s.P,s.N,i,(uint)(100+(i-1)*8)));
        check(Hits(s.P,s.N)==5&&Layers(s.N,s.Soul)==0,"压缩arrival的第五个owner合法印记仍触发一次爆发");
        Receive(Sequenced(s.P,s.N,6,140));check(Hits(s.P,s.N)==6&&Layers(s.N,s.Soul)==0,"owner时间前进不会绕过服务器30帧爆发冷却");
        At(29);Receive(Sequenced(s.P,s.N,7,148));check(Hits(s.P,s.N)==7&&Layers(s.N,s.Soul)==0,"服务器爆发冷却29帧仍不叠印");
        At(30);Receive(Sequenced(s.P,s.N,8,156));check(Hits(s.P,s.N)==8&&Layers(s.N,s.Soul)==1,"服务器爆发冷却30帧边界恢复叠印");
        At(210);Receive(Sequenced(s.P,s.N,9,164));check(Hits(s.P,s.N)==9&&Layers(s.N,s.Soul)==1,"印记expiry沿服务器时间过期，新帧不会拿owner时钟延长旧层");
    }
    private static void RetireSync(Action<bool,string> check)
    {
        foreach(bool owner in new[]{true,false})
        {
            var s=Setup();Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=owner?0:1;var shot=(FlyingBladeShot)s.P.ModProjectile;
            shot.Retire();s.P.netUpdate=false;shot.AI();
            check(s.P.netUpdate==owner,"模拟引擎清netUpdate后首个退场AI仅由拥有端重提同步");
            s.P.netUpdate=false;shot.AI();check(!s.P.netUpdate,"第二个退场AI不持续重发，非拥有端也不发包");
        }
    }
}
