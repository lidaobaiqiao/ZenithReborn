using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 只验证飞刃额外状态协议：真实Hand出生作为正例来源，旧前缀与可选扩展分别消费。
internal static class FlyingContractProtocolCheck
{
    private const int ExtensionBytes=18;
    private const uint Marker=0x4246525A;
    private static byte[] Packet(FlyingBladeShot shot)
    {using var data=new MemoryStream();shot.SendExtraAI(new BinaryWriter(data));return data.ToArray();}
    private static Projectile Fresh(Projectile source)
    {
        var copy=new Projectile();copy.SetDefaults(source.type);copy.active=true;copy.owner=source.owner;copy.damage=source.damage;
        copy.position=source.position;copy.velocity=source.velocity;for(int i=0;i<3;i++)copy.ai[i]=source.ai[i];return copy;
    }
    private static (bool Safe,long Consumed,byte[] Remaining,string Error) Read(Projectile p,byte[] bytes)
    {
        using var data=new MemoryStream(bytes);
        try
        {
            ((FlyingBladeShot)p.ModProjectile).ReceiveExtraAI(new BinaryReader(data));long position=data.Position;
            return(true,position,bytes.Skip((int)position).ToArray(),"");
        }
        catch(Exception ex){return(false,data.Position,[],ex.GetType().Name);}
    }
    private static long BirthPosition(BinaryReader reader)
    {
        // 固定141前缀：阶段/旋转计时/行程/缓入/角度/Impact/魂身份；Birth紧随其后。
        reader.ReadByte();reader.ReadInt32();reader.ReadSingle();reader.ReadInt32();reader.ReadSingle();
        new FlyingBladeImpactState().Read(reader);reader.ReadString();return reader.BaseStream.Position;
    }
    private static byte[] WithFlight(byte[] source,float distance,float scale)
    {
        var bytes=(byte[])source.Clone();using var data=new MemoryStream(bytes);data.Position=bytes.Length-ExtensionBytes+5;
        var writer=new BinaryWriter(data);writer.Write(distance);writer.Write(scale);return bytes;
    }
    private static bool Stopped(Projectile p)=>((FlyingBladeShot)p.ModProjectile).Retired&&
        p.ModProjectile.CanDamage()==false&&!p.friendly&&p.damage==0;
    internal static void Run(Action<bool,string> check)
    {
        var oldOwner=Main.player[0];var oldRand=Main.rand;var oldView=Main.GameViewMatrix;var oldScreen=Main.screenPosition;
        int oldMode=Main.netMode,oldMy=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY;
        try
        {
            var (player,soul)=EarlySwordCheck.Setup(ItemID.BluePhaseblade);soul.Hosts[0].scale=1.75f;
            soul.Seals&=~(SoulCurses.Brain|SoulCurses.Cultist);
            var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=1;hand.AimOverride=player.Center+new Vector2(5000,0);
            if(!hand.Launch(soul))throw new Exception("协议正例真实Hand.Launch失败");
            var source=Main.projectile.First(p=>p.active&&p.ModProjectile is FlyingBladeShot);var shot=(FlyingBladeShot)source.ModProjectile;
            source.timeLeft=shot.Flight.Lifetime-17;
            byte[] full=Packet(shot),legacy=full.Take(full.Length-ExtensionBytes).ToArray();
            check(shot.Flight.Distance==5000&&shot.Flight.Scale==1.75f&&shot.Birth.Offset!=Vector2.Zero,"真实Hand生成非默认行程/尺寸和非零Birth协议正例");

            using(var old=new MemoryStream(legacy))
            {
                var reader=new BinaryReader(old);long birthAt=BirthPosition(reader);var birth=FlyingBladeBirth.Read(reader);
                check(birthAt>0&&old.Position==old.Length&&birth==shot.Birth,"独立141读取顺序精确消费旧前缀，Birth没有被扩展插入打乱");
            }
            using(var ext=new MemoryStream(full))
            {
                ext.Position=legacy.Length;var reader=new BinaryReader(ext);
                check(reader.ReadUInt32()==Marker&&reader.ReadByte()==1&&ext.Length-ext.Position==13,"扩展尾为标记/版本及13字节数据，总长18");
            }
            var oldCopy=Fresh(source);var oldResult=Read(oldCopy,legacy);var oldShot=(FlyingBladeShot)oldCopy.ModProjectile;
            check(oldResult.Safe&&oldResult.Consumed==legacy.Length&&!oldShot.Retired&&oldShot.Birth==shot.Birth,"完整合法旧帧无扩展也正常读完并保留Birth");
            check(oldShot.Flight==FlyingBladeFlight.Default&&oldCopy.scale==1&&oldCopy.timeLeft==600,"旧帧使用600行程与1倍尺寸的旧默认");

            var current=Fresh(source);var result=Read(current,full);var received=(FlyingBladeShot)current.ModProjectile;
            check(result.Safe&&result.Consumed==full.Length&&received.Birth==shot.Birth&&received.Flight==shot.Flight,"新帧Birth/Profile精确往返并消费完整扩展");
            check(current.timeLeft==source.timeLeft&&current.scale==source.scale&&Packet(received).SequenceEqual(full),"剩余寿命、尺度及完整新包精确往返");
            // 用旧字段定位Birth做固定输入，绝不把整个新包最后一字节当作薄刃。
            var disabled=(byte[])full.Clone();using(var data=new MemoryStream(disabled))
            {var reader=new BinaryReader(data);long position=BirthPosition(reader);data.Position=position;new FlyingBladeBirth(shot.Birth.Offset,true).Write(new BinaryWriter(data));}
            var disabledCopy=Fresh(source);var disabledResult=Read(disabledCopy,disabled);
            check(disabledResult.Safe&&disabledResult.Consumed==disabled.Length&&((FlyingBladeShot)disabledCopy.ModProjectile).Birth.ThinbladeDisabled&&((FlyingBladeShot)disabledCopy.ModProjectile).Flight==shot.Flight,"Birth固定输入修改不覆盖其后的Profile或寿命");

            foreach(byte[] tail in new[]{new byte[]{0xA1},new byte[]{0x5A},new byte[]{0x5A,0x52},new byte[]{0x5A,0x52,0x46},new byte[]{0x5A,0x01},new byte[]{0x5A,0x52,0x46,0x99},new byte[]{1,2,3,4,5,6}})
            {
                var p=Fresh(source);var read=Read(p,legacy.Concat(tail).ToArray());
                check(read.Safe&&read.Consumed==legacy.Length&&read.Remaining.SequenceEqual(tail)&&!((FlyingBladeShot)p.ModProjectile).Retired,"旧包后的非匹配字段逐字节保留，不误吞其他模块数据");
            }
            byte[] unrelated=[0xB1,0xB2,0xB3];var appended=Fresh(source);var appendedResult=Read(appended,full.Concat(unrelated).ToArray());
            check(appendedResult.Safe&&appendedResult.Consumed==full.Length&&appendedResult.Remaining.SequenceEqual(unrelated),"完整新扩展也不吞其后的无关字段");

            for(int length=0;length<full.Length;length++)
            {
                var p=Fresh(source);var read=Read(p,full.Take(length).ToArray());
                if(length==legacy.Length)
                    check(read.Safe&&read.Consumed==length&&!((FlyingBladeShot)p.ModProjectile).Retired,"裁剪恰好落在合法完整旧帧边界时保持可用");
                else if(length>legacy.Length&&length<legacy.Length+4)
                    check(read.Safe&&read.Consumed==legacy.Length&&read.Remaining.SequenceEqual(full.Skip(legacy.Length).Take(length-legacy.Length))&&
                        !((FlyingBladeShot)p.ModProjectile).Retired&&((FlyingBladeShot)p.ModProjectile).Flight==FlyingBladeFlight.Default,
                        "不足完整uint的标记前缀不能认领，保留短尾与旧默认："+(length-legacy.Length));
                else check(read.Safe&&read.Consumed==length&&Stopped(p),"旧前缀内部或完整标记后的截断不抛异常且停伤："+length+"/"+full.Length+" "+read.Error);
            }
            foreach(byte version in new byte[]{0,2,255})
            {
                var bytes=(byte[])full.Clone();bytes[legacy.Length+4]=version;var p=Fresh(source);var read=Read(p,bytes.Concat(unrelated).ToArray());
                check(read.Safe&&read.Consumed==full.Length&&read.Remaining.SequenceEqual(unrelated)&&Stopped(p),"未知扩展版本仅消费自身18字节并停伤："+version);
            }
            foreach(var (distance,scale,expectedDistance,expectedScale) in new[]{
                (float.NaN,1f,600f,1f),(float.PositiveInfinity,1f,600f,1f),(float.NegativeInfinity,1f,600f,1f),
                (-1f,1f,50f,1f),(float.MaxValue,1f,1_000_000f,1f),
                (5000f,float.NaN,5000f,1f),(5000f,float.PositiveInfinity,5000f,1f),(5000f,float.NegativeInfinity,5000f,1f),
                (5000f,0f,5000f,1f),(5000f,-1f,5000f,1f),(5000f,.01f,5000f,.25f),(5000f,float.MaxValue,5000f,8f)})
            {
                var p=Fresh(source);var read=Read(p,WithFlight(full,distance,scale));var value=((FlyingBladeShot)p.ModProjectile).Flight;
                check(read.Safe&&read.Consumed==full.Length&&value.Distance==expectedDistance&&value.Scale==expectedScale&&p.scale==expectedScale&&p.timeLeft<=value.Lifetime,"非有限或越界行程/尺寸通过真实Shot接收口收敛");
            }
            received.Retire();for(int i=0;i<3;i++)received.AI();float opacity=current.Opacity;
            var cancelledLegacy=Read(current,legacy);
            check(cancelledLegacy.Safe&&cancelledLegacy.Consumed==legacy.Length&&Stopped(current)&&current.Opacity<=opacity,"取消后收到旧141活跃帧不能复活或回退淡出年龄");
            var cancelledCurrent=Read(current,full);
            check(cancelledCurrent.Safe&&Stopped(current)&&current.Opacity<=opacity,"取消后收到新活跃帧同样不能复活");
            check(shot.CanHitNPC(null)!=false,"合法飞刃CanHitNPC(null)不因新增命中账本抛异常");
        }
        finally
        {
            foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;Main.player[0]=oldOwner;
            Main.rand=oldRand;Main.GameViewMatrix=oldView;Main.screenPosition=oldScreen;Main.netMode=oldMode;Main.myPlayer=oldMy;Main.mouseX=oldX;Main.mouseY=oldY;
        }
    }
}
