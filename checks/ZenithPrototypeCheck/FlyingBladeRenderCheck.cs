using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 专用菜单 GPU 回放：直接调用生产视觉层，检查两把剑在明暗背景下的三个阶段。
// 固定输入只证明绘制能运行，不能替代世界命中、自然操作、美术确认或真实多人。
public class FlyingBladeRenderCheck : ModSystem
{
    private bool ran;
    public override void Load(){if(!Main.dedServ)Main.OnPreDraw+=Capture;}
    public override void Unload()=>Main.OnPreDraw-=Capture;
    private void Capture(GameTime time)
    {
        string root=Environment.GetEnvironmentVariable("ZENITH_FLYING_BLADE_GPU");
        if(ran||string.IsNullOrEmpty(root)||!Main.gameMenu||Main.menuMode!=0)return;
        ran=true;Directory.CreateDirectory(root);
        var device=Main.graphics.GraphicsDevice;
        var saved=device.GetRenderTargets();var viewport=device.Viewport;var screen=Main.screenPosition;
        try
        {
            int[] types=[ItemID.BloodButcherer,ItemID.BluePhaseblade];
            var views=new FlyingBladeVisuals[4];var blades=new Projectile[4];
            for(int i=0;i<4;i++)
            {
                Main.instance.LoadItem(types[i%2]);views[i]=new();
                blades[i]=new Projectile{width=16,height=16,scale=1f,velocity=new Vector2(12,0)};
            }
            using var target=new RenderTarget2D(device,960,500);
            Main.screenPosition=Vector2.Zero;
            int images=0;
            for(int frame=0;frame<135;frame++)
            {
                var stage=frame<45?FlyingBladeShot.Stage.Fly:frame<90?FlyingBladeShot.Stage.Rotate:FlyingBladeShot.Stage.Return;
                for(int i=0;i<4;i++)
                {
                    var p=blades[i];
                    float x=frame<45?100+frame*12:frame<90?628:628-(frame-90)*12;
                    p.Center=new Vector2(x,62+i*125);
                    p.velocity=stage==FlyingBladeShot.Stage.Fly?new Vector2(12,0):stage==FlyingBladeShot.Stage.Return?new Vector2(-12,0):Vector2.Zero;
                    if(stage!=FlyingBladeShot.Stage.Rotate)views[i].Orient(p,types[i%2]);
                    else p.rotation+=MathHelper.TwoPi/15f;
                    if(frame==44)views[i].Hit(p,FlyingBladeShot.Stage.Fly);
                    views[i].Update(p,types[i%2],stage);
                }
                if(frame%3!=0)continue;
                device.SetRenderTarget(target);device.Clear(new Color(15,20,30));
                Main.spriteBatch.Begin();
                Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,new Rectangle(0,250,960,250),new Color(145,158,165));
                Main.spriteBatch.End();
                Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,Main.DefaultSamplerState,
                    DepthStencilState.None,Main.Rasterizer,null,Main.GameViewMatrix.TransformationMatrix);
                for(int i=0;i<4;i++)views[i].Draw(blades[i],TextureAssets.Item[types[i%2]].Value,types[i%2],stage,Color.White);
                Main.spriteBatch.End();device.SetRenderTarget(null);
                using(var png=File.Create(Path.Combine(root,$"frame-{images:D3}.png")))target.SaveAsPng(png,960,500);
                images++;
            }
            var impact=CheckImpact(device,target,root,types[1]);
            var markBurst=FlyingBladeMarkRenderCheck.Run(device,target,root);
            File.WriteAllText(Path.Combine(root,"gpu.json"),JsonSerializer.Serialize(new {
                actualGpu=true,productionVisualHelpers=true,images,framesPerSecond=20,
                impact,markBurst,
                worldCombatTested=false,multiplayerTested=false,
                packageSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    File.ReadAllBytes(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")))).ToLowerInvariant()
            },new JsonSerializerOptions{WriteIndented=true}));
            Main.instance.Exit();
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(root,"failure.txt"),ex.ToString());Environment.ExitCode=1;Main.instance.Exit();}
        finally{device.SetRenderTargets(saved);device.Viewport=viewport;Main.screenPosition=screen;}
    }

    private static object CheckImpact(GraphicsDevice device,RenderTarget2D target,string root,int host)
    {
        var projectile=new Projectile{width=16,height=16,scale=1f,Center=new Vector2(300,220)};
        var view=new FlyingBladeVisuals();
        var blade=TextureAssets.Item[host].Value;
        Vector2 contact=new(450,220);
        var backdrop=new Color(31,40,54);

        Color[] Render(string name,int age,Vector2 direction,float opacity)
        {
            view.HitAt(contact,direction,age);
            projectile.Opacity=opacity;
            device.SetRenderTarget(target);
            device.Clear(backdrop);
            Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.PointClamp,
                DepthStencilState.None,RasterizerState.CullNone,null,Matrix.Identity);
            view.Draw(projectile,blade,host,FlyingBladeShot.Stage.Retired,Color.White);
            Main.spriteBatch.End();
            device.SetRenderTarget(null);
            var pixels=new Color[target.Width*target.Height];
            target.GetData(pixels);
            using var png=File.Create(Path.Combine(root,$"impact-{name}.png"));
            target.SaveAsPng(png,target.Width,target.Height);
            return pixels;
        }

        // 单独采接触位置，弹幕在左侧，避免把剑身或加法光算成命中强度。
        (int Count,int Left,int Right,int Center,bool Blocks) Measure(Color[] pixels,Color[] baseline)
        {
            int count=0,left=0,right=0,center=0;
            bool blocks=true;
            for(int y=170;y<270;y++)for(int x=400;x<500;x++)
            {
                int index=y*target.Width+x;
                if(pixels[index]==baseline[index])continue;
                int cell=(y&~1)*target.Width+(x&~1);
                blocks &= pixels[cell]==pixels[cell+1]&&pixels[cell]==pixels[cell+target.Width]&&pixels[cell]==pixels[cell+target.Width+1];
                count++;
                if(x<450)left++;
                else right++;
                if(Math.Abs(x-450)<=4&&Math.Abs(y-220)<=4)center+=pixels[index].R-baseline[index].R;
            }
            return (count,left,right,center,blocks);
        }

        Color[] baseline=Render("expired",FlyingBladeImpactState.Life,Vector2.UnitX,1f);
        var first=Measure(Render("fresh-right",0,Vector2.UnitX,1f),baseline);
        var reverse=Measure(Render("fresh-left",0,-Vector2.UnitX,1f),baseline);
        var late=Measure(Render("late",8,Vector2.UnitX,1f),baseline);
        var retired=Measure(Render("retired-fade",0,Vector2.UnitX,.25f),baseline);
        var transparent=Measure(Render("transparent",0,Vector2.UnitX,0f),baseline);
        if(first.Count<75||first.Right<=first.Left||reverse.Left<=reverse.Right||first.Center<=retired.Center||
           late.Count==0||late.Count>=first.Count||late.Center!=0||transparent.Count!=0||
           !first.Blocks||!reverse.Blocks||!late.Blocks||!retired.Blocks)
            throw new InvalidOperationException($"命中像素、方向、年龄或退场不匹配：{first} / {reverse} / {late} / {retired} / {transparent}");
        return new{passed=true,images=6,freshPixels=first.Count,latePixels=late.Count,freshCenter=first.Center,
            retiredCenter=retired.Center,directionReverses=true,blocks=true,expiredAndTransparentClear=true};
    }
}
