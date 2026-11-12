using System.IO;
using Microsoft.Xna.Framework;

namespace ZenithReborn;

// 一把飞刃的瞬时命中事件。只同步表现，不产生伤害或改变飞行阶段。
// 序号去重、寿命拒绝迟到重播；无静态共享状态，不会在不同弹幕间串事件。
public sealed class FlyingBladeImpactState
{
    public const byte Life=12;
    public uint Serial { get; private set; }
    public byte Age { get; private set; }=Life;
    public Vector2 Position { get; private set; }
    public Vector2 Direction { get; private set; }=Vector2.UnitX;

    public void Advance(){if(Age<Life)Age++;}
    public void Publish(Vector2 position,Vector2 direction)
    {
        Serial++;if(Serial==0)Serial=1;
        Position=position;Direction=Normalize(direction);Age=0;
    }
    public void Write(BinaryWriter writer)
    {
        writer.Write(Serial);writer.Write(Age);writer.Write(Position.X);writer.Write(Position.Y);
        writer.Write(Direction.X);writer.Write(Direction.Y);
    }
    public bool Read(BinaryReader reader)
    {
        uint serial=reader.ReadUInt32();byte age=reader.ReadByte();
        Vector2 position=new(reader.ReadSingle(),reader.ReadSingle());
        Vector2 direction=new(reader.ReadSingle(),reader.ReadSingle());
        // 包内容始终精确读完，再判断是否是新事件。减法比较同时处理序号绕回。
        if(serial==0||unchecked((int)(serial-Serial))<=0||!Finite(position)||!Finite(direction))return false;
        Serial=serial;Age=Math.Min(age,Life);Position=position;Direction=Normalize(direction);
        return Age<Life;
    }
    private static bool Finite(Vector2 value)=>float.IsFinite(value.X)&&float.IsFinite(value.Y)&&
        MathF.Abs(value.X)<16777216f&&MathF.Abs(value.Y)<16777216f;
    private static Vector2 Normalize(Vector2 value)
    {
        float length=value.LengthSquared();
        return float.IsFinite(length)&&length>.0001f?value/MathF.Sqrt(length):Vector2.UnitX;
    }
}
