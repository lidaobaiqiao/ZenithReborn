param([switch]$EchoOre,[switch]$InformationUi,[switch]$Glass,[switch]$PrehardOre,[switch]$Journey,[switch]$WeaponSpecial,[switch]$FlyingBirth,[switch]$EarlySwordNative,[switch]$EarlySword,[switch]$CavernSword,[switch]$FlyingContracts,[switch]$MainlineSword,[switch]$UseExistingPackages,[switch]$ReproducibleBuild)
$ErrorActionPreference = 'Stop'
if($UseExistingPackages -and $ReproducibleBuild){throw '请选择复用现有包或重新执行可复现构建'}
$taskRoot = Split-Path $PSScriptRoot -Parent
# tModLoader 安装路径可按机器覆盖，优先级：环境变量 ZENITH_TML_ROOT > 仓库根 local.props 的 TmlRoot > 默认值。
# local.props 是本机配置文件（不入库），这样第二个开发者换机器时不用改被 git 跟踪的脚本。
$loaderRoot = $env:ZENITH_TML_ROOT
if (-not $loaderRoot) {
    $localProps = Join-Path $taskRoot 'local.props'
    if (Test-Path -LiteralPath $localProps) {
        try {
            [xml]$localPropsXml = Get-Content -LiteralPath $localProps -Raw
        } catch {
            throw "读取 local.props 失败：$localProps。请确认它是格式正确的 XML（需要 <Project><PropertyGroup><TmlRoot>...</TmlRoot></PropertyGroup></Project>）。$($_.Exception.Message)"
        }
        # PropertyGroup 与 TmlRoot 都可能是数组：跳过空项后取**最后**一个，与 MSBuild「同名属性后者覆盖前者」的语义保持一致。
        # 取值必须 Trim：XML 里换行缩进会带进空白，直接当路径用会报"名为 '\n  D' 的驱动器不存在"。
        $tmlRootValue = @($localPropsXml.Project.PropertyGroup) | ForEach-Object { $_.TmlRoot } | Where-Object { $_ } | Select-Object -Last 1
        if ($tmlRootValue) {
            $loaderRoot = ([string]$tmlRootValue).Trim()
        } else {
            Write-Warning "local.props 未设置 TmlRoot，回退默认路径：$localProps"
        }
    }
}
if (-not $loaderRoot) { $loaderRoot = 'E:/SteamLibrary/steamapps/common/tModLoader' }
$dotnet = Join-Path $loaderRoot 'dotnet/dotnet.exe'
$testProfile = Join-Path $taskRoot 'wood-check-profile'
$nativePackages=@{}
New-Item -ItemType Directory -Force -Path "$testProfile/Mods", "$taskRoot/artifacts" | Out-Null
$isolatedWorkshop=Join-Path $testProfile 'IsolatedWorkshop'
New-Item -ItemType Directory -Force -Path "$isolatedWorkshop/content/1281930" | Out-Null
# 只编译项目自有着色器；微软编译器只在开发时使用，不新增玩家依赖。
$python=Join-Path $env:USERPROFILE '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'
if(-not(Test-Path $python)){$python=(Get-Command python -ErrorAction Stop).Source}
# 地图新鲜度：只提示不阻断（提交时由 pre-commit 钩子强制），避免改代码期间反复卡回归。
& $python "$taskRoot/checks/map_freshness.py" *> "$taskRoot/artifacts/map-freshness.log"
if($LASTEXITCODE -ne 0){Write-Warning '代码地图落后于源码：细节见 artifacts/map-freshness.log，提交前必须修（pre-commit 会拦）'}
# 资产完整性先跑：服务端夹具不加载图形资产，新增 Mod 类型缺同名 png 或缺 Texture override 只会在客户端崩溃。
& $python "$taskRoot/checks/check_mod_assets.py"
if($LASTEXITCODE -ne 0){throw '资产完整性检查失败：新增 Mod 类型必须有同名 png 或显式 Texture override'}
& $python "$taskRoot/checks/build_ink_charset.py" --check
if($LASTEXITCODE -ne 0){throw '剑宿字形检查失败：重新生成分字集并烘焙图集'}
& $python "$taskRoot/checks/emit_glass_preset.py" *> "$taskRoot/artifacts/glass-preset-build.log"
if($LASTEXITCODE -ne 0){Get-Content "$taskRoot/artifacts/glass-preset-build.log";throw '制作端玻璃预设生成失败'}
& $python "$taskRoot/checks/compile_effects.py" *> "$taskRoot/artifacts/own-effect-build.log"
if($LASTEXITCODE -ne 0){Get-Content "$taskRoot/artifacts/own-effect-build.log";throw '自有着色器编译失败'}
foreach ($name in @('ZenithReborn', 'ZenithPrototypeCheck')) {
    $source = if ($name -eq 'ZenithReborn') { "$taskRoot/ZenithReborn" } else { "$taskRoot/checks/ZenithPrototypeCheck" }
    if ($name -eq 'ZenithReborn' -and $ReproducibleBuild) {
        $work=Join-Path $taskRoot ('artifacts/reproducible-build-'+[Guid]::NewGuid().ToString('N'))
        & $python "$taskRoot/checks/reproducible_build.py" --source-root $taskRoot --work-dir $work --tml-root $loaderRoot *> "$taskRoot/artifacts/ZenithReborn-wood-pack.log"
        if($LASTEXITCODE -ne 0){Get-Content "$taskRoot/artifacts/ZenithReborn-wood-pack.log";throw '可复现生产包构建失败'}
        New-Item -ItemType Directory -Force -Path "$taskRoot/build-profile/Mods"|Out-Null
        Copy-Item -LiteralPath "$work/ZenithReborn.tmod" -Destination "$taskRoot/build-profile/Mods/ZenithReborn.tmod"
        $reproducibleReceipt=Join-Path $work 'reproducible-build.json'
    } elseif (-not $UseExistingPackages) {
        Push-Location $loaderRoot
        try {
            # 直接使用游戏自带编译器，避开本机已损坏的独立NuGet还原；不复用旧DLL。
            & $dotnet ./tModLoader.dll -server -build $source -tmlsavedirectory "$taskRoot/build-profile" *> "$taskRoot/artifacts/$name-wood-pack.log"
            if ($LASTEXITCODE -ne 0) { Get-Content "$taskRoot/artifacts/$name-wood-pack.log"; throw "Packaging failed: $name" }
        } finally { Pop-Location }
    } elseif (-not (Test-Path -LiteralPath "$taskRoot/build-profile/Mods/$name.tmod")) {
        throw "缺少待复验的原生包：$name"
    }
    Copy-Item -LiteralPath "$taskRoot/build-profile/Mods/$name.tmod" -Destination "$testProfile/Mods/$name.tmod"
    $nativePackages[$name]=@{sha256=(Get-FileHash "$testProfile/Mods/$name.tmod" -Algorithm SHA256).Hash.ToLowerInvariant()}
}
'["ZenithReborn","ZenithPrototypeCheck"]' | Set-Content -Encoding utf8 -LiteralPath "$testProfile/Mods/enabled.json"
$env:ZENITH_WOOD = '1'
$env:ZENITH_WEAPON_SPECIAL = if($WeaponSpecial){'1'}else{'0'}
$env:ZENITH_FLYING_BIRTH = if($FlyingBirth){'1'}else{'0'}
$env:ZENITH_EARLY_SWORD_NATIVE = if($EarlySwordNative){'1'}else{'0'}
$env:ZENITH_EARLY_SWORD = if($EarlySword){'1'}else{'0'}
$env:ZENITH_CAVERN_SWORD = if($CavernSword){'1'}else{'0'}
$env:ZENITH_FLYING_CONTRACTS = if($FlyingContracts){'1'}else{'0'}
$env:ZENITH_MAINLINE_SWORD = if($MainlineSword){'1'}else{'0'}
$env:ZENITH_JOURNEY = if($Journey){'1'}else{'0'}
$env:ZENITH_PREHARD_ORE = if($PrehardOre){'1'}else{'0'}
$env:ZENITH_ECHO_ORE = if($EchoOre){'1'}else{'0'}
$env:ZENITH_INFORMATION_UI = if($InformationUi){'1'}else{'0'}
$env:ZENITH_GLASS = if($Glass){'1'}else{'0'}
$env:ZENITH_CHECK_REPORT = "$taskRoot/artifacts/wood-check.txt"
Push-Location $loaderRoot
try {
    & $dotnet ./tModLoader.dll -server -nosteam -steamworkshopfolder $isolatedWorkshop -tmlsavedirectory $testProfile *> "$taskRoot/artifacts/wood-load.log"
    $result = $LASTEXITCODE
} finally { Pop-Location }
# 全量标记：-Glass/-InformationUi/-EchoOre/-PrehardOre 小套件走 Check.cs 前置分支，
# 输出同样是 "PASS: N focused checks"，package_install.py 只看前缀分不出来。
# 所以只在真正没带小套件开关时，往报告里补人读标注和机器标记；两处都必须配套修改。
$reportPath = "$taskRoot/artifacts/wood-check.txt"
$fullSuite = -not ($EchoOre -or $InformationUi -or $Glass -or $PrehardOre -or $Journey -or $WeaponSpecial -or $FlyingBirth -or $EarlySwordNative -or $EarlySword -or $CavernSword -or $FlyingContracts -or $MainlineSword)
if ($result -eq 0 -and $fullSuite) {
    if (-not (Test-Path -LiteralPath $reportPath)) { throw '全量回归已成功但未产出报告 artifacts/wood-check.txt' }
    $reportText = (Get-Content -LiteralPath $reportPath -Raw).TrimEnd()
    if ($reportText -notmatch '^PASS: \d+ focused checks') {
        throw "全量回归报告首行格式异常，拒绝写全量标记：$($reportText.Substring(0, [Math]::Min(80, $reportText.Length)))"
    }
    $reportText = $reportText -replace '^(PASS: \d+ focused checks)', '$1 [suite=full ZENITH_WOOD]'
    Set-Content -LiteralPath $reportPath -Value ($reportText + "`nSUITE=ZENITH_WOOD`n") -Encoding utf8 -NoNewline
}
# 打印最终报告：全量跑法这里能看到 [suite=full ZENITH_WOOD] 与 SUITE=ZENITH_WOOD 两处标记。
if (Test-Path -LiteralPath $reportPath) { Get-Content -LiteralPath $reportPath } else { Write-Output "本轮未产出报告：$reportPath" }
# 回归结果绑定实际加载的包；失败时也要落盘 passed=false，不能让上一轮的成功记录冒充本次通过。
$buildReport=@{compiler='tModLoader native';buildPerformed=(-not $UseExistingPackages);packages=$nativePackages;passed=($result -eq 0)}
if($ReproducibleBuild){$buildReport.compiler='.NET SDK deterministic plus tModLoader packaging';$buildReport.reproducibleReceipt=$reproducibleReceipt}
$buildReport | ConvertTo-Json -Depth 5 |
    Set-Content -Encoding utf8 "$taskRoot/artifacts/native-build-check.json"
if ($result -ne 0) { throw 'Isolated wood checks failed; see artifacts/wood-load.log' }
