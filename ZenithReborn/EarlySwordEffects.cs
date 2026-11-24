using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;

namespace ZenithReborn;

// 肉前武器发射/爆裂的声音归本模块；每次提供者触发只播一次，不由每枚子弹叠播。
public static class EarlySwordEffects
{
    public static void Play(EarlySwordKind kind,Vector2 position)
    {
        if(Main.dedServ)return;
        var sound=kind switch {
            EarlySwordKind.Cactus=>SoundID.Item5,EarlySwordKind.Ice=>SoundID.Item28,
            EarlySwordKind.Grass=>SoundID.Grass,EarlySwordKind.Antlion=>SoundID.Item5,
            EarlySwordKind.LightsBane=>SoundID.Item71,
            EarlySwordKind.Gladius or EarlySwordKind.Katana or EarlySwordKind.Scimitar or EarlySwordKind.Muramasa=>SoundID.Item1,_=>SoundID.Item14};
        SoundEngine.PlaySound(sound with{Volume=.35f,MaxInstances=2},position);
    }
}
