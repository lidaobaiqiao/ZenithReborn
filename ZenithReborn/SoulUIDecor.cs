using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 剑魂界面像素 UI 装饰元件：只在既有 spriteBatch 批次内叠加硬边像素角饰、剑徽、水印与分隔纹。
// 贴图内容由生图模型产出并统一量化（有限色板 + 最近邻缩放），代码只负责绘制位置；不改动任何布局、命中框、文字与交互逻辑；贴图缺失或加载失败时静默跳过，绝不抛异常。
internal static class SoulUIDecor
{
    // 贴图路径统一前缀；ModContent.Request 使用的资产键不带 .png 扩展名。
    private const string Root = "ZenithReborn/Assets/UI/Decor/";

    // 缓存每张贴图的加载结果（含 null），加载失败也缓存住，避免每帧重复请求。
    private static readonly Dictionary<string, Texture2D> Cache = new();

    // 加载单张装饰贴图：服务端夹具不加载任何图形资产，直接返回 null；其余异常一并吞掉返回 null。
    private static Texture2D Load(string name)
    {
        if(Main.dedServ) return null;
        if(Cache.TryGetValue(name,out var cached)) return cached;
        Texture2D texture=null;
        try
        {
            texture=ModContent.Request<Texture2D>(Root+name,AssetRequestMode.ImmediateLoad).Value;
        }
        catch
        {
            // 资产不存在或加载失败：把 null 结果缓存住，后续帧不再重试、也不再抛异常。
            texture=null;
        }
        Cache[name]=texture;
        return texture;
    }

    // 通用绘制入口：用目标矩形整图铺放，保持当前 spriteBatch 批次状态不变。
    private static void Draw(Texture2D texture,Rectangle dest,float opacity)
        => Main.spriteBatch.Draw(texture,dest,null,Color.White*opacity);

    // 带水平镜像的绘制入口，专供右端角饰使用；origin 必须为 Zero，避免目标矩形发生偏移。
    private static void DrawFlipped(Texture2D texture,Rectangle dest,float opacity)
        => Main.spriteBatch.Draw(texture,dest,null,Color.White*opacity,0f,Vector2.Zero,SpriteEffects.FlipHorizontally,0f);

    // 面板边框使用本地生成素材裁出的角、边与宝石；边条平铺，避免拉伸雕纹。
    public static void DrawOrnateFrame(Rectangle bounds)
    {
        if(!VfxIsolation.UIDecor || bounds.Width<210 || bounds.Height<110) return;
        var corner=Load("OrnateCorner");var top=Load("OrnateTopV2");
        var side=Load("OrnateSideV2");var jewel=Load("OrnateJewel");
        if(corner==null || top==null || side==null || jewel==null)return;
        const int c=18,thickness=10,tile=20;
        void Piece(Texture2D texture,Rectangle dest,SpriteEffects flip=SpriteEffects.None)
            =>Main.spriteBatch.Draw(texture,dest,null,Color.White*1f,0f,Vector2.Zero,flip,0f);
        for(int x=bounds.X+c;x<bounds.Right-c;x+=tile)
        {
            int width=Math.Min(tile,bounds.Right-c-x);
            // 最后一段裁切源图，避免把一整块纹样压缩到剩余宽度。
            int sourceWidth=Math.Max(1,(int)Math.Ceiling(top.Width*width/(float)tile));
            var source=new Rectangle(0,0,sourceWidth,top.Height);
            Main.spriteBatch.Draw(top,new Rectangle(x,bounds.Y,width,thickness),source,Color.White*1f);
            Main.spriteBatch.Draw(top,new Rectangle(x,bounds.Bottom-thickness,width,thickness),source,Color.White*1f,0f,Vector2.Zero,SpriteEffects.FlipVertically,0f);
        }
        for(int y=bounds.Y+c;y<bounds.Bottom-c;y+=tile)
        {
            int height=Math.Min(tile,bounds.Bottom-c-y);
            int sourceHeight=Math.Max(1,(int)Math.Ceiling(side.Height*height/(float)tile));
            var source=new Rectangle(0,0,side.Width,sourceHeight);
            Main.spriteBatch.Draw(side,new Rectangle(bounds.X,y,thickness,height),source,Color.White*1f);
            Main.spriteBatch.Draw(side,new Rectangle(bounds.Right-thickness,y,thickness,height),source,Color.White*1f,0f,Vector2.Zero,SpriteEffects.FlipHorizontally,0f);
        }
        Piece(corner,new Rectangle(bounds.X,bounds.Y,c,c));
        Piece(corner,new Rectangle(bounds.Right-c,bounds.Y,c,c),SpriteEffects.FlipHorizontally);
        Piece(corner,new Rectangle(bounds.X,bounds.Bottom-c,c,c),SpriteEffects.FlipVertically);
        Piece(corner,new Rectangle(bounds.Right-c,bounds.Bottom-c,c,c),SpriteEffects.FlipHorizontally|SpriteEffects.FlipVertically);
        Piece(jewel,new Rectangle(bounds.Center.X-24,bounds.Y-5,48,22));
    }

