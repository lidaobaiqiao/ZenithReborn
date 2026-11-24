using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 在明暗背景实际绘制火山无伤短闪，校验其有限范围和衰减帧。
internal static class EarlyVolcanoRenderCheck
{
    internal sealed record Frame(string Name,int Age,int Pixels,int Width,int Height,string Sha256);
    internal sealed record Result(bool Passed,bool ActualProductionDraw,Frame[] Frames);
    internal static Result Run(string root)
    {
        var device=Main.graphics.GraphicsDevice;var bindings=device.GetRenderTargets();var viewport=device.Viewport;
        Vector2 oldScreen=Main.screenPosition;var frames=new List<Frame>();bool passed=true;
        try
        {
            Main.screenPosition=Vector2.Zero;
            foreach(bool light in new[]{false,true})foreach(int age in new[]{0,4,8})
            {
                using var target=new RenderTarget2D(device,128,96,false,SurfaceFormat.Color,DepthFormat.None);
                Color background=light?new Color(170,180,190):new Color(8,12,20);
                device.SetRenderTarget(target);device.Clear(background);
                var projectile=new Projectile();projectile.SetDefaults(ModContent.ProjectileType<EarlyVolcanoFlash>());
                projectile.Center=new Vector2(64,48);projectile.timeLeft=EarlyVolcanoFlash.Life-age;Color lighting=Color.White;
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
                passed&=count>0&&count<=256&&width<=90&&height<=90&&minX>=16&&maxX<=112&&minY>=2&&maxY<=94;
                string name=$"early-volcano-flash-{(light?"light":"dark")}-{age}.png";string path=Path.Combine(root,name);
                using(var stream=File.Create(path))target.SaveAsPng(stream,128,96);
                string sha=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
                frames.Add(new(name,age,count,width,height,sha));
            }
            return new(passed,true,frames.ToArray());
        }
        finally{Main.screenPosition=oldScreen;device.SetRenderTargets(bindings);device.Viewport=viewport;}
    }
}
