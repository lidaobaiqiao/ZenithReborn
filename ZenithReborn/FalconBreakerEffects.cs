using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace ZenithReborn;

// 青色翼迹与暖色砸击读同帧碰撞坐标，像素笔画不改变渲染状态。
internal static class FalconBreakerEffects
{
    private static readonly Color WingColor=new(70,195,247),WingEdge=new(206,252,255);
    private static readonly Color HeavyColor=new(240,106,53),HeavyEdge=new(255,225,169);

    internal static void Wing(Vector2 tail,Vector2 previous,Vector2 tip,Vector2 forward,bool cutting,float fade)
    {
        Vector2 movement=(tip-previous).SafeNormalize(forward),normal=new(-movement.Y,movement.X);
        if(cutting)
        {
            Stroke(tail,previous,2f,WingColor*(fade*.35f));
            Stroke(previous,tip,4f,WingColor*(fade*.82f));
        }
        for(int side=-1;side<=1;side+=2)
        {
            Vector2 feather=tip-movement*8f+normal*(side*7f);
            Stroke(feather,tip,cutting?3f:2f,WingColor*fade);
            if(cutting)Stroke(Vector2.Lerp(feather,tip,.27f),tip,1f,WingEdge*fade);
        }
    }

    internal static void Heavy(Vector2 origin,Vector2 left,Vector2 right,float height,int age)
    {
        if(age<BreakerFall.ImpactAge)
        {
            float t=Math.Clamp((age-FalconBreakerRules.FallWindup)/(float)FalconBreakerRules.FallTravel,0f,1f);
            float distance=Math.Max(0f,height-8f)*(1f-t*t);
            Vector2 front=origin-Vector2.UnitY*distance;
            float body=Math.Min(28f,height-distance);
            Stroke(front-Vector2.UnitY*body,front,t>0f?9f:4f,HeavyColor);
            Stroke(front-Vector2.UnitY*body,front,2f,HeavyEdge);
            Stroke(Vector2.Lerp(left,origin,.2f),Vector2.Lerp(right,origin,.2f),2f,HeavyColor*.55f);
            return;
        }
        float impactAge=age-BreakerFall.ImpactAge;
        float alpha=Math.Clamp(1f-impactAge/8f,0f,1f);
        Stroke(left,right,2f+5f*alpha,HeavyColor*alpha);
        Stroke(Vector2.Lerp(left,origin,.16f),Vector2.Lerp(right,origin,.16f),2f,HeavyEdge*alpha);
        for(int index=1;index<=3;index++)
        {
            float start=index*.25f;
            Vector2 a=Vector2.Lerp(origin,left,start),b=Vector2.Lerp(origin,right,start);
            Vector2 rise=Vector2.UnitY*(4f+impactAge*2f+index);
            Stroke(a,a-rise,2f,HeavyColor*alpha);
            Stroke(b,b-rise,2f,HeavyColor*alpha);
        }
    }

    private static void Stroke(Vector2 from,Vector2 to,float width,Color color)
    {
        Vector2 delta=to-from;
        if(delta.LengthSquared()<.5f)return;
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,from-Main.screenPosition,new Rectangle(0,0,1,1),color,
            delta.ToRotation(),new Vector2(0,.5f),new Vector2(delta.Length(),width),SpriteEffects.None,0);
    }
}