    // 按钮保留两端金属细节，仅拉伸中间的空白底板；亮度随可用与悬停状态变化。
    public static void DrawActionPlate(Rectangle bounds,bool enabled,float hover)
    {
        if(!VfxIsolation.UIDecor || bounds.Width<210 || bounds.Height<30)return;
        var plate=Load("OrnateAction");
        if(plate==null)return;
        float light=enabled?.90f+.10f*hover:.45f;
        SoulUIPixel.StretchH(plate,bounds,12,Color.White*light);
    }

    // 剑位底座为独立贴图，选中时更亮；武器图标和命中范围仍由配阵模块处理。
    public static void DrawSlotPlate(Rectangle bounds,bool unlocked,bool selected)
    {
        if(!VfxIsolation.UIDecor)return;
        var slot=Load("OrnateSlot");
        if(slot!=null)Draw(slot,bounds,unlocked?(selected?1f:.85f):.45f);
    }


    // 标题栏装饰：宽屏使用本地生成的剑徽，避免装饰挤占标题。
    public static void DrawHeader(Rectangle header,int panelWidth)
    {
        if(!VfxIsolation.UIDecor) return;
        // 窄屏不画中央徽记，避免挤到标题文字。
        if(panelWidth>=430)
        {
            var crest=Load("SoulCrestV2");
            if(crest!=null)
                Draw(crest,new Rectangle(header.Center.X-22,header.Y+(header.Height-44)/2,44,44),.92f);
        }
    }

    // 主体背景装饰：首页用剑形水印，其余页铺星图织纹；魂域模式再降一档透明度，避免与背景星点叠加过亮。
    // 首页水印保持克制（.08）以免盖住剑环与剑位，其余页星图提亮到 .30，作为低密度像素织纹。
    public static void DrawPageBackdrop(Rectangle body,int page,bool domainMode)
    {
        if(!VfxIsolation.UIDecor) return;
        float dim=domainMode?.7f:1f;
        int shortSide=Math.Min(body.Width,body.Height);
        if(page==0)
        {
            var blade=Load("Blade");
            if(blade==null) return;
            int size=(int)(shortSide*.62f);
            // 首页中央剑徽水印：只留一层可辨的剑影，水印保持克制，避免盖住剑环与剑位。
            Draw(blade,new Rectangle(body.X+(body.Width-size)/2,body.Y+(body.Height-size)/2,size,size),.08f*dim);
        }
        else
        {
            var constellation=Load("Constellation");
            if(constellation==null) return;
            int size=(int)(shortSide*.9f);
            // 其他页背景星图织纹：透明度 .30，作为低密度像素织纹铺在正文之下。
            Draw(constellation,new Rectangle(body.X+(body.Width-size)/2,body.Y+(body.Height-size)/2,size,size),.30f*dim);
        }
    }

    // 页脚装饰：先铺生图页脚横条（带中央宝石），再叠一条细分隔纹；横条拉伸到页脚宽度、贴在顶边上方。
    public static void DrawFooterRule(Rectangle footer)
    {
        if(!VfxIsolation.UIDecor) return;
        // 先铺一层低强度页脚装饰横条；贴图缺失时静默跳过，只保留下方分隔纹。
        var footerBar=SoulUIPixel.FooterBar;
        if(footerBar!=null)
            SoulUIPixel.StretchH(footerBar,new Rectangle(footer.X,footer.Y-6,footer.Width,16),24,Color.White*.55f);
        // 再叠原有细分隔纹，高度 6 不变、透明度提到 .45，与横条纹理可区分。
        var divider=Load("Divider");
        if(divider!=null)
            Draw(divider,new Rectangle(footer.X,footer.Y,footer.Width,6),.45f);
    }
}
