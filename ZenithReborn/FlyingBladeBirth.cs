using System.IO;
using Microsoft.Xna.Framework;

namespace ZenithReborn;

// 每把飞刃的出生快照：只保存固定偏移与残缺结果，不接管运动、命中预算或专属释放时机。
public readonly record struct FlyingBladeBirth(Vector2 Offset,bool ThinbladeDisabled)
{
    // 与实体剑一致：先取偏锋二维偏移，再判薄刃有效性；唯一随机入口仍是原来的两个模块。
    public static FlyingBladeBirth Capture(SoulItem soul)=>
        new(SoulDeviation.NextOffset(soul),!SoulThinblade.Roll(soul));

    public void Write(BinaryWriter writer)
    {writer.Write(Offset.X);writer.Write(Offset.Y);writer.Write(ThinbladeDisabled);}

    public static FlyingBladeBirth Read(BinaryReader reader)
    {
        float x=reader.ReadSingle(),y=reader.ReadSingle();bool disabled=reader.ReadBoolean();
        // 使用偏锋唯一的全幅上界，不在网络层再维护48/24/0表，也不按接收时的新进度重算出生值。
        float maximum=SoulDeviation.MaxOffsetAt(CurseStage.Cursed);
        if(!float.IsFinite(x)||!float.IsFinite(y)||MathF.Abs(x)>maximum||MathF.Abs(y)>maximum)
            return new(Vector2.Zero,true);
        var offset=new Vector2(x,y);
        // 先检查分量再求平方，避免非法大浮点在长度计算中溢出；非法快照保持可飞行但不能命中。
        return offset.LengthSquared()>maximum*maximum?new(Vector2.Zero,true):new(offset,disabled);
    }
}
