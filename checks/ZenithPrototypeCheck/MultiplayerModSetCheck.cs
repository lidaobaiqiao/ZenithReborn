using System.Security.Cryptography;
using System.Text.Json;
using Terraria;
using Terraria.ModLoader;

namespace ZenithPrototypeCheck;

// 记录每个真实进程实际加载的名字与版本，并核对隔离目录中的包字节。
public sealed class MultiplayerModSetCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session=new();
    private string stopRequest;
    private sealed record ExpectedPackage(string Name,string Sha256);
    private sealed record ExpectedSet(ExpectedPackage[] Packages,ExpectedPackage[] Configs);
    private sealed record LoadedPackage(string Name,string Version,string Side,string Sha256);

    public override bool IsLoadingEnabled(Mod mod)=>Environment.GetEnvironmentVariable("ZENITH_FLYING_MP_FULL_MOD_SET")=="1";

    public override void PostSetupContent()
    {
        if(!session.Enabled)return;
        try
        {
            string manifest=Path.Combine(session.Output,"mod-set-expected.json");
            var expected=JsonSerializer.Deserialize<ExpectedSet>(File.ReadAllText(manifest),
                new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            var runtime=ModLoader.Mods.Where(mod=>mod.Name!="ModLoader").ToDictionary(mod=>mod.Name,StringComparer.Ordinal);
            var expectedNames=expected.Packages.Select(package=>package.Name).Order(StringComparer.Ordinal).ToArray();
            var loadedNames=runtime.Keys.Order(StringComparer.Ordinal).ToArray();
            var packages=expected.Packages.Select(package=>
            {
                runtime.TryGetValue(package.Name,out var mod);
                return (Expected:package,Observed:new LoadedPackage(package.Name,mod?.Version.ToString(),mod?.Side.ToString(),
                    Hash(Path.Combine(Main.SavePath,"Mods",package.Name+".tmod"))));
            }).ToArray();
            var configs=expected.Configs.Select(config=>new{config.Name,expected=config.Sha256,
                actual=Hash(Path.Combine(Main.SavePath,"ModConfigs",config.Name))}).ToArray();
            bool passed=expectedNames.SequenceEqual(loadedNames)&&packages.All(package=>package.Expected.Sha256==package.Observed.Sha256);
            string role=session.Reconnect?session.Role+"-reconnect":session.Role;
            File.WriteAllText(Path.Combine(session.Output,$"mod-set-{role}.json"),JsonSerializer.Serialize(new{
                passed,role,dedicatedServer=Main.dedServ,expectedNames,loadedNames,packages=packages.Select(package=>package.Observed).ToArray(),
                configs,configsMatchStaged=configs.All(config=>config.actual==config.expected)},
                new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true}));
            if(!passed)throw new InvalidOperationException("实际运行的模组名册或本地包摘要与隔离清单不符");
            if(Main.dedServ)
            {
                stopRequest=Path.Combine(session.Output,"server-stop.request");
                Main.OnTickForThirdPartySoftwareOnly+=StopOnRequest;
            }
        }
        catch(Exception error){session.Fail(error);throw;}
    }

    private void StopOnRequest()
    {
        // 无玩家时世界更新可能暂停，专服循环仍调用该钩子。
        if(!File.Exists(stopRequest))return;
        Main.OnTickForThirdPartySoftwareOnly-=StopOnRequest;
        Netplay.SaveOnServerExit=false;
        Netplay.Disconnect=true;
    }

    public override void Unload()=>Main.OnTickForThirdPartySoftwareOnly-=StopOnRequest;

    private static string Hash(string path)
    {
        if(!File.Exists(path))return "";
        using var file=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
    }
}
