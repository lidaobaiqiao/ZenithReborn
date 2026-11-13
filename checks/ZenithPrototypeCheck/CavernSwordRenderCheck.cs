using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 用实际生产短斩绘制测量明暗背景的像素边界，防止MagicPixel整张缩放造成跨屏长线。
internal static class CavernSwordRenderCheck
{
    internal sealed record Frame(string Name,int Age,int Pixels,int Width,int Height,string Sha256);
    internal sealed record Result(bool Passed,bool ActualProductionDraw,int MagicPixelWidth,int MagicPixelHeight,Frame[] Frames);
    internal static Result Run(string root)
    {
        var device=Main.graphics.GraphicsDevice;var bindings=device.GetRenderTargets();var viewport=device.Viewport;
        Vector2 oldScreen=Main.screenPosition;var frames=new List<Frame>();bool passed=true;
        try
        {
            Main.screenPosition=Vector2.Zero;
            foreach(bool light in new[]{false,true})foreach(int age in new[]{0,10,12})
            {
                using var target=new RenderTarget2D(device,128,96,false,SurfaceFormat.Color,DepthFormat.None);
                Color background=light?new Color(170,180,190):new Color(8,12,20);
                device.SetRenderTarget(target);device.Clear(background);
                var projectile=new Projectile();projectile.Center=new Vector2(64,48);
                Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullNone);
                CavernSwordEffects.DrawBlood(projectile,age);Main.spriteBatch.End();
                device.SetRenderTarget(null);
                var pixels=new Color[128*96];target.GetData(pixels);
                int count=0,minX=128,minY=96,maxX=-1,maxY=-1;
                for(int y=0;y<96;y++)for(int x=0;x<128;x++)
                {
                    if(pixels[y*128+x]==background)continue;
                    count++;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                }
                int width=maxX-minX+1,height=maxY-minY+1;
                passed&=count>0&&count<=256&&width<=48&&height<=48&&minX>=40&&maxX<=88&&minY>=24&&maxY<=72;
                string name=$"cavern-blood-{(light?"light":"dark")}-{age}.png",path=Path.Combine(root,name);
                using(var stream=File.Create(path))target.SaveAsPng(stream,128,96);
                string sha=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
                frames.Add(new(name,age,count,width,height,sha));
            }
            return new(passed,true,TextureAssets.MagicPixel.Value.Width,TextureAssets.MagicPixel.Value.Height,frames.ToArray());
        }
        finally{Main.screenPosition=oldScreen;device.SetRenderTargets(bindings);device.Viewport=viewport;}
    }
}
