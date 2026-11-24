param([int]$TimeoutSec=180,[switch]$Surface,[switch]$EchoDamage,[switch]$FullModSet,[switch]$FormalSettings,[switch]$Original79,[switch]$CombatReview,[switch]$CompactCombatReview,[string]$RunLabel='',
    [ValidateSet('day','dusk','night','torch')][string]$LightPreset='day')
$ErrorActionPreference='Stop'
if($CombatReview -and ($Surface -or $EchoDamage -or $Original79)){throw '实战记录需要独立的当前版本世界场景'}
if($CompactCombatReview -and (-not $CombatReview -or $FormalSettings)){throw '窄屏实战记录需使用隔离画面设置'}
$taskRoot=Split-Path $PSScriptRoot -Parent
$loaderRoot='E:/SteamLibrary/steamapps/common/tModLoader'
$version=((Get-Content "$taskRoot/ZenithReborn/build.txt" | Where-Object {$_ -match '^version\s*='}) -split '=',2)[1].Trim()
if($Original79){$version='0.3.79-original'}
$profile=Join-Path $taskRoot "artifacts/soul-flight-world-profile-$version"
$output=Join-Path $taskRoot "artifacts/soul-flight-world-$version"
if($Surface){$profile+='-surface';$output+='-surface'}
if($EchoDamage){$profile+='-echo-damage';$output+='-echo-damage'}
if($FullModSet){$profile+='-full';$output+='-full'}
if($CombatReview){$profile+='-combat-review';$output+='-combat-review'}
if($CompactCombatReview){$profile+='-compact';$output+='-compact'}
if($LightPreset -ne 'day'){$profile+="-$LightPreset";$output+="-$LightPreset"}
if($RunLabel){if($RunLabel -notmatch '^[a-z0-9-]+$'){throw '隔离运行标签只允许小写字母、数字和连字符'};$profile+="-$RunLabel";$output+="-$RunLabel"}
New-Item -ItemType Directory -Force -Path "$profile/Mods","$profile/Players","$profile/Worlds",$output | Out-Null
# 只读复制旧隔离档，不读取或改写正式人物／世界。
foreach($kind in @('Players','Worlds')){
    Get-ChildItem -LiteralPath "$taskRoot/stage-one-playtest/tModLoader/$kind" -File |
        Where-Object {$_.BaseName -eq '测试' -and $_.Extension -in @('.plr','.tplr','.wld','.twld')} |
        Copy-Item -Destination "$profile/$kind"
}
foreach($name in @('ZenithReborn','ZenithPrototypeCheck')){
    $package=if($Original79 -and $name -eq 'ZenithReborn'){
        # 当前夹具按恢复的79接口编译；被测生产包直接使用收藏原件。
        "$taskRoot/artifacts/backups/20261025-131530/ZenithReborn.tmod"
    }else{"$taskRoot/build-profile/Mods/$name.tmod"}
    if($Original79 -and $name -eq 'ZenithReborn' -and
        (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant() -ne 'c7b88428525a192e5764de000e180be73184933a41a86bf61a3832bd1fecdad1'){
        throw '原始79收藏包哈希不符'
    }
    Copy-Item -LiteralPath $package -Destination "$profile/Mods/$name.tmod"
}
'["ZenithReborn","ZenithPrototypeCheck"]' | Set-Content -Encoding utf8 "$profile/Mods/enabled.json"
if($FullModSet){
    # 隔离档沿用单机既有测试组合，包路径与联机测试共用。
    . (Join-Path $PSScriptRoot 'isolated_tml_mod_set.ps1')
    $companions=Get-IsolatedTmlWorkshopPackages -LoaderRoot $loaderRoot
    foreach($path in $companions.Values){Copy-Item -LiteralPath $path -Destination "$profile/Mods/"}
    (@('ZenithReborn','ZenithPrototypeCheck')+@($companions.Keys))|ConvertTo-Json -AsArray|
        Set-Content -Encoding utf8 "$profile/Mods/enabled.json"
}
$displayWidth=if($CompactCombatReview){800}else{1280}
@{Language='zh-Hans';Fullscreen=$false;WindowBorderless=$false;DisplayWidth=$displayWidth;DisplayHeight=720;
  AutoSave=$false;AutoPause=$false;VolumeMusic=0;VolumeSound=0;VolumeAmbient=0;LightingMode=3;
  LastLaunchedVersion=279;LastLaunchedTModLoaderVersion='2026.8.3.0';SeenFirstLaunchModderWelcomeMessage=$true} |
    ConvertTo-Json | Set-Content -Encoding utf8 "$profile/config.json"
if($FormalSettings){
    # 只读复制正式画面设置与模组配置，隔离档保持静音、窗口化与禁止自动保存。
    $formalProfile=Join-Path $env:USERPROFILE 'Documents/My Games/Terraria/tModLoader'
    $settings=Get-Content "$formalProfile/config.json" -Raw | ConvertFrom-Json
    $settings.Fullscreen=$false;$settings.WindowBorderless=$false;$settings.AutoSave=$false
    $settings.AutoPause=$false
    $settings.VolumeMusic=0;$settings.VolumeSound=0;$settings.VolumeAmbient=0
    $settings | ConvertTo-Json -Depth 30 | Set-Content -Encoding utf8 "$profile/config.json"
    New-Item -ItemType Directory -Force -Path "$profile/ModConfigs" | Out-Null
    Get-ChildItem "$formalProfile/ModConfigs" -Filter '*.json' -File | Copy-Item -Destination "$profile/ModConfigs"
}
$env:ZENITH_COMBAT_REVIEW_WORLD=if($CombatReview){$output}else{''}
$env:ZENITH_SOUL_FLIGHT_WORLD=if($CombatReview){''}else{$output}
$env:ZENITH_WORLD_LIGHT_PRESET=$LightPreset
$env:ZENITH_SURFACE_WORLD=if($Surface){'1'}else{''}
$env:ZENITH_ECHO_DAMAGE_CHECK=if($EchoDamage){'1'}else{''}
$env:SDL_WINDOW_ACTIVATE_WHEN_SHOWN='0'
$dotnetPath='C:/Program Files/dotnet/dotnet.exe'
$arguments=@('tModLoader.dll','-nosteam','-tmlsavedirectory',('"{0}"' -f $profile))
if($CombatReview){
    $dotnetPath=Join-Path $loaderRoot 'dotnet/dotnet.exe'
    $isolatedWorkshop=Join-Path $profile 'isolated-workshop'
    New-Item -ItemType Directory -Force -Path "$isolatedWorkshop/content/1281930" | Out-Null
    $arguments+=@('-steamworkshopfolder',('"{0}"' -f $isolatedWorkshop))
}
$startedAt=[DateTime]::UtcNow
$process=Start-Process -FilePath $dotnetPath -ArgumentList $arguments `
    -WorkingDirectory $loaderRoot -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput "$output/stdout.log" -RedirectStandardError "$output/stderr.log"
Write-Output "主飞剑隔离世界夹具 PID $($process.Id)；输出 $output"
$process.WaitForExit($TimeoutSec*1000) | Out-Null
if(-not $process.HasExited){throw "夹具超时；保留客户端等待正常退出，不强制终止。"}
$report=Join-Path $output 'world.json'
if($CombatReview -and (Test-Path (Join-Path $output 'error.txt'))){Get-Content -LiteralPath (Join-Path $output 'error.txt');throw '实战记录场景失败'}
if(-not(Test-Path $report)){throw '未生成本轮世界验证结果，检查独立输出目录。'}
if((Get-Item $report).LastWriteTimeUtc -lt $startedAt){throw '结果属于旧回合，不能复用为本次通过。'}
$result=Get-Content $report -Raw | ConvertFrom-Json
if($CombatReview){
    $hash=(Get-FileHash -LiteralPath "$profile/Mods/ZenithReborn.tmod" -Algorithm SHA256).Hash
    if(-not $result.passed -or $result.samples.Count -ne 2 -or $result.testedPackageSha256 -ne $hash){throw '实战记录或受测包一致性未通过'}
    if($CompactCombatReview -and $result.viewport.width -gt 800){throw '实战记录客户端未采用窄屏设置'}
    if($FullModSet){
        foreach($dependency in $companions.Keys){
            if($dependency -notin $result.loadedMods){throw "同屏实战未实际加载 $dependency"}
        }
    }
    Write-Output "PASS：两场20秒记录和实际战斗提示通过；报告 $report"
    return
}
if(-not $result.passed){throw '三剑实际命中或返回未全部通过。'}
Write-Output '三把主飞剑真实AI、命中与返回通过；这是世界夹具，不是鼠标攻击或多人证据。'
