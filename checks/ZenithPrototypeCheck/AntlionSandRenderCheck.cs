using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 使用生产弹体绘制检查明暗背景和不同方向，防止白像素整图拉成长线。
internal static class AntlionSandRenderCheck
{
    internal sealed record Frame(string Name,int Pixels,int Width,int Height,string Sha256);
    internal sealed record Result(bool Passed,bool ActualProductionDraw,Frame[] Frames);
    internal static Result Run(string root)
    {
        var device=Main.graphics.GraphicsDevice;var bindings=device.GetRenderTargets();var viewport=device.Viewport;
        Vector2 oldScreen=Main.screenPosition;var frames=new List<Frame>();bool passed=true;
        try
        {
            Main.screenPosition=Vector2.Zero;
            foreach(bool light in new[]{false,true})foreach(bool diagonal in new[]{false,true})
            {
                using var target=new RenderTarget2D(device,128,96,false,SurfaceFormat.Color,DepthFormat.None);
                Color background=light?new Color(170,180,190):new Color(8,12,20);
                device.SetRenderTarget(target);device.Clear(background);
                var projectile=new Projectile();projectile.SetDefaults(ModContent.ProjectileType<AntlionSandTooth>());
                projectile.Center=new Vector2(64,48);projectile.velocity=diagonal?new Vector2(8,-8):new Vector2(12,0);
                Color lighting=Color.White;
                Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullNone);
                projectile.ModProjectile.PreDraw(ref lighting);Main.spriteBatch.End();device.SetRenderTarget(null);
                var pixels=new Color[128*96];target.GetData(pixels);
                int count=0,minX=128,minY=96,maxX=-1,maxY=-1;
                for(int y=0;y<96;y++)for(int x=0;x<128;x++)
                {
                    if(pixels[y*128+x]==background)continue;
                    count++;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                }
                int width=maxX-minX+1,height=maxY-minY+1;
                passed&=count>0&&count<=160&&width<=26&&height<=26&&minX>=45&&maxX<=76&&minY>=31&&maxY<=65;
                string name=$"antlion-sand-{(light?"light":"dark")}-{(diagonal?"diagonal":"horizontal")}.png";
                string path=Path.Combine(root,name);
                using(var stream=File.Create(path))target.SaveAsPng(stream,128,96);
                string sha=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
                frames.Add(new(name,count,width,height,sha));
            }
            return new(passed,true,frames.ToArray());
        }
        finally{Main.screenPosition=oldScreen;device.SetRenderTargets(bindings);device.Viewport=viewport;}
    }
}
