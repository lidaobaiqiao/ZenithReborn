using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static Texture2D veilTexture;
    private static readonly Color Champagne=new(206,187,143);

    // 圆角始终使用界面单位；这里只画半透明表面，不进行屏幕模糊。
    private static void RoundedBox(Rectangle r,Color color,int radius=12)
    {
        if(r.Width<=0 || r.Height<=0)return;
        // 大小不同的面板统一保留原底色，使用细阶梯边缘，避免整张生图拉伸后形成粗边。
        if(SoulUIPixel.Active)
        {
            int corner=SoulUIPixel.CornerFor(r);
            bool framed=r.Width>=160 && r.Height>=60;
            Color edge=SoulUIPixel.Quant(Champagne*.22f);
            SoulUIPixel.SteppedBox(r,SoulUIPixel.Quant(color),corner,framed?edge:null);
            if(color.A>=180)SoulUIDecor.DrawOrnateFrame(r);
            return;
        }
        radius=Math.Min(radius,Math.Min(r.Width,r.Height)/2);
        if(radius<=0){Box(r,color);return;}
        Box(new(r.X,r.Y+radius,r.Width,r.Height-2*radius),color);
        for(int row=0;row<radius;row++)
        {
            int inset=(int)Math.Ceiling(radius-Math.Sqrt(radius*radius-Math.Pow(radius-row-.5,2)));
            Box(new(r.X+inset,r.Y+row,r.Width-2*inset,1),color);
            Box(new(r.X+inset,r.Bottom-1-row,r.Width-2*inset,1),color);
        }
    }
    private static void EnsureVeil()
    {
        if(veilTexture!=null)return;
        const int size=128;
        // 像素风：改用硬边 4 档圆形遮罩替代连续渐变。
        Color[] pixels;
        if(SoulUIPixel.Active)
        {
            pixels=SoulUIPixel.SteppedVeil(size);
        }
        else
        {
            pixels=new Color[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float d=Vector2.Distance(new(x,y),new(63.5f))/63.5f;
                float alpha=1-Ease((d-.77f)/.23f);
                pixels[y*size+x]=Color.White*alpha;
            }
        }
        veilTexture=new Texture2D(Main.graphics.GraphicsDevice,size,size);
        veilTexture.SetData(pixels);
    }
    private static void DrawChrome(Rectangle panel,Point mouse)
    {
        // 命中矩形保持固定，浮窗标题和柔和圆形主体分别绘制。
        var header=new Rectangle(panel.X+8,panel.Y+4,panel.Width-16,60);
        RoundedBox(new(header.X+2,header.Y+3,header.Width,header.Height),SoulUIPixel.Quant(Color.Black*.18f),13);
        // 像素模式下标题栏改用图集横条（金边 + 青色芯），比纯色圆角矩形更像像素 UI；
        // 贴图缺失时仍走 RoundedBox 的阶梯切角兜底。
        Texture2D headerSkin=SoulUIPixel.Active?SoulUIPixel.HeaderBar:null;
        if(headerSkin!=null) SoulUIPixel.StretchH(headerSkin,header,26,Color.White);
        else RoundedBox(header,SoulUIPixel.Quant(new Color(13,15,19)*.95f),13);
        float hover=(WindowDragging || HeaderDragBounds().Contains(mouse)) ? .28f : .12f;
        Line(new(header.X+14,header.Y+1),new(header.Right-14,header.Y+1),SoulUIPixel.Quant(Champagne*hover));
        Box(new(header.X+1,header.Y+18,2,22),Champagne*.5f);
        // 三个短刻度提示标题栏可以拖动。
        for(int i=0;i<3;i++)Box(new(header.Center.X-9+i*7,header.Y+7,3,1),Champagne*.35f);
        if(page!=0)
            RoundedBox(new(panel.X+8,panel.Y+65,panel.Width-16,43),SoulUIPixel.Quant(new Color(13,15,19)*.95f),11);
        int footerWidth=Math.Min(520,panel.Width-24);
        var footer=new Rectangle(panel.X+8,panel.Bottom-48,footerWidth,36);
        RoundedBox(footer,SoulUIPixel.Quant(new Color(13,15,19)*.91f),10);
        Line(new(footer.X+12,footer.Y),new(footer.Right-12,footer.Y),SoulUIPixel.Quant(Champagne*.12f));
        SoulUIDecor.DrawFooterRule(footer);
        SoulUIDecor.DrawHeader(header,panel.Width);
    }
    private static void GroupCaption(string value,Vector2 at,Color color)
    {
        int width=(int)Terraria.GameContent.FontAssets.MouseText.Value.MeasureString(value).X;
        RoundedBox(new((int)at.X-5,(int)at.Y-3,(int)(width*.62f)+12,23),SoulUIPixel.Quant(new Color(12,14,18)*.88f),6);
        Text(value,at,color,.62f);
    }
    private static void DrawPageSurface(Rectangle body)
    {
        if(DomainMode)
        {
            if(page!=0)RoundedBox(body,SoulUIPixel.Quant(new Color(11,17,26)*.93f),14);
            SoulUIDecor.DrawPageBackdrop(body,page,true);

            return;
        }
        EnsureVeil();
        if(page==0)
        {
            float radius=RingRadius+112;
            float fade=.65f+.35f*Ease((float)(UiTime-openedAt)/.5f);
            Main.spriteBatch.Draw(veilTexture,RingCenter,null,SoulUIPixel.Quant(new Color(9,11,15)*(.97f*fade)),0,
                new(64),new Vector2(radius*1.12f/64,radius/64),SpriteEffects.None,0);
            // 说明滚入视口时，为文字单独提供暗色底板。
            int detailTop=body.Y+RingCanvasHeight+6-scroll;
            if(detailTop<body.Bottom)
                RoundedBox(new(body.X+2,detailTop,body.Width-4,body.Bottom-detailTop+12),SoulUIPixel.Quant(new Color(12,14,18)*.91f),14);
            SoulUIDecor.DrawPageBackdrop(body,page,false);
        }
        else
        {
            RoundedBox(new(body.X-2,body.Y,body.Width+4,body.Height),SoulUIPixel.Quant(new Color(12,14,18)*.93f),14);
            Line(new(body.X+16,body.Y),new(body.Right-16,body.Y),SoulUIPixel.Quant(Champagne*.16f));
            SoulUIDecor.DrawPageBackdrop(body,page,false);
        }
    }
}
