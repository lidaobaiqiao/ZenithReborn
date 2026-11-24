using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;

namespace ZenithReborn;

// 初次接触的提示只在拥有者显示，实际刀光与钥印由联网弹体重放。
internal static class SequenceBladeEffects
{
    private static readonly Color BoardColor=new(49,220,206),BoardEdge=new(219,255,245),KeyColor=new(238,182,76),KeyEdge=new(255,239,173);

    internal static void Arm(Vector2 point,bool key)
    {
        if(Main.dedServ)return;
        for(int index=0;index<4;index++)
        {
            Vector2 direction=(index*MathHelper.PiOver2+MathHelper.PiOver4).ToRotationVector2();
            Dust.NewDustPerfect(point+direction*8f,DustID.TintableDustLighted,direction*.6f,0,key?KeyColor:BoardColor,.8f).noGravity=true;
        }
    }

    internal static void Boarding(Vector2 origin,Vector2 direction,float reach,float front,bool cutting,float fade)
    {
        Vector2 normal=new(-direction.Y,direction.X);
        for(float step=0;step<reach;step+=10f)
            Stroke(origin+direction*step,origin+direction*Math.Min(step+4f,reach),2f,BoardColor*(fade*.45f));
        Vector2 tip=origin+direction*front;
        Vector2 after=origin+direction*Math.Max(front-20f,0f);
        Stroke(after,tip,cutting?6f:2f,BoardColor*fade);
        Stroke(after+normal*5f,tip,2f,BoardEdge*fade);
        Stroke(after-normal*5f,tip,2f,BoardEdge*fade);
    }

    internal static void Key(Vector2 center,float reach,int age,int timeLeft)
    {
        bool strike=age>=SequenceBladeRules.KeyWindup;
        float progress=Math.Clamp(age/(float)SequenceBladeRules.KeyWindup,0f,1f);
        float radius=strike?reach*(.44f+.56f*Math.Clamp((age-SequenceBladeRules.KeyWindup)/4f,0f,1f)):reach*(1f-.58f*progress);
        float fade=strike?Math.Min(1f,timeLeft/7f):.78f;
        for(int side=0;side<12;side++)
        {
            Vector2 left=(side*MathHelper.TwoPi/12).ToRotationVector2();
            Vector2 right=((side+.65f)*MathHelper.TwoPi/12).ToRotationVector2();
            Stroke(center+left*radius,center+right*radius,strike?4f:2f,KeyColor*fade);
        }
        Stroke(center-new Vector2(10,0),center+new Vector2(8,0),3f,KeyEdge*fade);
        Stroke(center+new Vector2(5,0),center+new Vector2(5,5),2f,KeyEdge*fade);
        Stroke(center+new Vector2(9,0),center+new Vector2(9,-5),2f,KeyEdge*fade);
    }

    private static void Stroke(Vector2 from,Vector2 to,float width,Color color)
    {
        Vector2 delta=to-from;
        if(delta.LengthSquared()<.5f)return;
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,from-Main.screenPosition,new Rectangle(0,0,1,1),color,
            delta.ToRotation(),new Vector2(0,.5f),new Vector2(delta.Length(),width),SpriteEffects.None,0);
    }
}
