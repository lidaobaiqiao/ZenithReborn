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
                    float x=frame<45?100+frame*12:frame<90?640:640-(frame-90)*12;
                    p.Center=new Vector2(x,62+i*125);
                    p.velocity=stage==FlyingBladeShot.Stage.Fly?new Vector2(12,0):stage==FlyingBladeShot.Stage.Return?new Vector2(-12,0):Vector2.Zero;
                    if(stage!=FlyingBladeShot.Stage.Rotate)views[i].Orient(p,types[i%2]);
                    else p.rotation+=MathHelper.TwoPi/15f;
                    if(frame==44)views[i].Hit(p,types[i%2],FlyingBladeShot.Stage.Fly);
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
            File.WriteAllText(Path.Combine(root,"gpu.json"),JsonSerializer.Serialize(new {
                actualGpu=true,productionVisualHelpers=true,images,framesPerSecond=20,
                worldCombatTested=false,multiplayerTested=false,
                packageSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    File.ReadAllBytes(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")))).ToLowerInvariant()
            },new JsonSerializerOptions{WriteIndented=true}));
            Main.instance.Exit();
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(root,"failure.txt"),ex.ToString());Environment.ExitCode=1;Main.instance.Exit();}
        finally{device.SetRenderTargets(saved);device.Viewport=viewport;Main.screenPosition=screen;}
    }
}
