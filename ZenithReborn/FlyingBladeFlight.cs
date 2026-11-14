using System.IO;
using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 直线旅程与物理尺寸的出生快照；共享射程只约束选点，不把无上限哨兵当旅行长度。
public readonly record struct FlyingBladeFlight(float Distance,float Scale)
{
    private const uint ExtensionMarker=0x4246525A;
    public const float InputLimit=1_000_000f;
    public static FlyingBladeFlight Default=>new(FlyingBladeShot.MaxRange,1);
    private static float Reach(SoulItem soul,Player player)
    {
        float value=soul.Reach(player);
        return float.IsFinite(value)?Math.Clamp(value,50,InputLimit):FlyingBladeShot.MaxRange;
    }
    public static Vector2 SelectAim(SoulItem soul,Player player,Vector2 aim)
    {
        if(!float.IsFinite(aim.X)||!float.IsFinite(aim.Y)||!float.IsFinite(aim.LengthSquared()))aim=Vector2.Zero;
        float reach=Reach(soul,player);
        if(aim.LengthSquared()>reach*reach)aim=aim.SafeNormalize(Vector2.UnitX*player.direction)*reach;
        if(aim.LengthSquared()<2500)aim=Vector2.UnitX*player.direction*50;
        return aim;
    }
    public static FlyingBladeFlight Capture(SoulItem soul,Player player,Item host,Vector2 selectedAim)
    {
        float distance=Math.Clamp(Math.Max(FlyingBladeShot.MaxRange,selectedAim.Length()),50,Reach(soul,player));
        float scale=host.scale*(1+player.GetModPlayer<EnvironmentPlayer>().Stat("Size"));
        return new(distance,float.IsFinite(scale)&&scale>0?Math.Clamp(scale,.25f,8f):1);
    }
    public int Lifetime=>Math.Max(600,(int)Math.Ceiling(Distance/FlyingBladeShot.LaunchSpeed)*2+
        FlyingBladeShot.RotationFrames+FlyingBladeShot.LaunchEaseFrames+120);
    public void Write(BinaryWriter writer){writer.Write(Distance);writer.Write(Scale);}
    public static FlyingBladeFlight Read(BinaryReader reader)
    {
        float distance=reader.ReadSingle(),scale=reader.ReadSingle();
        return new(float.IsFinite(distance)?Math.Clamp(distance,50,InputLimit):FlyingBladeShot.MaxRange,
            float.IsFinite(scale)&&scale>0?Math.Clamp(scale,.25f,8f):1);
    }
    // 保留141的完整Birth前缀；扩展有标记和版本，旧尾或后续其他模块字段不被误吞。
    public void WriteExtension(BinaryWriter writer,int retireAge,int timeLeft)
    {writer.Write(ExtensionMarker);writer.Write((byte)1);Write(writer);writer.Write((byte)retireAge);writer.Write(timeLeft);}
    public static bool TryReadExtension(BinaryReader reader,out FlyingBladeFlight flight,out int retireAge,out int timeLeft)
    {
        flight=Default;retireAge=0;timeLeft=600;var stream=reader.BaseStream;
        if(!stream.CanSeek)return false;
        // 少于完整标记时无法区分半个扩展与其他模块短字段，按旧尾保留原位置。
        if(stream.Length-stream.Position<4)return false;
        long position=stream.Position;
        if(reader.ReadUInt32()!=ExtensionMarker){stream.Position=position;return false;}
        // 标记已出现但结构残缺或版本未知时停伤结束，不把残缺扩展当作一把正常飞刃。
        if(stream.Length-stream.Position<14)
        {stream.Position=stream.Length;retireAge=8;timeLeft=0;return true;}
        byte version=reader.ReadByte();
        if(version!=1){stream.Position+=13;retireAge=8;timeLeft=0;return true;}
        flight=Read(reader);retireAge=Math.Clamp((int)reader.ReadByte(),0,8);timeLeft=reader.ReadInt32();return true;
    }
}
