using System.Reflection;
using MonoMod.Cil;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 只有原生持续伤害更新调用根实体的无互动致死入口时，才允许结算本帧参与者。
internal sealed class EnvironmentDotResolution : ModSystem
{
    [ThreadStatic] private static NPC dyingRoot;
    private delegate int Strike(NPC npc,int damage,float knockback,int direction);
    private static Strike nativeStrike;

    internal static bool IsDeath(NPC npc) => ReferenceEquals(dyingRoot, npc);

    public override void Load()
    {
        var method=typeof(NPC).GetMethod("StrikeNPCNoInteraction",BindingFlags.Instance|BindingFlags.NonPublic,
            null,[typeof(int),typeof(float),typeof(int)],null);
        if(method==null)
        {
            Mod.Logger.Warn("当前引擎没有持续伤害致死入口，暂停持续伤害的环境发现回执。");
            return;
        }
        nativeStrike=method.CreateDelegate<Strike>();
        IL_NPC.UpdateNPC_BuffApplyDOTs+=WrapDeathCalls;
    }

    public override void Unload()
    {
        IL_NPC.UpdateNPC_BuffApplyDOTs-=WrapDeathCalls;
        nativeStrike=null;
    }

    private void WrapDeathCalls(ILContext il)
    {
        var cursor=new ILCursor(il);
        int wrapped=0;
        // 引擎以根节点作为原调用的接收者；只包住持续伤害步骤里的致死调用。
        while(cursor.TryGotoNext(MoveType.Before,op=>op.MatchCallOrCallvirt<NPC>("StrikeNPCNoInteraction")))
        {
            cursor.Remove();
            cursor.EmitDelegate<Strike>(TrackDeath);
            wrapped++;
        }
        if(wrapped==0)Mod.Logger.Warn("当前引擎未找到持续伤害的根节点致死调用，暂停持续伤害的环境发现回执。");
    }

    private static int TrackDeath(NPC npc,int damage,float knockback,int direction)
    {
        NPC previous=dyingRoot;
        dyingRoot=npc;
        try{return nativeStrike(npc,damage,knockback,direction);}
        finally{dyingRoot=previous;}
    }
}
