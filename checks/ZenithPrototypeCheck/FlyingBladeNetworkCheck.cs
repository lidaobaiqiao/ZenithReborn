using System.IO;
using Microsoft.Xna.Framework;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 命中事件的传输边界检查：这是字节流往返，真实客户端连接另有联机夹具。
internal static class FlyingBladeNetworkCheck
{
    internal static void Run(Action<bool,string> check)
    {
        byte[] Packet(FlyingBladeImpactState state)
        {
            using var stream=new MemoryStream();using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))state.Write(writer);
            return stream.ToArray();
        }
        bool Read(FlyingBladeImpactState state,byte[] packet)
        {
            using var stream=new MemoryStream(packet);using var reader=new BinaryReader(stream);
            bool fresh=state.Read(reader);check(stream.Position==stream.Length,"命中事件包精确消费");return fresh;
        }
        var sender=new FlyingBladeImpactState();var receiver=new FlyingBladeImpactState();
        check(!Read(receiver,Packet(sender)),"没有事件的初始包不播放闪光");
        sender.Publish(new Vector2(123,456),new Vector2(3,4));byte[] first=Packet(sender);
        check(Read(receiver,first),"新命中事件只触发一次远端表现");
        check(receiver.Position==new Vector2(123,456)&&Vector2.Distance(receiver.Direction,new Vector2(.6f,.8f))<.0001f,"坐标和归一化方向正确往返");
        check(!Read(receiver,first),"重复同步包不重播命中表现");
        sender.Publish(new Vector2(234,567),Vector2.Zero);
        check(Read(receiver,Packet(sender))&&receiver.Direction==Vector2.UnitX,"第二次命中有效且零方向安全降级");
        check(!Read(receiver,first)&&receiver.Position==new Vector2(234,567),"旧序号包不覆盖新的事件位置");
        for(int i=0;i<FlyingBladeImpactState.Life;i++)sender.Advance();
        var late=new FlyingBladeImpactState();
        check(!Read(late,Packet(sender))&&late.Serial==sender.Serial,"晚加入接收过期事件但不重播过期闪光");
        sender.Publish(new Vector2(float.NaN,0),Vector2.UnitX);
        check(!Read(receiver,Packet(sender)),"非法坐标事件不进入绘制层");
        for(int i=0;i<100;i++)receiver.Advance();
        check(receiver.Age==FlyingBladeImpactState.Life,"事件年龄饱和，长时间更新不绕回");
    }
}
