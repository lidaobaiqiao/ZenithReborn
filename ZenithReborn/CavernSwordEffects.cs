using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 断步仅在已收到的短控窗口显示脚边骨色夹线；不把抗控冷却误画成持续受控。
public class CavernSwordEffects : GlobalNPC
{
    public override void PostDraw(NPC npc,SpriteBatch spriteBatch,Vector2 screenPos,Color drawColor)
    {
        var state=npc.GetGlobalNPC<CavernSwordTarget>();if(state.BoneLeft<=0)return;
        var point=npc.Bottom-screenPos;Color color=new Color(230,220,185)*.85f;
        foreach(int direction in new[]{-1,1})
            spriteBatch.Draw(TextureAssets.MagicPixel.Value,new Rectangle((int)point.X+direction*10-1,(int)point.Y-6,2,8),color);
    }

    public static void BloodSound(Vector2 center)=>SoundEngine.PlaySound(SoundID.Item1 with{Volume=.35f,Pitch=-.2f,MaxInstances=2},center);
    public static bool DrawBlood(Projectile projectile,int age)
    {
        // 当前批次的硬像素斩痕；预兆细线与出刀亮线分开，不切换材质。
        Vector2 start=projectile.Center-Main.screenPosition;bool cutting=age>=CavernSwordRules.BloodDelay;
        float phase=Math.Clamp((age-CavernSwordRules.BloodDelay)/5f,0,1);
        Color color=(cutting?new Color(245,95,100):new Color(120,40,55))*(cutting?1-phase:.55f);
        float angle=-.8f+phase*1.6f;
        // 原版MagicPixel实际为1×1000，必须显式取1×1；整张缩放会把短斩拉成跨屏长线。
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,start,new Rectangle(0,0,1,1),color,angle,new Vector2(.5f,.5f),new Vector2(cutting?42:20,cutting?3:1),SpriteEffects.None,0);
        return false;
    }
}
