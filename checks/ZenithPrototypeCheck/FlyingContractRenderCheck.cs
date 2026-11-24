using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 固定输入GPU合同：真实出生尺寸、自然三阶段、真实八帧取消；不代表实物词缀或世界战斗。
public class FlyingContractRenderCheck : ModSystem
{
    private bool ran;
    private static readonly BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    private static readonly FieldInfo StageField=typeof(FlyingBladeShot).GetField("stage",Hidden);
    private static readonly FieldInfo AgeField=typeof(FlyingBladeShot).GetField("retireAge",Hidden);
    private static FlyingBladeShot.Stage Phase(FlyingBladeShot shot)=>(FlyingBladeShot.Stage)StageField.GetValue(shot);
    public override void Load(){if(!Main.dedServ)Main.OnPreDraw+=Capture;}
    public override void Unload()=>Main.OnPreDraw-=Capture;
    private void Capture(GameTime time)
    {
        string root=Environment.GetEnvironmentVariable("ZENITH_FLYING_CONTRACT_GPU");
        if(ran||string.IsNullOrWhiteSpace(root)||!Main.gameMenu||Main.menuMode!=0)return;
        ran=true;Directory.CreateDirectory(root);
        var device=Main.graphics.GraphicsDevice;
        var saved=device.GetRenderTargets();var viewport=device.Viewport;var screen=Main.screenPosition;
        int oldPlayer=Main.myPlayer,oldMode=Main.netMode,oldWidth=Main.screenWidth,oldHeight=Main.screenHeight;
        var oldPlayerZero=Main.player[0];
        var frames=new List<object>();var groups=new List<object>();bool passed=true;
        try
        {
            Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;Main.screenWidth=640;Main.screenHeight=400;
            var player=new Player{active=true,whoAmI=0};player.Center=new Vector2(80,200);Main.player[0]=player;player.ResetEffects();
            using var target=new RenderTarget2D(device,640,400);
            foreach(int hostType in new[]{ItemID.BloodButcherer,ItemID.BluePhaseblade})
            foreach(bool bright in new[]{false,true})
            foreach(float scale in new[]{1f,1.5f})
            {
                string group=$"{hostType}-{(bright?"bright":"dark")}-{(scale==1?"scale100":"fixed150")}";
                Main.instance.LoadItem(hostType);
                var host=new Item(hostType);
                var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;soul.Hosts[0]=host;
                // 沿用既有引擎检查的真实ModProjectile绑定方式，不向菜单弹幕池注入实战攻击。
                var p=new Projectile();p.SetDefaults(ModContent.ProjectileType<FlyingBladeShot>());
                p.active=true;p.owner=0;p.ai[0]=hostType;p.Center=new Vector2(300,200);p.velocity=new Vector2(12,0);p.damage=100;
                var shot=(FlyingBladeShot)p.ModProjectile;
                Vector2 birthCenter=p.Center;
                shot.OnSpawn(new SoulPrimarySpawn(player,soul,host,new FlyingBladeBirth(Vector2.Zero,false),new FlyingBladeFlight(600,scale)));
                bool birthContract=p.width==16&&p.height==16&&p.Center==birthCenter&&p.scale==scale&&shot.Flight.Scale==scale;
                // 反射只读实际阶段/退场年龄；从不写阶段、尺寸、透明度或退场计时。
                bool fly=false,rotate=false,back=false;
                int rotateFrames=0,returnFrames=0;
                void Image(string label,int age=-1)
                {
                    Vector2 center=p.Center;
                    var inside=new Rectangle((int)Math.Floor(center.X),(int)Math.Floor(center.Y),1,1);
                    var edge=new Rectangle((int)Math.Floor(center.X)+10,(int)Math.Floor(center.Y),1,1);
                    var outside=new Rectangle((int)Math.Floor(center.X)+20,(int)Math.Floor(center.Y),1,1);
                    bool collisionInside=shot.Colliding(p.Hitbox,inside)==true;
                    bool collisionEdge=shot.Colliding(p.Hitbox,edge)==true;
                    bool collisionOutside=shot.Colliding(p.Hitbox,outside)==true;
                    bool collisionContract=collisionInside&&!collisionOutside&&collisionEdge==(scale>1);
                    passed&=collisionContract&&p.width==16&&p.height==16&&p.scale==shot.Flight.Scale;
                    // 镜头追随而非移动弹体来排版，缩放前后世界Center保持同一语义。
                    Main.screenPosition=center-new Vector2(250,200);
                    device.SetRenderTarget(target);device.Clear(bright?new Color(145,158,165):new Color(15,20,30));
                    Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,Main.DefaultSamplerState,
                        DepthStencilState.None,Main.Rasterizer,null,Main.GameViewMatrix.TransformationMatrix);
                    if(p.active){Color white=Color.White;shot.PreDraw(ref white);}
                    Main.spriteBatch.End();device.SetRenderTarget(null);
                    string name=group+"-"+label+".png";
                    using(var file=File.Create(Path.Combine(root,name)))target.SaveAsPng(file,640,400);
                    string sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(root,name)))).ToLowerInvariant();
                    frames.Add(new{name,sha256,group,hostType,bright,fixedInputScale=scale,pScale=p.scale,flightScale=shot.Flight.Scale,
                        width=p.width,height=p.height,centerX=center.X,centerY=center.Y,stage=Phase(shot).ToString(),retireAge=age,
                        opacity=p.Opacity,active=p.active,canDamage=shot.CanDamage(),p.friendly,p.damage,
                        collisionInside,collisionEdge,collisionOutside,collisionContract});
                }
                for(int frame=1;frame<=200&&p.active&&!back;frame++)
                {
                    shot.AI();p.Center+=p.velocity;
                    var phase=Phase(shot);
                    if(phase==FlyingBladeShot.Stage.Fly&&frame==12){Image("fly");fly=true;}
                    if(phase==FlyingBladeShot.Stage.Rotate&&++rotateFrames==12){Image("rotate");rotate=true;}
                    if(phase==FlyingBladeShot.Stage.Return&&++returnFrames==6){Image("return");back=true;}
                }
                bool naturalStages=fly&&rotate&&back&&p.active;
                passed&=birthContract&&naturalStages;
                // 取消只走生产入口；本夹具不手写Opacity，不用绘图条件冒充生产停伤。
                shot.Retire();Image("retire-0",(int)AgeField.GetValue(shot));
                bool retiredSafe=shot.Retired&&shot.CanDamage()==false&&!p.friendly&&p.damage==0;
                float previousOpacity=p.Opacity;bool fade=true;
                for(int age=1;age<=8;age++)
                {
                    shot.AI();
                    if(p.active)p.Center+=p.velocity;
                    int actualAge=(int)AgeField.GetValue(shot);
                    Image("retire-"+age,actualAge);
                    retiredSafe&=shot.Retired&&shot.CanDamage()==false&&!p.friendly&&p.damage==0;
                    if(age<8)fade&=p.active&&actualAge==age&&p.Opacity<previousOpacity&&Math.Abs(p.Opacity-(1-age/8f))<.01f;
                    else fade&=!p.active&&actualAge==8;
                    previousOpacity=p.Opacity;
                }
                passed&=retiredSafe&&fade&&!p.active;
                groups.Add(new{group,hostType,bright,fixedInputScale=scale,birthContract,naturalStages,retiredSafe,fade,
                    finalActive=p.active,finalCanDamage=shot.CanDamage(),finalRetireAge=(int)AgeField.GetValue(shot)});
            }
            passed&=frames.Count==96&&groups.Count==8;
            Version version=ModLoader.GetMod("ZenithReborn").Version;
            File.WriteAllText(Path.Combine(root,"gpu.json"),JsonSerializer.Serialize(new{passed,actualGpu=true,
                actualProductionShot=true,productionPreDraw=true,fixedGpuInput=true,physicalPrefixTested=false,
                baselineRendererUnchanged=version==new Version(0,3,142),baselineReplayedInThisRun=false,expectedBaselineImages=45,
                images=frames.Count,frames,groups,worldCombatTested=false,multiplayerTested=false,
                testedPackageVersion=version.ToString(),
                testedPackageSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    File.ReadAllBytes(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")))).ToLowerInvariant()
            },new JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(root,"failure.txt"),ex.ToString());}
        finally
        {
            device.SetRenderTargets(saved);device.Viewport=viewport;Main.screenPosition=screen;
            Main.myPlayer=oldPlayer;Main.netMode=oldMode;Main.player[0]=oldPlayerZero;Main.screenWidth=oldWidth;Main.screenHeight=oldHeight;
        }
        Main.instance.Exit();
    }
}
