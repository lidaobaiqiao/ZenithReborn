param([int]$TimeoutSec=240,[string]$RunRoot='', [switch]$PrepareOnly,[switch]$ExternalServer,[switch]$Mixed,[switch]$PrehardOre,[switch]$WoodSpecial,[switch]$BirthCurse,[switch]$EarlySword,[switch]$CavernSword,[switch]$FlyingContracts)
$ErrorActionPreference='Stop'
if($FlyingContracts -and ($PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword -or $CavernSword)){throw '飞刃合同场景独立运行'}
if($CavernSword -and ($PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword)){throw '双剑场景独立运行'}
if($EarlySword -and ($PrehardOre -or $WoodSpecial -or $BirthCurse)){throw '四剑场景独立运行，不能合并旧专项'}
if($BirthCurse){$WoodSpecial=$true}
if($PrehardOre -and $WoodSpecial){throw '请选择一种专项组合'}
if($PrehardOre -or $WoodSpecial){$Mixed=$true}
$taskRoot=Split-Path $PSScriptRoot -Parent
$loaderRoot='E:/SteamLibrary/steamapps/common/tModLoader'
if(-not $RunRoot){$RunRoot=Join-Path $taskRoot ('artifacts/flying-mp-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))}
$runRoot=[IO.Path]::GetFullPath($RunRoot)
if(-not $runRoot.StartsWith([IO.Path]::GetFullPath((Join-Path $taskRoot 'artifacts/flying-mp-')),[StringComparison]::OrdinalIgnoreCase)){throw '联机夹具只允许专属 artifacts/flying-mp- 目录'}
New-Item -ItemType Directory -Force -Path $runRoot | Out-Null
# 固定空工坊目录，隔离测试不访问 Steam 客户端 API，也不扫描正式订阅模组。
$isolatedWorkshop=Join-Path $runRoot 'isolated-workshop'
New-Item -ItemType Directory -Force -Path "$isolatedWorkshop/content/1281930" | Out-Null
$profiles=@{}
foreach($role in @('server','owner','observer')){
    $profile=Join-Path $runRoot ('flying-mp-'+$role+'-profile');$profiles[$role]=$profile
    if($ExternalServer){continue}
    New-Item -ItemType Directory -Force -Path "$profile/Mods","$profile/Players","$profile/Worlds" | Out-Null
    foreach($name in @('ZenithReborn','ZenithPrototypeCheck')){
        Copy-Item -LiteralPath "$taskRoot/flying-blade-profile/Mods/$name.tmod" -Destination "$profile/Mods/$name.tmod"
    }
    '["ZenithReborn","ZenithPrototypeCheck"]' | Set-Content -Encoding utf8 "$profile/Mods/enabled.json"
    foreach($kind in @('Players','Worlds')){
        Get-ChildItem -LiteralPath "$taskRoot/stage-one-playtest/tModLoader/$kind" -File |
            Where-Object {$_.BaseName -eq '测试' -and $_.Extension -in @('.plr','.tplr','.wld','.twld')} |
            Copy-Item -Destination "$profile/$kind"
    }
    @{Language='zh-Hans';Fullscreen=$false;WindowBorderless=$false;DisplayWidth=960;DisplayHeight=720;
      AutoSave=$false;AutoPause=$false;VolumeMusic=0;VolumeSound=0;VolumeAmbient=0;
      LastLaunchedVersion=279;LastLaunchedTModLoaderVersion='2026.9.3.1';SeenFirstLaunchModderWelcomeMessage=$true} |
      ConvertTo-Json | Set-Content -Encoding utf8 "$profile/config.json"
}
$serverConfig=Join-Path $runRoot 'serverconfig.txt'
if(-not $ExternalServer){
    @("world=$($profiles.server)/Worlds/测试.wld",'port=7795','maxplayers=4','upnp=0','secure=1') | Set-Content -Encoding utf8 $serverConfig
}
if($PrepareOnly){Write-Output $runRoot;return}
# 服务器通过可写标准输入正常执行 exit-nosave；客户端由夹具的 Game.Exit 正常退出。
$startInfo=[Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName=Join-Path $loaderRoot 'dotnet/dotnet.exe';$startInfo.WorkingDirectory=$loaderRoot
$startInfo.UseShellExecute=$false;$startInfo.CreateNoWindow=$true;$startInfo.WindowStyle='Hidden';$startInfo.RedirectStandardInput=$true
foreach($arg in @('tModLoader.dll','-server','-nosteam','-steamworkshopfolder',$isolatedWorkshop,'-config',$serverConfig,'-ip','127.0.0.1','-tmlsavedirectory',$profiles.server)){$startInfo.ArgumentList.Add($arg)}
$startInfo.Environment['ZENITH_FLYING_MP_ROLE']='server';$startInfo.Environment['ZENITH_FLYING_MP_OUTPUT']=$runRoot
$startInfo.Environment['ZENITH_FLYING_MP_MIXED']=if($Mixed){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_PREHARD']=if($PrehardOre){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_WOOD_SPECIAL']=if($WoodSpecial){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_BIRTH_CURSE']=if($BirthCurse){'1'}else{'0'}
$startInfo.Environment['ZENITH_EARLY_SWORD_MP']=if($EarlySword){'1'}else{'0'}
$startInfo.Environment['ZENITH_CAVERN_SWORD_MP']=if($CavernSword){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_CONTRACTS_MP']=if($FlyingContracts){'1'}else{'0'}
$startInfo.Environment.Remove('ZENITH_CHECK_REPORT')|Out-Null
$server=if($ExternalServer){$null}else{[Diagnostics.Process]::Start($startInfo)}
$clients=@()
try{
    # 没有玩家时专服可能暂停世界更新，不能等待世界更新钩子写出的报告再连接。
    $readyEnd=[DateTime]::UtcNow.AddSeconds(90);$listening=$false
    while([DateTime]::UtcNow -lt $readyEnd -and ($null -eq $server -or -not $server.HasExited)){
        $probe=[Net.Sockets.TcpClient]::new()
        try{if($probe.ConnectAsync('127.0.0.1',7795).Wait(250) -and $probe.Connected){$listening=$true;break}}catch{}finally{$probe.Dispose()}
        Start-Sleep -Milliseconds 500
    }
    if(-not $listening){throw '专用服务器未开始监听，客户端尚未启动。'}
    foreach($role in @('owner','observer')){
        $env:ZENITH_FLYING_MP_ROLE=$role;$env:ZENITH_FLYING_MP_OUTPUT=$runRoot;$env:SDL_WINDOW_ACTIVATE_WHEN_SHOWN='0'
        $env:ZENITH_CHECK_REPORT=''
        $env:ZENITH_FLYING_MP_MIXED=if($Mixed){'1'}else{'0'}
        $env:ZENITH_FLYING_MP_PREHARD=if($PrehardOre){'1'}else{'0'}
        $env:ZENITH_FLYING_MP_WOOD_SPECIAL=if($WoodSpecial){'1'}else{'0'}
        $env:ZENITH_FLYING_MP_BIRTH_CURSE=if($BirthCurse){'1'}else{'0'}
        $env:ZENITH_EARLY_SWORD_MP=if($EarlySword){'1'}else{'0'}
        $env:ZENITH_CAVERN_SWORD_MP=if($CavernSword){'1'}else{'0'}
        $env:ZENITH_FLYING_CONTRACTS_MP=if($FlyingContracts){'1'}else{'0'}
        $clients+=Start-Process -FilePath "$loaderRoot/dotnet/dotnet.exe" -WorkingDirectory $loaderRoot -WindowStyle Hidden -PassThru `
            -ArgumentList @('tModLoader.dll','-nosteam','-steamworkshopfolder',('"{0}"' -f $isolatedWorkshop),'-tmlsavedirectory',('"{0}"' -f $profiles[$role])) `
            -RedirectStandardOutput "$runRoot/$role-stdout.log" -RedirectStandardError "$runRoot/$role-stderr.log"
        # 两个图形进程同时初始化音频/Steam时可能有一端在进入引擎日志前退出，按入场请求串行启动。
        $entryEnd=[DateTime]::UtcNow.AddSeconds(60)
        while([DateTime]::UtcNow -lt $entryEnd -and -not $clients[-1].HasExited -and -not (Test-Path -LiteralPath "$runRoot/$role-entry.txt")){
            Start-Sleep -Milliseconds 250
        }
        if($clients[-1].HasExited){throw "$role 客户端提前退出：$($clients[-1].ExitCode)"}
    }
    Write-Output "真实联机夹具已启动：server=$($server.Id)，clients=$($clients.Id -join ',')；输出 $runRoot"
    @{server=$server.Id;clients=@($clients.Id);output=$runRoot}|ConvertTo-Json|Set-Content -Encoding utf8 "$runRoot/processes.json"
    $end=[DateTime]::UtcNow.AddSeconds($TimeoutSec)
    while([DateTime]::UtcNow -lt $end){
        $completed=0
        foreach($role in @('owner','observer')){
            $path=Join-Path $runRoot ($role+'.json')
            if(Test-Path -LiteralPath $path){
                try{$record=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json;if($record.state -eq 'completed'){$completed++}}catch{}
            }
        }
        if($completed -eq 2){break}
        if(Get-ChildItem -LiteralPath $runRoot -Filter '*-failure.txt' -File){break}
        Start-Sleep -Milliseconds 500
    }
    $records=@{}
    foreach($role in @('server','owner','observer')){
        $path=Join-Path $runRoot ($role+'.json')
        if(Test-Path -LiteralPath $path){$records[$role]=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json}
    }
    $passed=$records.Count -eq 3 -and $records.server.passed -and $records.owner.passed -and $records.observer.passed
    if($EarlySword -or $CavernSword -or $FlyingContracts){$passed=$passed -and $records.server.state -eq 'completed' -and $records.owner.state -eq 'completed' -and $records.observer.state -eq 'completed'}
    @{passed=$passed;actualDedicatedServer=$true;actualClients=2;records=$records;naturalGameplayTested=$false} |
        ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 "$runRoot/multiplayer.json"
    if(-not $passed){throw "联机验收未通过，详见 $runRoot；不会强制结束游戏进程。"}
    if($FlyingContracts){Write-Output 'PASS：飞刃五合同真实三端场景完成。'}elseif($CavernSword){Write-Output 'PASS：双剑自身/支援四阶段真实三端完成。'}elseif($EarlySword){Write-Output 'PASS：四剑自身/支援八阶段真实三端完成，原端实际命中，旁观端捕获。'}else{Write-Output 'PASS：拥有端与旁观端均经真实连接观察到飞刃旋转、印记爆发和同步命中事件。'}
}finally{
    if($null -ne $server -and -not $server.HasExited){$server.StandardInput.WriteLine('exit-nosave');$server.StandardInput.Flush()}
    foreach($client in $clients){if(-not $client.HasExited){$client.CloseMainWindow()|Out-Null}}
}
