using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;
using ReLogic.Graphics;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 图形客户端里验证离线烘焙字形：加载真实打包进模组的图集，在离屏画布上逐字贴图并与原版字体并排对照。
// 只在主菜单离屏绘制，不读写正式角色或世界。
public class InkFontRenderCheck : ModSystem
{
    private bool ran;
    public override void Load(){if(!Main.dedServ)Main.OnPreDraw+=Capture;}
    public override void Unload()=>Main.OnPreDraw-=Capture;
    private void Capture(GameTime time)
    {
        string root=Environment.GetEnvironmentVariable("ZENITH_INK_FONT_GPU");
        if(ran||string.IsNullOrEmpty(root)||!Main.gameMenu||Main.menuMode!=0)return;
        ran=true;Directory.CreateDirectory(root);
        var device=Main.graphics.GraphicsDevice;var saved=device.GetRenderTargets();var viewport=device.Viewport;
        int oldWidth=Main.screenWidth,oldHeight=Main.screenHeight;
        try
        {
            Main.screenWidth=1440;Main.screenHeight=900;Main.UIScale=1;
            var title=SoulInkFont.Load("InkTitle");var body=SoulInkFont.Load("InkBody");var kai=SoulInkFont.Load("InkKai");
            const string Title="铜短剑",Sub="矿石族",Role="主攻其一";
            string[] Lines=["主攻 · 独立出剑，位列第 1","同族相邻即连成星轨；族阶位愈高，星轨愈亮。","击败骷髅王，解开第三道封印；","伤害 8　暴击 4%　击退 4.5"];
            const string Seal="剑宿";
            var ink=new Color(236,229,211);var mist=new Color(170,164,148);var jade=new Color(111,216,192);var cinnabar=new Color(193,67,44);
            int width=1440,height=900;
            using var target=new RenderTarget2D(device,width,height);device.SetRenderTarget(target);device.Clear(new Color(10,13,18));
            // 烘焙字形是 2 倍以上采样后缩小绘制，必须用线性过滤才有抗锯齿边缘。
            Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullNone);
            int titleDrawn=title.DrawVertical(Main.spriteBatch,Title,new Vector2(150,80),80,ink,36f);
            int subDrawn=kai.DrawVertical(Main.spriteBatch,Sub,new Vector2(210,84),84,mist,14f);
            int roleDrawn=kai.DrawVertical(Main.spriteBatch,Role,new Vector2(240,84),84,jade,14f);
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value,new Rectangle(112,236,28,28),cinnabar);
            int sealDrawn=title.DrawVertical(Main.spriteBatch,Seal,new Vector2(126,239),240,ink,12f);
            int bodyDrawn=0;float y=330;
            foreach(string line in Lines){bodyDrawn+=body.Draw(Main.spriteBatch,line,new Vector2(96,y),ink,16f);y+=38;}
            // 同一套图集在 1 倍、1/2、1/4 三种缩放下应当都清晰。
            int scaleDrawn=0;float sx=96;
            foreach(float em in new[]{72f,36f,18f}){scaleDrawn+=title.Draw(Main.spriteBatch,"星",new Vector2(sx,600),ink,em);sx+=em*1.3f+24;}
            scaleDrawn+=kai.Draw(Main.spriteBatch,"挥臂时，这一颗星自己出剑。",new Vector2(96,660),mist,15f);
            scaleDrawn+=kai.Draw(Main.spriteBatch,"挥臂时，这一颗星自己出剑。",new Vector2(96,690),mist,24f);
            Main.spriteBatch.End();
            // 对照：同一批文字交给原版字体，便于并排比较观感。
            Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,Main.DefaultSamplerState,DepthStencilState.None,RasterizerState.CullNone);
            var vanilla=FontAssets.MouseText.Value;float vy=740;
            Main.spriteBatch.DrawString(vanilla,"对照 · 原版字体",new Vector2(96,vy),mist,0f,Vector2.Zero,1f,SpriteEffects.None,0f);vy+=26;
            foreach(string line in new[]{Title+" · "+Sub+" · "+Role,Lines[0],Lines[3]}){
                Main.spriteBatch.DrawString(vanilla,line,new Vector2(96,vy),ink,0f,Vector2.Zero,1f,SpriteEffects.None,0f);vy+=26;}
            Main.spriteBatch.End();device.SetRenderTarget(null);
            string path=Path.Combine(root,"ink-font.png");
            using(var png=File.Create(path))target.SaveAsPng(png,width,height);
            string Missing(SoulInkFont font,string text)=>new string(text.Where(c=>!char.IsWhiteSpace(c)&&!font.Has(c)).Distinct().ToArray());
            string missing=Missing(title,Title+Seal+Sub+Role+Lines[0]+Lines[1]+Lines[2]+"星"+Lines[3])+Missing(body,string.Concat(Lines))
                +Missing(kai,Sub+Role+"挥臂时，这一颗星自己出剑。");
            bool loaded=title.Valid&&body.Valid&&kai.Valid;
            bool passed=loaded&&missing.Length==0&&new FileInfo(path).Length>0&&sealDrawn==Seal.Length&&roleDrawn==Role.Length&&subDrawn==Sub.Length
                &&titleDrawn==Title.Length&&scaleDrawn>=4;
            File.WriteAllText(Path.Combine(root,"gpu.json"),JsonSerializer.Serialize(new{
                passed,actualGpu=true,loaded=new{title=title.Count,body=body.Count,kai=kai.Count},
                bakeSize=new{title=title.BakeSize,body=body.BakeSize,kai=kai.BakeSize},
                drawn=new{title=titleDrawn,sub=subDrawn,role=roleDrawn,seal=sealDrawn,body=bodyDrawn,scale=scaleDrawn},
                missing,images=new[]{"ink-font.png"},physicalMouseTested=false,worldCombatTested=false,multiplayerTested=false,
                testedPackageSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    File.ReadAllBytes(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")))).ToLowerInvariant()
            },new JsonSerializerOptions{WriteIndented=true}));
            Environment.ExitCode=passed?0:1;Main.instance.Exit();
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(root,"failure.txt"),ex.ToString());Environment.ExitCode=1;Main.instance.Exit();}
        finally{device.SetRenderTargets(saved);device.Viewport=viewport;Main.screenWidth=oldWidth;Main.screenHeight=oldHeight;}
    }
}
