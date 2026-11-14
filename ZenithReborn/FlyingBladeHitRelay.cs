using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// action13只读旧固定帧；action15明确承载标记、报告序号和命中更新计数。
// 不携带客户端伤害；服务端核对来源/接触并独立计数，不能将上报核对称为接管原版玩家伤害。
public static class FlyingBladeHitRelay
{
    private const uint SequenceMarker=0x4852465A;
    public static void Report(Projectile projectile,NPC target)
    {
        if(projectile.ModProjectile is not FlyingBladeShot shot)return;
        if(Main.netMode==NetmodeID.MultiplayerClient)
        {
            if(projectile.owner!=Main.myPlayer)return;
            var packet=ModContent.GetInstance<ZenithReborn>().GetPacket();
            packet.Write((byte)15);packet.Write(projectile.identity);packet.Write((short)target.whoAmI);packet.Write(target.netID);
            packet.Write(SequenceMarker);packet.Write(shot.Combat.NextReportSequence());packet.Write(Main.GameUpdateCount);packet.Send();
        }
        else if(Main.netMode==NetmodeID.SinglePlayer)FlyingBladeMarks.Execute(projectile,target);
    }
    public static void Receive(BinaryReader reader,int who)=>ReceiveCore(reader,who,false);
    public static void ReceiveSequenced(BinaryReader reader,int who)=>ReceiveCore(reader,who,true);
    private static void ReceiveCore(BinaryReader reader,int who,bool sequenced)
    {
        // 网络reader来自共享消息缓冲区，Length不是本条消息长度；按action固定读取自己的字段。
        if(reader.BaseStream.CanSeek&&reader.BaseStream.Length-reader.BaseStream.Position<(sequenced?22:10))return;
        int identity=reader.ReadInt32();int index=reader.ReadInt16(),netId=reader.ReadInt32();
        int sequence=0;uint hitTick=0;
        if(sequenced)
        {
            if(reader.ReadUInt32()!=SequenceMarker)return;
            sequence=reader.ReadInt32();hitTick=reader.ReadUInt32();
        }
        if(Main.netMode!=NetmodeID.Server||who<0||who>=Main.maxPlayers||index<0||index>=Main.maxNPCs)return;
        NPC target=Main.npc[index];
        if(!target.active||target.life<=0||target.netID!=netId||!HardOrePlayer.ValidTarget(target))return;
        Projectile p=Main.projectile.FirstOrDefault(p=>p.active&&p.owner==who&&p.identity==identity&&p.ModProjectile is FlyingBladeShot);
        if(p?.ModProjectile is not FlyingBladeShot shot||p.damage<=0||shot.Retired||shot.Birth.ThinbladeDisabled)return;
        var source=p.GetGlobalProjectile<SoulSource>();
        if(source.SourceWeapon!=shot.HostType||!source.TryResolve(p,out var player,out var soul)||player.whoAmI!=who||!FlyingBladeFamily.Enabled(soul)||
            !FlyingBladeFamily.Pass(soul)&&!FlyingBladeFamily.IsMember(source.SourceWeapon))return;
        var contact=target.Hitbox;contact.Inflate(64,64);
        if(shot.Colliding(p.Hitbox,contact)!=true||shot.CanHitNPC(target)==false)return;
        bool markEligible=true;
        if(sequenced)
        {if(!shot.Combat.RecordSequencedHit(p,target,sequence,hitTick,out markEligible))return;}
        else if(!shot.Combat.RecordRemoteHit(p,target,Main.GameUpdateCount))return;
        if(markEligible)FlyingBladeMarks.Execute(p,target,sequenced);
    }
}
