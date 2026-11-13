param([string]$Name='final',[switch]$BossUnlocks,[switch]$ArmoryInteraction)
$ErrorActionPreference='Stop'
if($BossUnlocks -and $ArmoryInteraction){throw '请选择一种针对性的界面检查'}
$taskRoot=Split-Path $PSScriptRoot -Parent
$version=((Get-Content "$taskRoot/ZenithReborn/build.txt" | Where-Object {$_ -match '^version\s*='}) -split '=',2)[1].Trim()
$uiProfile=Join-Path $taskRoot "artifacts/information-ui-profile-$Name"
$output=Join-Path $taskRoot "artifacts/information-ui-$version/$Name"
New-Item -ItemType Directory -Force -Path "$uiProfile/Mods",$output | Out-Null
# 同名复跑必须清除旧完成标记，避免启动后立即误读旧报告并结束新客户端。
foreach($marker in @('gpu.json','failure.txt'))
{
    $markerPath=Join-Path $output $marker
    if(Test-Path -LiteralPath $markerPath){Remove-Item -LiteralPath $markerPath -Force}
}
foreach($mod in @('ZenithReborn','ZenithPrototypeCheck'))
{Copy-Item -LiteralPath "$taskRoot/build-profile/Mods/$mod.tmod" -Destination "$uiProfile/Mods/$mod.tmod"}
$expectedPackageHash=(Get-FileHash -LiteralPath "$uiProfile/Mods/ZenithReborn.tmod" -Algorithm SHA256).Hash.ToLowerInvariant()
'["ZenithReborn","ZenithPrototypeCheck"]' | Set-Content -Encoding utf8 -LiteralPath "$uiProfile/Mods/enabled.json"
@{Language='zh-Hans';Fullscreen=$false;WindowBorderless=$false;DisplayWidth=1440;DisplayHeight=900;UIScale=1;
VolumeMusic=0;VolumeSound=0;VolumeAmbient=0;AutoSave=$false;LastLaunchedVersion=279;LastLaunchedTModLoaderVersion='2026.8.3.0';SeenFirstLaunchModderWelcomeMessage=$true} |
ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath "$uiProfile/config.json"
$isolatedWorkshop=Join-Path $uiProfile 'isolated-workshop'
New-Item -ItemType Directory -Force -Path "$isolatedWorkshop/content/1281930" | Out-Null
$env:ZENITH_INFORMATION_GPU=$output
$env:ZENITH_BOSS_UNLOCKS_GPU=if($BossUnlocks){'1'}else{'0'}
$env:ZENITH_ARMORY_INTERACTION_GPU=if($ArmoryInteraction){'1'}else{'0'}
$env:SDL_WINDOW_ACTIVATE_WHEN_SHOWN='0'
$uiProcess=Start-Process -FilePath 'C:/Program Files/dotnet/dotnet.exe' -ArgumentList @('tModLoader.dll','-nosteam','-steamworkshopfolder',('"{0}"' -f $isolatedWorkshop),'-tmlsavedirectory',('"{0}"' -f $uiProfile)) -WorkingDirectory 'E:/SteamLibrary/steamapps/common/tModLoader' -WindowStyle Hidden -PassThru -RedirectStandardOutput "$output/client-stdout.log" -RedirectStandardError "$output/client-stderr.log"
$uiProcess.Id | Set-Content -LiteralPath "$output/client.pid"
Write-Output "Production information UI capture started: PID $($uiProcess.Id); output: $output"
# 仅向本脚本启动的隔离客户端请求正常关闭；即使退出处理卡住也不强杀游戏。
$captureDeadline=[DateTime]::UtcNow.AddSeconds(90)
while(-not(Test-Path -LiteralPath "$output/gpu.json") -and -not(Test-Path -LiteralPath "$output/failure.txt") -and -not $uiProcess.HasExited -and [DateTime]::UtcNow -lt $captureDeadline)
{Start-Sleep -Milliseconds 250}
if(-not $uiProcess.HasExited)
{
    $null=$uiProcess.CloseMainWindow()
    if(-not $uiProcess.WaitForExit(5000)){throw "隔离图形客户端尚未正常退出，保留进程 $($uiProcess.Id)，不强制终止。"}
}
if(Test-Path -LiteralPath "$output/failure.txt"){Get-Content -LiteralPath "$output/failure.txt";throw '信息页绘制失败'}
if(-not(Test-Path -LiteralPath "$output/gpu.json")){throw '信息页绘制超时或未生成报告'}
$captureReport=Get-Content -LiteralPath "$output/gpu.json" -Raw -Encoding UTF8 | ConvertFrom-Json
if(-not $captureReport.passed){throw '信息页绘制或模拟输入检查未通过'}
if($captureReport.testedPackageSha256 -ne $expectedPackageHash){throw '图形报告没有绑定本次复制的模组包'}
Write-Output 'Production UI capture passed; isolated client cleaned up.'
