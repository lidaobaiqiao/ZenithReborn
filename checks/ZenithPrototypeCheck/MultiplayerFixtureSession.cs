using System.Security.Cryptography;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;

namespace ZenithPrototypeCheck;

// 多人夹具只读会话工具：连接、稳定魂身份、包摘要与真实后台缓冲截图；不拥有战斗场景。
internal sealed class MultiplayerFixtureSession
{
    public string Role=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_ROLE")??"";
    public string Output=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_OUTPUT")??"";
    public bool Enabled=>Role.Length>0&&Output.Length>0&&Main.SavePath.Contains("flying-mp-",StringComparison.OrdinalIgnoreCase);
    public bool Reconnect=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_RECONNECT")=="1";
    public bool FullModSet=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_FULL_MOD_SET")=="1";
    public string EntryName=>Reconnect?Role+"-reconnect-entry.txt":Role+"-entry.txt";
    public string SoulId(string role)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(Output)+"/"+role)))[..32].ToLowerInvariant();
    private string packageHash;
    public string PackageHash=>packageHash??=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")))).ToLowerInvariant();
    public void Connect(string prefix)
    {
        Directory.CreateDirectory(Output);Main.LoadPlayers();var file=Main.PlayerList.FirstOrDefault();
        if(file==null)throw new Exception("隔离玩家文件不存在");
        file.SetAsActive();Main.ActivePlayerFileData.Player.name=prefix+Role;Main.autoSave=false;
        string port=Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_PORT");
        Netplay.ListenPort=string.IsNullOrEmpty(port)?7795:int.Parse(port,System.Globalization.CultureInfo.InvariantCulture);
        Netplay.SetRemoteIP("127.0.0.1");
        Main.netMode=NetmodeID.MultiplayerClient;Main.menuMode=14;Netplay.StartTcpClient();
        File.WriteAllText(Path.Combine(Output,EntryName),"已由引擎请求TCP连接\n");
    }
    public void Capture(string name)
        => CaptureBackBuffer(Path.Combine(Output,name));

    internal static void CaptureBackBuffer(string path)
    {
        if(Main.dedServ||Main.gameMenu)throw new InvalidOperationException("当前端没有可捕获的游戏后台缓冲");
        var device=Main.graphics.GraphicsDevice;var size=device.PresentationParameters;
        var pixels=new Color[size.BackBufferWidth*size.BackBufferHeight];device.GetBackBufferData(pixels);
        using var texture=new Texture2D(device,size.BackBufferWidth,size.BackBufferHeight);texture.SetData(pixels);
        using var file=File.Create(path);texture.SaveAsPng(file,texture.Width,texture.Height);
    }
    public void Fail(Exception exception)
    {
        Directory.CreateDirectory(Output);File.WriteAllText(Path.Combine(Output,Reconnect?Role+"-reconnect-failure.txt":Role+"-failure.txt"),exception.ToString());
    }
}
