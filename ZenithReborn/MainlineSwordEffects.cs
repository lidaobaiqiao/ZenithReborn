using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;

namespace ZenithReborn;

// 主线剑出生反馈归表现模块；专服不播放，本地和远端各只在首次确认出生时播放一次。
public static class MainlineSwordEffects
{
    public static void Birth(MainlineSwordRole role,Vector2 position)
    {
        if(Main.dedServ||role!=MainlineSwordRole.DuskArc)return;
        SoundEngine.PlaySound(SoundID.Item1 with{Volume=.35f,Pitch=-.2f,MaxInstances=2},position);
    }
}
