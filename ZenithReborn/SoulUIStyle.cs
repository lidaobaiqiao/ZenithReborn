using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private static Texture2D veilTexture;
    // 记录 veilTexture 是否指向 tML 托管的贴图资产（EnsureVeil 复用 VeilSprite 时为 true）。
    // 外部资产由 tML 负责释放，Unload 不得手动 Dispose，否则缓存里会留下已释放的纹理。
    private static bool veilIsSkin;
    private static readonly Color Champagne=new(206,187,143);

    // 圆角始终使用界面单位；这里只画半透明表面，不进行屏幕模糊。
    private static void RoundedBox(Rectangle r,Color color,int radius=12)
    {
        if(r.Width<=0 || r.Height<=0)return;
        if(SoulUIPixel.Active)
        {
            // 大面板：直接用完整面板贴图铺满主体，让生图成为界面本身而不是叠加的淡装饰。
            // 源切角 8px 放大到屏幕 24px，得到粗颗粒硬像素边框；Panel 缺失时跳过贴图路线，
            // 落到下面的 SteppedBox 兜底，避免只剩透明装饰却没有底板。
            Texture2D panel=SoulUIPixel.Panel;
            if(r.Width>=210 && r.Height>=110 && color.A>=180 && panel!=null)
            {
                // a. 完整面板贴图铺满整个矩形。
                SoulUIPixel.NinePatchScaled(panel,r,8,24,Color.White);
                // b. 内芯再叠一层平铺像素颗粒纹，仅当贴图存在且内缩矩形宽高为正时绘制。
                Texture2D backdrop=SoulUIPixel.Backdrop;
                var inner=new Rectangle(r.X+26,r.Y+26,r.Width-52,r.Height-52);
                if(backdrop!=null && inner.Width>0 && inner.Height>0)
                    SoulUIPixel.TileFill(backdrop,inner,Color.White*.22f,3);
                // c. 保留金属角饰与宝石。
                SoulUIDecor.DrawOrnateFrame(r);
                // d. 大面板由贴图构成主体，绘制完毕直接返回。
                return;
            }
            // 中等面板 / 小元件（以及 Panel 缺失时降级的大面板）：改用统一方框贴图。
            // FrameBox 缺图/关闸时自行回退到原有阶梯切角逻辑；framed 只影响回退时是否描边。
            bool framed=r.Width>=160 && r.Height>=60;
            Color edge=SoulUIPixel.Quant(Champagne*.22f);
            SoulUIPixel.FrameBox(r,color,framed?edge:null);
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
            // 优先复用统一圆形遮罩贴图（RGB=A 灰度，同为 128×128，乘色语义不变）。
            // 缺图时回退原来的硬边程序生成；贴图资产由 tML 托管，标记后 Unload 不手动释放。
            Texture2D skin=SoulUIPixel.VeilSprite;
            if(skin!=null){veilTexture=skin;veilIsSkin=true;return;}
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
            // 整页底层先铺一层可平铺像素织纹，再叠面板与页背景，让贴图成为界面底子。
            SoulUIPixel.TileFill(SoulUIPixel.Backdrop,body,Color.White*.14f,4);
            if(page!=0)RoundedBox(body,SoulUIPixel.Quant(new Color(11,17,26)*.93f),14);
            SoulUIDecor.DrawPageBackdrop(body,page,true);

            return;
        }
        EnsureVeil();
        // 非 DomainMode 分支同样先铺整页像素织纹，再画各页面板与遮罩。
        SoulUIPixel.TileFill(SoulUIPixel.Backdrop,body,Color.White*.14f,4);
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
