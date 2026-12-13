using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;

namespace ZenithReborn;

// 信息页的视觉组件与短时动画。这里不保存剑魂进度，不修改战斗和寄宿状态。
public partial class SoulUI
{
    private static readonly Color InfoPanel=SoulPalette.Panel,InfoQuiet=SoulPalette.TextSub,InfoWhite=SoulPalette.TextMain;
    // 剑宿资料页共用这一档放大，换行高度随字号一起长，不单独改每一页的版心。
    private static float InfoEm(float scale) => JNavigation ? Math.Min(1.05f, scale + .14f) : scale;
    private static readonly Dictionary<string,(float Value,double Time)> infoMotion=[];
    private static double detailStarted;
    private static int environmentFocus=1;
    private static void ResetInformation()
    {infoDrag=null;revealEnvironment=false;Array.Clear(memoryOffsets);Array.Clear(memoryHeights);infoMotion.Clear();ResetWeaponCatalogue();ResetBuildNotes();ResetBuildGuide();ResetCombatReview();traitSelection="";traitListScroll=traitDetailScroll=environmentGridScroll=environmentDetailScroll=0;environmentFocus=1;detailStarted=0;bossAnimationStarted=UiTime;activeTraitsOnly=true;environmentHelp=false;memoryTab=growthScroll=growthContentHeight=0;pendingSealFocus=sealFocusOffset=-1;ResetJBooks();}
    private static float DetailReveal=>JNavigation ? 1f : .2f+.8f*SoulInfoLayout.Ease((float)(UiTime-detailStarted)/.2f);
    private static float InfoHover(string key,bool target)
    {
        double now=UiTime;var previous=infoMotion.GetValueOrDefault(key,(0f,now));
        float next=SoulInfoLayout.Approach(previous.Item1,target?1:0,(float)(now-previous.Item2));
        infoMotion[key]=(next,now);return next;
    }
    private static Rectangle? infoClipBounds;
    // 可见性判断用的整页范围。信息页是屏幕单位的 ContentBounds；剑宿新版特性页借用这里的封印铭刻、剑灵名册面板时，
    // 传进来的是画布单位，绘制期间由调用方临时换成名录视口（也是画布单位），否则小窗口下视口下半部分会被当成画面外而不画。
    private static Rectangle? infoVisibleBounds;
    private static bool InfoVisible(Rectangle r)=>r.Intersects(infoVisibleBounds??ContentBounds())&&(!infoClipBounds.HasValue||r.Intersects(infoClipBounds.Value));
    private static bool InfoHovered(Rectangle r)=>r.Contains(Main.mouseX,Main.mouseY)&&ContentBounds().Contains(Main.mouseX,Main.mouseY)&&
        (!infoClipBounds.HasValue||infoClipBounds.Value.Contains(Main.mouseX,Main.mouseY));
    private static bool InfoPressed(Rectangle r)
    {
        if(!InfoHovered(r)||!Main.mouseLeft||!Main.mouseLeftRelease)return false;
        Main.mouseLeftRelease=false;return true;
    }
    private static int InfoTitle(Rectangle b,string title,string caption,SoulGlyph icon,Color color)
    {
        if (JNavigation) color = JJade;
        Glyph(icon,new(b.X+23,b.Y+24),24,color);
        Text(title,new(b.X+46,b.Y+7),InfoWhite,1.2f);
        float labelWidth=FontAssets.MouseText.Value.MeasureString(title).X*1.2f;
        int space = b.Width - (int)labelWidth - 84;
        if (JCanSearch) space -= 320 + (page == SoulUIPages.Traits && b.Width >= 850 ? 328 : 0);
        if (b.Width > labelWidth + 360 && space > 96)
        {
            float captionScale = InfoEm(.66f);
            Text(JCanSearch ? Fit(caption,space,captionScale) : caption,new(b.X+labelWidth+68,b.Y+17),InfoQuiet,captionScale);
        }
        DrawInfoFind(b,color);
        Line(new(b.X+12,b.Y+49),new(b.Right-12,b.Y+49),color*.18f);
        return b.Y+62;
    }
    // 列表与详情各自裁剪和滚动，切换条目不会把另一侧推出视口。
    private static void InfoClip(Rectangle bounds,Action draw)
    {
        if(bounds.Width<=0||bounds.Height<=0)return;
        var device=Main.graphics.GraphicsDevice;Rectangle previous=device.ScissorRectangle;
        Vector2 top=Vector2.Transform(bounds.Location.ToVector2(),Main.UIScaleMatrix);
        Vector2 end=Vector2.Transform(new Vector2(bounds.Right,bounds.Bottom),Main.UIScaleMatrix);
        Main.spriteBatch.End();device.ScissorRectangle=Rectangle.Intersect(previous,new((int)top.X,(int)top.Y,(int)Math.Ceiling(end.X-top.X),(int)Math.Ceiling(end.Y-top.Y)));
        Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SoulUIPixel.Sampler,DepthStencilState.None,clipState,null,Main.UIScaleMatrix);
        // 鼠标命中必须与绘制裁剪使用同一块界面区域；嵌套裁剪结束后恢复外层范围。
        Rectangle? previousInfoClip=infoClipBounds;
        infoClipBounds=previousInfoClip.HasValue?Rectangle.Intersect(previousInfoClip.Value,bounds):bounds;
        try{draw();}
        finally
        {
            infoClipBounds=previousInfoClip;
            Main.spriteBatch.End();device.ScissorRectangle=previous;
            Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SoulUIPixel.Sampler,DepthStencilState.None,clipState,null,Main.UIScaleMatrix);
        }
    }
    private sealed record InfoScrollDrag(Rectangle Bounds, int Grab);
    private static InfoScrollDrag infoDrag;
    private static Rectangle InfoThumb(Rectangle bounds, int offset, int height)
    {
        int track = Math.Max(1, bounds.Height - 12);
        int size = Math.Min(track, Math.Max(18, track * bounds.Height / Math.Max(1, height)));
        int y = bounds.Top + 6 + (track - size) * offset / Math.Max(1, height - bounds.Height);
        return new(bounds.Right - 11, y, 11, size);
    }

    private static int InfoScroll(Rectangle bounds,int offset,int height)
    {
        int maximum = Math.Max(0, height - bounds.Height);
        if (!Main.mouseLeft || Main.mouseLeftRelease) infoDrag = null;
        if (maximum == 0) return 0;
        var thumb = InfoThumb(bounds, offset, height);
        int travel = bounds.Height - 12 - thumb.Height;
        if (InfoHovered(bounds) && infoDrag == null)
        {
            if (travel > 0 && Main.mouseX >= thumb.Left && Main.mouseLeft && Main.mouseLeftRelease)
            {
                int grab = thumb.Contains(Main.mouseX, Main.mouseY) ? Main.mouseY - thumb.Y : thumb.Height / 2;
                infoDrag = new(bounds, grab);
                Main.mouseLeftRelease = false;
            }
            else
            {
                offset -= PlayerInput.ScrollWheelDelta / 120 * 54;
                if (!Main.drawingPlayerChat && !Main.blockInput)
                {
                    bool Pressed(Keys key) => Main.keyState.IsKeyDown(key) && !Main.oldKeyState.IsKeyDown(key);
                    if (Pressed(Keys.Home)) offset = 0;
                    if (Pressed(Keys.End)) offset = maximum;
                    if (Pressed(Keys.PageUp)) offset -= Math.Max(1, bounds.Height - 48);
                    if (Pressed(Keys.PageDown)) offset += Math.Max(1, bounds.Height - 48);
                }
            }
        }
        if (infoDrag?.Bounds == bounds && travel > 0)
            offset = (int)MathF.Round(Math.Clamp((Main.mouseY - bounds.Top - 6 - infoDrag.Grab) / (float)travel, 0, 1) * maximum);
        return Math.Clamp(offset, 0, maximum);
    }

    private static void InfoScrollMark(Rectangle bounds,int offset,int height,Color tint)
    {
        if (height <= bounds.Height) return;
        var thumb = InfoThumb(bounds, offset, height);
        bool hot = infoDrag?.Bounds == bounds || InfoHovered(bounds) && Main.mouseX >= thumb.Left;
        var bar = new Rectangle(bounds.Right - (hot ? 7 : 5), thumb.Y, hot ? 6 : 4, thumb.Height);
        if (hot) Box(new(bounds.Right - 6, bounds.Top + 6, 3, Math.Max(1, bounds.Height - 12)), tint * .16f);
        if (SoulUIPixel.Active && SoulUIPixel.Sprite("Progress") != null) CmpScrollThumb(bar, tint * (hot ? 1f : .62f));
        else Box(bar, tint * (hot ? 1f : .62f));
    }
    private static void InfoSurface(Rectangle r,Color accent,float hover=0)
    {
        if(!InfoVisible(r))return;
        if (JNavigation)
        {
            Box(r,Color.Lerp(new Color(13,20,26),new Color(21,46,48),hover)*.94f);
            Line(new(r.Left+4,r.Top),new(r.Right-4,r.Top),Color.Lerp(JGold,JJade,hover)*(.23f+.45f*hover));
            if (hover>.01f) Box(new(r.Left,r.Center.Y-9,2,18),JJade*hover);
            return;
        }
        RoundedBox(new(r.X,r.Y+3,r.Width,r.Height),Color.Black*.20f,11);
        RoundedBox(r,Color.Lerp(InfoPanel,SoulPalette.CardHover,hover)*.98f,11);
        Line(new(r.X+12,r.Y),new(r.Right-12,r.Y),accent*(.12f+hover*.35f));
        if(hover>.01f)Line(new(r.X+14,r.Bottom),new(r.Right-14,r.Bottom),accent*(hover*.27f));
    }
    private static void InfoItem(int type,Vector2 at,float size,float alpha=1)
    {
        if(type<=0)return;Main.instance.LoadItem(type);var texture=TextureAssets.Item[type].Value;
        var frame=Main.itemAnimations[type]?.GetFrame(texture)??texture.Frame();
        float scale=Math.Min(1.6f,size/Math.Max(frame.Width,frame.Height));
        Main.spriteBatch.Draw(texture,at,frame,Color.White*alpha,0,frame.Size()*.5f,scale,SpriteEffects.None,0);
    }
    // 正文默认字号由 .65 提到 .70，提升可读性；InfoLines 逐字换行且高度自适应滚动，放大只增行不溢出。
    private static int InfoLines(string value,int x,int y,int width,Color color,float scale=.70f,int maxLines=int.MaxValue,bool draw=true)
    {
        scale=InfoEm(scale);
        string line="";int lines=0,lineHeight=(int)Math.Ceiling(FontAssets.MouseText.Value.LineSpacing*scale)+(JNavigation ? 6 : 3);
        foreach(char c in value)
        {
            if(c=='\r')continue;
            if(c=='\n'||line.Length>0&&FontAssets.MouseText.Value.MeasureString(line+c).X*scale>Math.Max(12,width))
            {
                if(++lines>=maxLines){if(draw)Text(Fit(line+"…",width,scale),new(x,y),color,scale);return y+lineHeight;}
                if(draw)Text(line,new(x,y),color,scale);y+=lineHeight;line="";
            }
            if(c!='\n')line+=c;
        }
        if(line.Length>0){if(draw)Text(line,new(x,y),color,scale);y+=lineHeight;}
        return y;
    }
    private static void InfoBadge(string label,Vector2 at,Color color,bool dot=true)
    {
        if(dot){Box(new((int)at.X,(int)at.Y+5,4,4),color);at.X+=11;}
        Text(label,at,color,InfoEm(.54f));
    }
    private static int InfoHeading(string title,string note,int x,int y,int width,SoulGlyph glyph,Color color)
    {
        if(InfoVisible(new(x,y,width,42)))
        {
            Glyph(glyph,new(x+12,y+13),17,color);
            float titleScale=InfoEm(.88f), noteScale=InfoEm(.62f);
            Text(title,new(x+30,y+1),InfoWhite,titleScale);
            float titleWidth=FontAssets.MouseText.Value.MeasureString(title).X*titleScale;
            if(width>titleWidth+140)Text(note,new(x+40+titleWidth,y+6),InfoQuiet,noteScale);
            Line(new(x,y+32),new(x+width,y+32),color*.12f);
        }
        return y+46;
    }
    private static int InfoBlock(string title,string body,int x,int y,int width,Color color,SoulGlyph glyph=SoulGlyph.Core,float reveal=1)
    {
        int textX=x+18,textWidth=Math.Max(12,width-36);
        float titleScale=InfoEm(.86f);
        int bottom=InfoLines(body,textX,y+50,textWidth,Ink,.75f,draw:false)+18;
        var r=new Rectangle(x,y,width,Math.Max(78,bottom-y));
        if(InfoVisible(r))
        {
            InfoSurface(r,color);Glyph(glyph,new(x+25,y+23),18,color*reveal);
            Text(Fit(title,width-66,titleScale),new(x+45,y+11),color*reveal,titleScale);
            InfoLines(body,textX,y+50,textWidth,Ink*reveal,.75f);
        }
        return bottom+14;
    }
    private static bool InfoAction(Rectangle r,string label,Color accent,bool enabled=true,SoulGlyph glyph=SoulGlyph.Arrow)
    {
        if(!InfoVisible(r))return false;
        bool hovered=enabled&&InfoHovered(r);float motion=InfoHover("action/"+label,hovered);
        if (JNavigation)
        {
            accent = JJade;
            Box(r,enabled ? JJade*(.09f+.12f*motion) : JMuted*.06f);
            Line(new(r.X+10,r.Y),new(r.Right-10,r.Y),JGold*(enabled ? .34f : .12f));
        }
        else
        {
            RoundedBox(r,enabled?Color.Lerp(SoulPalette.Card,SoulPalette.CardHover,motion):SoulPalette.Card,8);
            SoulUIDecor.DrawActionPlate(r,enabled,motion);
        }
        Line(new(r.X+10,r.Bottom-1),new(r.Right-10,r.Bottom-1),accent*(enabled?.3f+motion*.4f:.08f));
        if(r.Width>100)Glyph(glyph,new(r.Right-22,r.Center.Y),14,enabled?accent:InfoQuiet);
        float scale=Math.Min(JNavigation ? .84f : .66f,Math.Max(8,r.Width-48)/Math.Max(1,FontAssets.MouseText.Value.MeasureString(label).X));
        Text(label,new(r.X+14,r.Center.Y-(int)Math.Round(scale*14)),enabled?InfoWhite:InfoQuiet,scale);
        return enabled&&InfoPressed(r);
    }
    private static void DrawInformationNavigation()
    {
        EnsureEffects();
        foreach(int i in NavigationPages)
        {
            var r=TabBounds(i);bool selectedPage=page==i||page==RecoveryPage&&i==0,hover=r.Contains(Main.mouseX,Main.mouseY);
            Color color=SoulUIPages.Color(i);float motion=InfoHover("nav/"+i,hover||selectedPage);
            if(selectedPage||hover)RoundedBox(r,SoulPalette.Card*(.55f+.35f*motion),8);
            if(selectedPage)SoulUIDecor.DrawActionPlate(r,true,motion);
            if(r.Width>=76)
            {
                Glyph(PageGlyph(i),new(r.X+18,r.Center.Y),17,color*(.55f+motion*.45f));
                float scale=Math.Min(.62f,(r.Width-43)/Math.Max(1,FontAssets.MouseText.Value.MeasureString(SoulUIPages.Name(i)).X));
                Text(SoulUIPages.Name(i),new(r.X+34,r.Center.Y-9),selectedPage?InfoWhite:Muted,scale);
            }
            else Glyph(PageGlyph(i),r.Center.ToVector2(),19,color*(.5f+motion*.5f));
            if(selectedPage)
            {
                if(SoulUIPixel.Active&&SoulUIPixel.Sprite("Tab")!=null)
                    CmpTabStrip(new(r.X+12,r.Bottom-1,r.Width-24,2),color*.8f);
                else
                    Line(new(r.X+12,r.Bottom-1),new(r.Right-12,r.Bottom-1),color*.8f,1.6f);
            }
            if(hover){Main.HoverItem=new Item();Main.hoverItemName=SoulUIPages.Name(i);}
        }
    }

    // ===== T3c · 组件级细元件贴图化辅助（private static，仅本文件族共享，不进共享类 public API）=====
    // 每个替换点都先判 SoulUIPixel.Active && 贴图 != null，缺图/关闸时由调用点原样回退 Box/Line。
    // 只换绘制方式：坐标、尺寸、命中框、文字、交互、颜色状态表达式全部保持原样。
    // tint 取 Color.White * 原色 Alpha：贴图自身配色统一呈现，选中/悬停/锁定的不透明度差异保留。

    // 横向 2~3px 状态条：取 Tab.png 顶部高光带做三切片横向拉伸，填进原 Box 矩形。
    private static void CmpTabStrip(Rectangle r, Color color)
    {
        Texture2D tex = SoulUIPixel.Sprite("Tab");   // 调用点已判 Active 且非空
        if (tex == null) return;
        int band = Math.Min(4, tex.Height);
        int edge = Math.Max(1, Math.Min(8, tex.Width / 3));
        int dstMid = r.Width - 2 * edge, srcMid = tex.Width - 2 * edge;
        Color tint = Color.White * (color.A / 255f);
        if (dstMid <= 0 || srcMid <= 0)
            Main.spriteBatch.Draw(tex, r, new Rectangle(0, 0, tex.Width, band), tint);
        else
        {
            Main.spriteBatch.Draw(tex, new Rectangle(r.X, r.Y, edge, r.Height),
                new Rectangle(0, 0, edge, band), tint);
            Main.spriteBatch.Draw(tex, new Rectangle(r.X + edge, r.Y, dstMid, r.Height),
                new Rectangle(edge, 0, srcMid, band), tint);
            Main.spriteBatch.Draw(tex, new Rectangle(r.Right - edge, r.Y, edge, r.Height),
                new Rectangle(tex.Width - edge, 0, edge, band), tint);
        }
    }

    // 滚动条拇指：Progress.png 九宫格；宽仅 2px 时 NinePatch 自动退化为整图拉伸。
    private static void CmpScrollThumb(Rectangle r, Color color)
    {
        Texture2D tex = SoulUIPixel.Sprite("Progress");
        if (tex == null) return;
        SoulUIPixel.NinePatch(tex, r, 6, Color.White * (color.A / 255f));
    }
}
