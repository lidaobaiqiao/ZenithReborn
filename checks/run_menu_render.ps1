param([ValidateSet('Information','Flying','FlyingContracts')][string]$Kind='Information',[string]$Name='final',[switch]$BossUnlocks,[switch]$ArmoryInteraction,[switch]$LivingArmament)
$ErrorActionPreference='Stop'
if(($BossUnlocks -and $ArmoryInteraction) -or ($Kind -ne 'Information' -and ($BossUnlocks -or $ArmoryInteraction -or $LivingArmament))){throw '绘制模式与专项不匹配'}
if($LivingArmament -and ($BossUnlocks -or $ArmoryInteraction)){throw '剑灵绘制专项必须独立运行'}
$taskRoot=Split-Path $PSScriptRoot -Parent
$loaderRoot='E:/SteamLibrary/steamapps/common/tModLoader'
$version=((Get-Content "$taskRoot/ZenithReborn/build.txt"|Where-Object {$_ -match '^version\s*='}) -split '=',2)[1].Trim()
$prefix=switch($Kind){Information{'information-ui'} Flying{'flying-blade-render'} FlyingContracts{'flying-contract-render'}}
$profile=Join-Path $taskRoot "artifacts/menu-render-$Kind-$Name-profile"
$output=Join-Path $taskRoot "artifacts/$prefix-$version/$Name"
New-Item -ItemType Directory -Force -Path "$profile/Mods",$output|Out-Null
foreach($marker in @('gpu.json','failure.txt')){
    $path=Join-Path $output $marker
    if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path -Force}
}
$packageRoot=if($LivingArmament){Join-Path $taskRoot 'living-armament-profile'}else{Join-Path $taskRoot 'build-profile'}
foreach($mod in @('ZenithReborn','ZenithPrototypeCheck')){Copy-Item -LiteralPath "$packageRoot/Mods/$mod.tmod" -Destination "$profile/Mods/$mod.tmod"}
$hash=(Get-FileHash -LiteralPath "$profile/Mods/ZenithReborn.tmod" -Algorithm SHA256).Hash.ToLowerInvariant()
'["ZenithReborn","ZenithPrototypeCheck"]'|Set-Content -Encoding utf8 -LiteralPath "$profile/Mods/enabled.json"
@{Language='zh-Hans';Fullscreen=$false;WindowBorderless=$false;DisplayWidth=1440;DisplayHeight=900;UIScale=1;
VolumeMusic=0;VolumeSound=0;VolumeAmbient=0;AutoSave=$false;LastLaunchedVersion=279;LastLaunchedTModLoaderVersion='2026.9.3.1';SeenFirstLaunchModderWelcomeMessage=$true}|
ConvertTo-Json|Set-Content -Encoding utf8 -LiteralPath "$profile/config.json"
$workshop=Join-Path $profile 'isolated-workshop'
New-Item -ItemType Directory -Force -Path "$workshop/content/1281930"|Out-Null
# 三种菜单回放互斥，避免另一入口先退出而本入口没有执行；不加载正式人物或世界。
$env:ZENITH_INFORMATION_GPU='';$env:ZENITH_FLYING_BLADE_GPU='';$env:ZENITH_FLYING_CONTRACT_GPU='';$env:ZENITH_CHECK_REPORT='';$env:ZENITH_LIVING_UI_GPU=''
switch($Kind){Information{$env:ZENITH_INFORMATION_GPU=$output} Flying{$env:ZENITH_FLYING_BLADE_GPU=$output} FlyingContracts{$env:ZENITH_FLYING_CONTRACT_GPU=$output}}
$env:ZENITH_BOSS_UNLOCKS_GPU=if($BossUnlocks){'1'}else{'0'}
$env:ZENITH_ARMORY_INTERACTION_GPU=if($ArmoryInteraction){'1'}else{'0'}
$env:ZENITH_LIVING_UI_GPU=if($LivingArmament){'1'}else{'0'}
$env:SDL_WINDOW_ACTIVATE_WHEN_SHOWN='0'
$process=Start-Process -FilePath "$loaderRoot/dotnet/dotnet.exe" -ArgumentList @('tModLoader.dll','-nosteam','-steamworkshopfolder',('"{0}"' -f $workshop),'-tmlsavedirectory',('"{0}"' -f $profile)) -WorkingDirectory $loaderRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput "$output/client-stdout.log" -RedirectStandardError "$output/client-stderr.log"
$process.Id|Set-Content -LiteralPath "$output/client.pid"
Write-Output "Menu render $Kind started: PID $($process.Id); output: $output"
$deadline=[DateTime]::UtcNow.AddSeconds(90)
while(-not(Test-Path -LiteralPath "$output/gpu.json") -and -not(Test-Path -LiteralPath "$output/failure.txt") -and -not $process.HasExited -and [DateTime]::UtcNow -lt $deadline){Start-Sleep -Milliseconds 250}
if(-not $process.HasExited){
    $null=$process.CloseMainWindow()
    if(-not $process.WaitForExit(5000)){throw "隔离绘制客户端未正常退出，保留PID $($process.Id)，不强杀"}
}
if(Test-Path -LiteralPath "$output/failure.txt"){Get-Content -LiteralPath "$output/failure.txt";throw '生产绘制回放失败'}
if(-not(Test-Path -LiteralPath "$output/gpu.json")){throw '绘制回放没有报告'}
$report=Get-Content -LiteralPath "$output/gpu.json" -Raw -Encoding UTF8|ConvertFrom-Json
if($Kind -eq 'Flying'){
    if(-not $report.actualGpu -or -not $report.productionVisualHelpers -or $report.images -ne 45 -or
       -not $report.impact.passed -or $report.impact.images -ne 6 -or -not $report.markBurst.passed -or
       $report.markBurst.images -ne 8 -or $report.packageSha256 -ne $hash){throw '飞刃回放、命中、印记专项或包绑定失败'}
}elseif(-not $report.passed -or $report.testedPackageSha256 -ne $hash){throw '生产绘制或包绑定未通过'}
Write-Output "PASS: $Kind production render and normal client exit; package $hash"
