using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace ZenithReborn;

// 扫掠前锋与停驻霜环共用冷色像素笔画，按真实可达路径显示。
internal static class ColdSwordEffects
{
    private static readonly Color Blue=new(80,163,230),Ice=new(116,224,244),White=new(242,240,230);

    internal static void Fork(Vector2 origin,Vector2 direction,float reach,float distance,int age)
    {
        Vector2 normal=new(-direction.Y,direction.X),screen=origin-Main.screenPosition;
        float front=Math.Min(reach,distance);
        bool windup=age<ColdSwordRules.ForkWindup;
        float fade=windup?.50f:1f-Math.Clamp((age-ColdSwordRules.ForkWindup-ColdSwordRules.ForkTravel)/6f,0f,1f);
        if(windup)
        {
            for(float step=4f;step<=Math.Min(23f,reach);step+=4f)Pixel(screen+direction*step,2,Ice*fade);
            return;
        }
        for(int row=-3;row<=3;row++)
        {
            Vector2 tip=screen+direction*Math.Max(0f,front-Math.Abs(row)*3f)+normal*(row*2f);
            Pixel(tip,4,Ice*fade);
            Pixel(tip,2,White*fade);
        }
        for(int step=1;step<=5;step++)
            Pixel(screen+direction*Math.Max(0f,front-step*5f),step<=2?4:2,Blue*(fade*(1f-step*.12f)));
    }

    internal static void Field(Vector2 origin,float radius,int age,bool damaging)
    {
        Vector2 screen=origin-Main.screenPosition;
        float fade=(damaging?.94f:.44f)*Math.Min(1f,(ColdSwordRules.For(EarlySwordKind.IceSickle).Life-age)/5f);
        for(int index=0;index<32;index++)
        {
            float angle=MathHelper.TwoPi*index/32f;
            Vector2 along=angle.ToRotationVector2()*radius;
            if(!Collision.CanHitLine(origin,1,1,origin+along,1,1))continue;
            bool edge=index%4!=3;
            if(edge)Pixel(screen+along,damaging?4:2,Ice*fade);
            if(damaging&&index%4==0)Pixel(screen+along,2,White*fade);
        }
        Pixel(screen,age<ColdSwordRules.FirstPulse?4:2,Ice*fade);
    }

    private static void Pixel(Vector2 point,int size,Color color)
    {
        int x=(int)MathF.Floor((point.X-size*.5f)/2f)*2;
        int y=(int)MathF.Floor((point.Y-size*.5f)/2f)*2;
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,new Rectangle(x,y,size,size),new Rectangle(0,0,1,1),color);
    }
}
