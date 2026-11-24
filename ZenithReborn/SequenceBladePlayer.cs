using Microsoft.Xna.Framework;
using Terraria.ModLoader;

namespace ZenithReborn;

internal readonly record struct BladeContact(string SoulId,long Token,Vector2 Point,ulong Frame);

// 只保留每种连击的上一击。来源、服务器目标身份和时间都符合时才拼接，不写入存档。
public sealed class SequenceBladePlayer : ModPlayer
{
    private BladeContact? boarding,key;

    internal BladeContact? RecordBoarding(BladeContact contact)=>Exchange(ref boarding,contact,SequenceBladeRules.BoardingWindow);
    internal BladeContact? RecordKey(BladeContact contact)=>Exchange(ref key,contact,SequenceBladeRules.KeyWindow);
    internal void ClearBoarding()=>boarding=null;
    internal void ClearKey()=>key=null;
    public override void OnEnterWorld(){ClearBoarding();ClearKey();}
    public override void UpdateDead()=>OnEnterWorld();

    private static BladeContact? Exchange(ref BladeContact? saved,BladeContact contact,int window)
    {
        var previous=saved;
        saved=contact;
        return previous is { } prior&&prior.SoulId==contact.SoulId&&contact.Frame-prior.Frame<=(ulong)window?prior:null;
    }
}
