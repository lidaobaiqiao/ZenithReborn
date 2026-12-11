param([int]$TimeoutSec=240,[string]$RunRoot='', [switch]$PrepareOnly,[switch]$ExternalServer,[switch]$FullModSet,[switch]$Mixed,[switch]$PrehardOre,[switch]$WoodSpecial,[switch]$BirthCurse,[switch]$EarlySword,[switch]$CavernSword,[switch]$FlyingContracts,[switch]$FlyingLifecycle,[switch]$LivingLifecycle,[switch]$MainlineSword,[switch]$AntlionOnly,[switch]$MuramasaOnly,[switch]$LightsBaneOnly,[switch]$PhaseSword,[switch]$FalconBreaker,[switch]$FalconBreakerEntity,[switch]$SequenceBlade,[switch]$SequenceBladeEntity,[switch]$ColdSword,[switch]$ColdSwordEntity,[switch]$SurvivalTrial,[switch]$GauntletTrial,[switch]$PrecisionTrial,[switch]$EnvironmentDiscovery,[switch]$EnvironmentDiscoveryCombat,[switch]$EnvironmentDiscoverySegment,[ValidateSet('','mixed','direct','segment-reverse')][string]$EnvironmentDiscoveryProbe='',[switch]$Jiansu)
$ErrorActionPreference='Stop'
if($FullModSet -and $ExternalServer){throw '完整配套组合需要由夹具准备并核验隔离专服'}
if(@($EnvironmentDiscoveryCombat,$EnvironmentDiscoverySegment,[bool]$EnvironmentDiscoveryProbe).Where({$_}).Count -gt 1){throw '选择一个环境发现专项场景'}
if($EnvironmentDiscoveryCombat -or $EnvironmentDiscoverySegment -or $EnvironmentDiscoveryProbe){$EnvironmentDiscovery=$true}
if(@($AntlionOnly,$MuramasaOnly,$LightsBaneOnly,$PhaseSword,$FalconBreaker,$FalconBreakerEntity,$SequenceBlade,$SequenceBladeEntity,$ColdSword,$ColdSwordEntity).Where({$_}).Count -gt 1){throw '选择一个单剑专项场景'}
$falconBreakerMode=if($FalconBreakerEntity){'entity'}elseif($FalconBreaker){'flying'}else{''}
$sequenceBladeMode=if($SequenceBladeEntity){'entity'}elseif($SequenceBlade){'flying'}else{''}
$coldSwordMode=if($ColdSwordEntity){'entity'}elseif($ColdSword){'flying'}else{''}
if($AntlionOnly -or $MuramasaOnly -or $LightsBaneOnly -or $PhaseSword -or $falconBreakerMode -or $sequenceBladeMode -or $coldSwordMode){$EarlySword=$true}
$trialModes=@($SurvivalTrial,$GauntletTrial,$PrecisionTrial).Where({$_}).Count
$trialLifecycle=$trialModes -gt 0
if($trialLifecycle -and ($trialModes -gt 1 -or $ExternalServer -or $Mixed -or $PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword -or $CavernSword -or $FlyingContracts -or $FlyingLifecycle -or $LivingLifecycle -or $MainlineSword)){throw '试炼场景使用独立专服'}
$lifecycle=$FlyingLifecycle -or $LivingLifecycle -or $trialLifecycle
if($EnvironmentDiscovery -and ($lifecycle -or $ExternalServer -or $Mixed -or $PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword -or $CavernSword -or $FlyingContracts -or $MainlineSword)){throw '环境发现场景使用独立专服'}
if($MainlineSword -and ($ExternalServer -or $Mixed -or $PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword -or $CavernSword -or $FlyingContracts -or $FlyingLifecycle -or $LivingLifecycle)){throw '主线剑场景使用独立专服，不能合并其他专项'}
if($LivingLifecycle -and ($ExternalServer -or $PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword -or $CavernSword -or $FlyingContracts -or $FlyingLifecycle)){throw '剑灵生命周期场景使用独立专服，不能合并其他专项'}
if($FlyingLifecycle -and ($ExternalServer -or $PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword -or $CavernSword -or $FlyingContracts -or $LivingLifecycle)){throw '飞刃生命周期场景使用独立专服，不能合并其他专项'}
if($FlyingContracts -and ($PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword -or $CavernSword)){throw '飞刃合同场景独立运行'}
if($CavernSword -and ($PrehardOre -or $WoodSpecial -or $BirthCurse -or $EarlySword)){throw '双剑场景独立运行'}
if($EarlySword -and ($PrehardOre -or $WoodSpecial -or $BirthCurse)){throw '四剑场景独立运行，不能合并旧专项'}
if($BirthCurse){$WoodSpecial=$true}
if($PrehardOre -and $WoodSpecial){throw '请选择一种专项组合'}
if($PrehardOre -or $WoodSpecial){$Mixed=$true}
if($Jiansu -and ($ExternalServer -or $lifecycle -or $EnvironmentDiscovery -or $Mixed -or $EarlySword -or $CavernSword -or $FlyingContracts -or $MainlineSword)){throw '剑宿排布使用独立专服'}
$taskRoot=Split-Path $PSScriptRoot -Parent
$loaderRoot='E:/SteamLibrary/steamapps/common/tModLoader'
if(-not $RunRoot){$RunRoot=Join-Path $taskRoot ('artifacts/flying-mp-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))}
$runRoot=[IO.Path]::GetFullPath($RunRoot)
if(-not $runRoot.StartsWith([IO.Path]::GetFullPath((Join-Path $taskRoot 'artifacts/flying-mp-')),[StringComparison]::OrdinalIgnoreCase)){throw '联机夹具只允许专属 artifacts/flying-mp- 目录'}
New-Item -ItemType Directory -Force -Path $runRoot | Out-Null
$modSet=$null
$port=7795
if($FullModSet){
    . (Join-Path $PSScriptRoot 'isolated_tml_mod_set.ps1')
    if(Test-Path -LiteralPath (Join-Path $runRoot 'mod-set-expected.json')){throw '本次完整组合需要新的输出目录，防止混入旧进程结果'}
    $modSet=Get-FlyingModSet -TaskRoot $taskRoot -LoaderRoot $loaderRoot
    Write-FlyingModSetManifest -ModSet $modSet -RunRoot $runRoot
}
if($FullModSet -or $Jiansu){
    $reservation=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $reservation.Start()
    try{$port=$reservation.LocalEndpoint.Port}finally{$reservation.Stop()}
}
# 固定空工坊目录，隔离测试不访问 Steam 客户端 API，也不扫描正式订阅模组。
$isolatedWorkshop=Join-Path $runRoot 'isolated-workshop'
New-Item -ItemType Directory -Force -Path "$isolatedWorkshop/content/1281930" | Out-Null
$profiles=@{}
foreach($role in @('server','owner','observer')){
    $profile=Join-Path $runRoot ('flying-mp-'+$role+'-profile');$profiles[$role]=$profile
    if($ExternalServer){continue}
    New-Item -ItemType Directory -Force -Path "$profile/Mods","$profile/Players","$profile/Worlds" | Out-Null
    if($FullModSet){Copy-FlyingModSet -ModSet $modSet -Profile $profile}
    else{
        $packageProfile=if($Jiansu -or $MainlineSword -or $trialLifecycle -or $EnvironmentDiscovery -or $MuramasaOnly -or $LightsBaneOnly -or $PhaseSword -or $falconBreakerMode -or $sequenceBladeMode -or $coldSwordMode){'build-profile'}elseif($LivingLifecycle){'living-armament-profile'}else{'flying-blade-profile'}
        foreach($name in @('ZenithReborn','ZenithPrototypeCheck')){
            Copy-Item -LiteralPath "$taskRoot/$packageProfile/Mods/$name.tmod" -Destination "$profile/Mods/$name.tmod"
        }
        '["ZenithReborn","ZenithPrototypeCheck"]' | Set-Content -Encoding utf8 "$profile/Mods/enabled.json"
    }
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
    @("world=$($profiles.server)/Worlds/测试.wld","port=$port",'maxplayers=4','upnp=0','secure=1') | Set-Content -Encoding utf8 $serverConfig
}
if($PrepareOnly){Write-Output $runRoot;return}
# 服务器通过可写标准输入正常执行 exit；夹具已设置 SaveOnServerExit=false，客户端由 Game.Exit 正常退出。
$startInfo=[Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName=Join-Path $loaderRoot 'dotnet/dotnet.exe';$startInfo.WorkingDirectory=$loaderRoot
$startInfo.UseShellExecute=$false;$startInfo.CreateNoWindow=$true;$startInfo.WindowStyle='Hidden';$startInfo.RedirectStandardInput=$true
$startInfo.RedirectStandardOutput=$FullModSet.IsPresent
$startInfo.RedirectStandardError=$FullModSet.IsPresent
foreach($arg in @('tModLoader.dll','-server','-nosteam','-steamworkshopfolder',$isolatedWorkshop,'-config',$serverConfig,'-ip','127.0.0.1','-tmlsavedirectory',$profiles.server)){$startInfo.ArgumentList.Add($arg)}
$startInfo.Environment['ZENITH_FLYING_MP_ROLE']='server';$startInfo.Environment['ZENITH_FLYING_MP_OUTPUT']=$runRoot
$startInfo.Environment['ZENITH_JIANSU_MP']=if($Jiansu){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_FULL_MOD_SET']=if($FullModSet){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_PORT']=[string]$port
$startInfo.Environment['ZENITH_FLYING_MP_MIXED']=if($Mixed){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_PREHARD']=if($PrehardOre){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_WOOD_SPECIAL']=if($WoodSpecial){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_BIRTH_CURSE']=if($BirthCurse){'1'}else{'0'}
$startInfo.Environment['ZENITH_EARLY_SWORD_MP']=if($EarlySword){'1'}else{'0'}
$startInfo.Environment['ZENITH_SEQUENCE_BLADE_MP']=$sequenceBladeMode
$startInfo.Environment['ZENITH_COLD_SWORD_MP']=$coldSwordMode
$startInfo.Environment['ZENITH_FALCON_BREAKER_MP']=$falconBreakerMode
$startInfo.Environment['ZENITH_PHASE_SWORD_MP']=if($PhaseSword){'1'}else{'0'}
$startInfo.Environment['ZENITH_LIGHTS_BANE_ONLY_MP']=if($LightsBaneOnly){'1'}else{'0'}
$startInfo.Environment['ZENITH_MURAMASA_ONLY_MP']=if($MuramasaOnly){'1'}else{'0'}
$startInfo.Environment['ZENITH_ANTLION_ONLY_MP']=if($AntlionOnly){'1'}else{'0'}
$startInfo.Environment['ZENITH_CAVERN_SWORD_MP']=if($CavernSword){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_CONTRACTS_MP']=if($FlyingContracts){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_LIFECYCLE_MP']=if($FlyingLifecycle){'1'}else{'0'}
$startInfo.Environment['ZENITH_LIVING_LIFECYCLE_MP']=if($LivingLifecycle){'1'}else{'0'}
$startInfo.Environment['ZENITH_MAINLINE_SWORD_MP']=if($MainlineSword){'1'}else{'0'}
$startInfo.Environment['ZENITH_SURVIVAL_TRIAL_MP']=if($SurvivalTrial){'1'}else{'0'}
$startInfo.Environment['ZENITH_GAUNTLET_TRIAL_MP']=if($GauntletTrial){'1'}else{'0'}
$startInfo.Environment['ZENITH_PRECISION_TRIAL_MP']=if($PrecisionTrial){'1'}else{'0'}
$startInfo.Environment['ZENITH_ENVIRONMENT_DISCOVERY_PROBE']=$EnvironmentDiscoveryProbe
$startInfo.Environment['ZENITH_ENVIRONMENT_DISCOVERY_SEGMENT']=if($EnvironmentDiscoverySegment){'1'}else{'0'}
$startInfo.Environment['ZENITH_ENVIRONMENT_DISCOVERY_COMBAT']=if($EnvironmentDiscoveryCombat){'1'}else{'0'}
$startInfo.Environment['ZENITH_ENVIRONMENT_DISCOVERY_MP']=if($EnvironmentDiscovery){'1'}else{'0'}
$startInfo.Environment['ZENITH_FLYING_MP_RECONNECT']='0'
$startInfo.Environment.Remove('ZENITH_CHECK_REPORT')|Out-Null
$server=if($ExternalServer){$null}else{[Diagnostics.Process]::Start($startInfo)}
$serverLogFiles=@()
$serverLogCopies=@()
$clients=@()
function Start-FlyingClient {
    param([string]$Role,[switch]$Reconnect)
    $env:ZENITH_FLYING_MP_ROLE=$Role;$env:ZENITH_FLYING_MP_OUTPUT=$runRoot;$env:SDL_WINDOW_ACTIVATE_WHEN_SHOWN='0'
    $env:ZENITH_JIANSU_MP=if($Jiansu){'1'}else{'0'}
    $env:ZENITH_FLYING_MP_FULL_MOD_SET=if($FullModSet){'1'}else{'0'}
    $env:ZENITH_FLYING_MP_PORT=[string]$port
    $env:ZENITH_CHECK_REPORT=''
    $env:ZENITH_FLYING_MP_MIXED=if($Mixed){'1'}else{'0'}
    $env:ZENITH_FLYING_MP_PREHARD=if($PrehardOre){'1'}else{'0'}
    $env:ZENITH_FLYING_MP_WOOD_SPECIAL=if($WoodSpecial){'1'}else{'0'}
    $env:ZENITH_FLYING_MP_BIRTH_CURSE=if($BirthCurse){'1'}else{'0'}
    $env:ZENITH_EARLY_SWORD_MP=if($EarlySword){'1'}else{'0'}
    $env:ZENITH_SEQUENCE_BLADE_MP=$sequenceBladeMode
    $env:ZENITH_COLD_SWORD_MP=$coldSwordMode
    $env:ZENITH_FALCON_BREAKER_MP=$falconBreakerMode
    $env:ZENITH_PHASE_SWORD_MP=if($PhaseSword){'1'}else{'0'}
    $env:ZENITH_LIGHTS_BANE_ONLY_MP=if($LightsBaneOnly){'1'}else{'0'}
    $env:ZENITH_MURAMASA_ONLY_MP=if($MuramasaOnly){'1'}else{'0'}
    $env:ZENITH_ANTLION_ONLY_MP=if($AntlionOnly){'1'}else{'0'}
    $env:ZENITH_CAVERN_SWORD_MP=if($CavernSword){'1'}else{'0'}
    $env:ZENITH_FLYING_CONTRACTS_MP=if($FlyingContracts){'1'}else{'0'}
    $env:ZENITH_FLYING_LIFECYCLE_MP=if($FlyingLifecycle){'1'}else{'0'}
    $env:ZENITH_LIVING_LIFECYCLE_MP=if($LivingLifecycle){'1'}else{'0'}
    $env:ZENITH_MAINLINE_SWORD_MP=if($MainlineSword){'1'}else{'0'}
    $env:ZENITH_SURVIVAL_TRIAL_MP=if($SurvivalTrial){'1'}else{'0'}
    $env:ZENITH_GAUNTLET_TRIAL_MP=if($GauntletTrial){'1'}else{'0'}
    $env:ZENITH_PRECISION_TRIAL_MP=if($PrecisionTrial){'1'}else{'0'}
    $env:ZENITH_ENVIRONMENT_DISCOVERY_PROBE=$EnvironmentDiscoveryProbe
    $env:ZENITH_ENVIRONMENT_DISCOVERY_SEGMENT=if($EnvironmentDiscoverySegment){'1'}else{'0'}
    $env:ZENITH_ENVIRONMENT_DISCOVERY_COMBAT=if($EnvironmentDiscoveryCombat){'1'}else{'0'}
    $env:ZENITH_ENVIRONMENT_DISCOVERY_MP=if($EnvironmentDiscovery){'1'}else{'0'}
    $env:ZENITH_FLYING_MP_RECONNECT=if($Reconnect){'1'}else{'0'}
    $reportRole=if($Reconnect){"$Role-reconnect"}else{$Role}
    $process=Start-Process -FilePath "$loaderRoot/dotnet/dotnet.exe" -WorkingDirectory $loaderRoot -WindowStyle Hidden -PassThru `
        -ArgumentList @('tModLoader.dll','-nosteam','-steamworkshopfolder',('"{0}"' -f $isolatedWorkshop),'-tmlsavedirectory',('"{0}"' -f $profiles[$Role])) `
        -RedirectStandardOutput "$runRoot/$reportRole-stdout.log" -RedirectStandardError "$runRoot/$reportRole-stderr.log"
    $script:clients+=$process
    # 图形进程串行完成真实TCP入场请求，避免音频/Steam同时初始化造成一端提前退出。
    $entryEnd=[DateTime]::UtcNow.AddSeconds(90)
    while([DateTime]::UtcNow -lt $entryEnd -and -not $process.HasExited -and -not (Test-Path -LiteralPath "$runRoot/$reportRole-entry.txt")){Start-Sleep -Milliseconds 250}
    if($process.HasExited){throw "$reportRole 客户端提前退出：$($process.ExitCode)"}
    if(-not (Test-Path -LiteralPath "$runRoot/$reportRole-entry.txt")){throw "$reportRole 未发起真实连接"}
    return $process
}
function Wait-FlyingState {
    param([string]$Report,[string]$State,[int]$Seconds=180)
    $until=[DateTime]::UtcNow.AddSeconds($Seconds)
    while([DateTime]::UtcNow -lt $until){
        $path=Join-Path $runRoot ($Report+'.json')
        if(Test-Path -LiteralPath $path){
            try{$record=Get-Content -LiteralPath $path -Raw -Encoding utf8|ConvertFrom-Json;if($record.state -eq $State){return $record}}catch{}
        }
        if(Get-ChildItem -LiteralPath $runRoot -Filter '*-failure.txt' -File){throw "联机夹具报告失败：$Report"}
        if($null -ne $server -and $server.HasExited){throw "专服在 $Report 状态 $State 前退出，退出码 $($server.ExitCode)"}
        Start-Sleep -Milliseconds 500
    }
    throw "等待 $Report 状态 $State 超时"
}
try{
    if($FullModSet){
        # 配套模组可能向专服控制台写入隔离服的管理信息，仅保存到本地运行日志。
        foreach($name in 'stdout','stderr'){
            $serverLogFiles+=[IO.File]::Open((Join-Path $runRoot "server-$name.log"),[IO.FileMode]::Create,[IO.FileAccess]::Write,[IO.FileShare]::Read)
        }
        $serverLogCopies=@($server.StandardOutput.BaseStream.CopyToAsync($serverLogFiles[0]),
            $server.StandardError.BaseStream.CopyToAsync($serverLogFiles[1]))
    }
    # 没有玩家时专服可能暂停世界更新，不能等待世界更新钩子写出的报告再连接。
    $readyEnd=[DateTime]::UtcNow.AddSeconds(90);$listening=$false
    while([DateTime]::UtcNow -lt $readyEnd -and ($null -eq $server -or -not $server.HasExited)){
        $probe=[Net.Sockets.TcpClient]::new()
        try{
            if($probe.ConnectAsync('127.0.0.1',$port).Wait(250) -and $probe.Connected){
                $listening=-not $FullModSet -or [bool](Get-NetTCPConnection -State Listen -LocalPort $port -OwningProcess $server.Id -ErrorAction SilentlyContinue)
                if($listening){break}
            }
        }catch{}finally{$probe.Dispose()}
        Start-Sleep -Milliseconds 500
    }
    if(-not $listening){throw '专用服务器未开始监听，客户端尚未启动。'}
    $ownerProcess=Start-FlyingClient -Role 'owner'
    if($lifecycle){
        # 拥有端先产生真实命中，旁观端才启动，形成可核查的迟到加入。
        # 试炼先预载旁观客户端，仍在拥有端真实开启试炼后才连接，避免菜单加载耗尽试炼时间。
        if(-not $trialLifecycle){Wait-FlyingState -Report 'server' -State 'awaiting-observer'|Out-Null}
        Start-FlyingClient -Role 'observer'|Out-Null
        Wait-FlyingState -Report 'observer' -State 'ready-disconnect'|Out-Null
        [IO.File]::WriteAllText((Join-Path $runRoot 'disconnect.request'),"旁观端已收到迟加入后的新命中，允许拥有端活动中退出。`r`n")
        Wait-FlyingState -Report 'owner' -State 'disconnected'|Out-Null
        Wait-FlyingState -Report 'server' -State 'awaiting-reconnect'|Out-Null
        $exitWait=[DateTime]::UtcNow.AddSeconds(30)
        while(-not $ownerProcess.HasExited -and [DateTime]::UtcNow -lt $exitWait){Start-Sleep -Milliseconds 250}
        if(-not $ownerProcess.HasExited){throw '首个拥有端没有正常退出，不启动重连进程'}
        $reconnectProcess=Start-FlyingClient -Role 'owner' -Reconnect
    }else{
        Start-FlyingClient -Role 'observer'|Out-Null
    }
    Write-Output "真实联机夹具已启动：server=$($server.Id)，clients=$($clients.Id -join ',')；输出 $runRoot"
    @{server=$server.Id;clients=@($clients.Id);port=$port;output=$runRoot}|ConvertTo-Json|Set-Content -Encoding utf8 "$runRoot/processes.json"
    $end=[DateTime]::UtcNow.AddSeconds($TimeoutSec)
    $completionRoles=if($lifecycle){@('server','observer','owner-reconnect')}elseif($EnvironmentDiscovery -or $Jiansu){@('server','owner','observer')}else{@('owner','observer')}
    while([DateTime]::UtcNow -lt $end){
        $completed=0
        foreach($role in $completionRoles){
            $path=Join-Path $runRoot ($role+'.json')
            if(Test-Path -LiteralPath $path){
                try{$record=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json;if($record.state -eq 'completed'){$completed++}}catch{}
            }
        }
        if($completed -eq $completionRoles.Count){break}
        if(Get-ChildItem -LiteralPath $runRoot -Filter '*-failure.txt' -File){break}
        if($null -ne $server -and $server.HasExited){
            Write-Warning "专服在场景完成前退出，退出码 $($server.ExitCode)"
            break
        }
        Start-Sleep -Milliseconds 500
    }
    $records=@{}
    $reportRoles=if($lifecycle){@('server','owner','observer','owner-reconnect')}else{@('server','owner','observer')}
    foreach($role in $reportRoles){
        $path=Join-Path $runRoot ($role+'.json')
        if(Test-Path -LiteralPath $path){$records[$role]=Get-Content -LiteralPath $path -Raw -Encoding utf8|ConvertFrom-Json}
    }
    $passed=$records.Count -eq $reportRoles.Count
    foreach($role in $reportRoles){$passed=$passed -and $records[$role].passed}
    if($EarlySword -or $CavernSword -or $FlyingContracts -or $MainlineSword){$passed=$passed -and $records.server.state -eq 'completed' -and $records.owner.state -eq 'completed' -and $records.observer.state -eq 'completed'}
    if($lifecycle){$passed=$passed -and $records.server.state -eq 'completed' -and $records.owner.state -eq 'disconnected' -and $records.observer.state -eq 'completed' -and $records['owner-reconnect'].state -eq 'completed'}
    if($MuramasaOnly -or $LightsBaneOnly -or $PhaseSword -or $falconBreakerMode -or $sequenceBladeMode -or $coldSwordMode){$passed=$passed -and @($records.Values.productionPackageSha256 | Select-Object -Unique).Count -eq 1}
    if($trialLifecycle -or $EnvironmentDiscovery){$passed=$passed -and @($records.Values.packageSha256 | Select-Object -Unique).Count -eq 1}
    if($Jiansu){
        $layouts=@($records.Values | ForEach-Object {$_.layout | ConvertTo-Json -Depth 8 -Compress} | Select-Object -Unique)
        $attacks=@($records.Values | ForEach-Object {$_.attack | ConvertTo-Json -Compress} | Select-Object -Unique)
        $baselineTracks=@($records.Values | ForEach-Object {$_.baselineTracks | ConvertTo-Json -Depth 6 -Compress} | Select-Object -Unique)
        $passed=$passed -and @($records.Values.packageSha256 | Select-Object -Unique).Count -eq 1 -and
            $layouts.Count -eq 1 -and $baselineTracks.Count -eq 1 -and $attacks.Count -eq 1 -and $records.owner.ownerAnimation -gt 0
    }
    $modSetReports=@{}
    $modSetVerified=$false
    if($FullModSet){
        $modSetReports=Read-FlyingModSetReports -Roles $reportRoles -RunRoot $runRoot
        $modSetVerified=$modSetReports.Count -eq $reportRoles.Count
        foreach($role in $reportRoles){
            $loaded=$modSetReports[$role]
            $modSetVerified=$modSetVerified -and $loaded.passed -and $loaded.role -eq $role -and $loaded.dedicatedServer -eq ($role -eq 'server')
        }
        $passed=$passed -and $modSetVerified
    }
    @{passed=$passed;actualDedicatedServer=$true;actualClients=2;lateJoin=$lifecycle;ownerReconnect=$lifecycle;scenario=if($Jiansu){'jiansu-tracks'}elseif($EnvironmentDiscoveryProbe){'environment-discovery-'+$EnvironmentDiscoveryProbe}elseif($EnvironmentDiscoverySegment){'environment-discovery-segment'}elseif($EnvironmentDiscoveryCombat){'environment-discovery-combat'}elseif($EnvironmentDiscovery){'environment-discovery'}elseif($PrecisionTrial){'precision-trial'}elseif($GauntletTrial){'gauntlet-trial'}elseif($SurvivalTrial){'survival-trial'}elseif($coldSwordMode){'cold-sword-'+$coldSwordMode}elseif($sequenceBladeMode){'sequence-blade-'+$sequenceBladeMode}elseif($falconBreakerMode){'falcon-breaker-'+$falconBreakerMode}elseif($PhaseSword){'phase-sword'}elseif($MuramasaOnly){'muramasa'}elseif($LightsBaneOnly){'lights-bane'}elseif($MainlineSword){'mainline-sword'}elseif($LivingLifecycle){'living-lifecycle'}elseif($FlyingLifecycle){'flying-lifecycle'}else{'flying-combat'};records=$records;naturalGameplayTested=$false;fullModSetVerified=$modSetVerified;modSetReports=$modSetReports} |
        ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 "$runRoot/multiplayer.json"
    if(-not $passed){throw "联机验收未通过，详见 $runRoot；不会强制结束游戏进程。"}
    if($Jiansu){Write-Output 'PASS：剑宿三端阵型、剑位、同族星轨、攻速与真实主攻弹体身份一致。'}elseif($EnvironmentDiscoveryProbe){Write-Output "PASS：环境发现 $EnvironmentDiscoveryProbe 专项通过。"}elseif($EnvironmentDiscoverySegment){Write-Output 'PASS：原版蠕虫分节持续伤害在正常世界帧致死并登记给贡献者。'}elseif($EnvironmentDiscoveryCombat){Write-Output 'PASS：两端实体剑各自产生流血，正常世界帧致死为两把贡献剑魂登记发现。'}elseif($EnvironmentDiscovery){Write-Output 'PASS：环境流血在正常世界帧中致死，物品和发现提示只授予贡献者。'}elseif($PrecisionTrial){Write-Output 'PASS：精确御剑双客户端隔离、断线和重连，真实两种弹体完成六步。'}elseif($GauntletTrial){Write-Output 'PASS：连战双客户端独立波次、魂影归属、离线清理与同角色重连通关。'}elseif($SurvivalTrial){Write-Output 'PASS：生存试炼双客户端独立场次、活动中退出、同角色重连和正常通关。'}elseif($MainlineSword){Write-Output 'PASS：主线剑九阶段真实三端场景完成，仍须执行同一弹体身份对账。'}elseif($LivingLifecycle){Write-Output 'PASS：剑灵真实生成、迟加入、活动中退出、旧攻击清理与同角色重连完成。'}elseif($FlyingLifecycle){Write-Output 'PASS：飞刃真实迟加入、活动中断线、临时状态清理与同角色重连完成。'}elseif($FlyingContracts){Write-Output 'PASS：飞刃五合同真实三端场景完成。'}elseif($CavernSword){Write-Output 'PASS：双剑自身/支援四阶段真实三端完成。'}elseif($coldSwordMode){Write-Output 'PASS：寒霜剑与冰雪镰刀的自身／支援四场景真实三端通过。'}elseif($sequenceBladeMode){Write-Output 'PASS：短弯刀与钥匙剑的自身／支援四场景真实三端通过。'}elseif($falconBreakerMode){Write-Output 'PASS：猎鹰刃与毁灭刃的自身／支援四场景真实三端通过。'}elseif($PhaseSword){Write-Output 'PASS：两档相位武器的自身／支援飞刃四场景真实三端通过。'}elseif($LightsBaneOnly){Write-Output 'PASS：魔光剑自身与有效支援的幽影合刃在真实三端同步、命中并捕获。'}elseif($MuramasaOnly){Write-Output 'PASS：村正自身和有效支援的交锋留痕在真实三端同步、命中并捕获。'}elseif($AntlionOnly){Write-Output 'PASS：颌骨剑自身/支援真实三端完成，原端实际命中，旁观端捕获。'}elseif($EarlySword){Write-Output 'PASS：肉前五剑自身/支援十阶段真实三端完成，原端实际命中，旁观端捕获。'}else{Write-Output 'PASS：拥有端与旁观端均经真实连接观察到飞刃旋转、印记爆发和同步命中事件。'}
}finally{
    $exitedByRequest=$false
    if($FullModSet -and -not $server.HasExited){
        [IO.File]::WriteAllText((Join-Path $runRoot 'server-stop.request'),"场景结束或失败，退出隔离专服。`n")
        $exitedByRequest=$server.WaitForExit(5000)
    }
    if($null -ne $server -and -not $server.HasExited){
        $server.StandardInput.WriteLine('exit');$server.StandardInput.Flush()
        if(-not $server.WaitForExit(1500)){
            # 当前tML标准输入偶发不执行命令，改用控制台正常退出请求，不强制终止进程。
            Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class FlyingServerExit { [DllImport("kernel32.dll")] public static extern bool FreeConsole(); [DllImport("kernel32.dll")] public static extern bool AttachConsole(uint processId); [DllImport("kernel32.dll")] public static extern bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroupId); [DllImport("kernel32.dll")] public static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add); }'
            [FlyingServerExit]::FreeConsole()|Out-Null
            if([FlyingServerExit]::AttachConsole([uint32]$server.Id)){
                [FlyingServerExit]::SetConsoleCtrlHandler([IntPtr]::Zero,$true)|Out-Null
                [FlyingServerExit]::GenerateConsoleCtrlEvent(0,0)|Out-Null
                Start-Sleep -Seconds 2
                [FlyingServerExit]::FreeConsole()|Out-Null
            }
        }
    }
    foreach($client in $clients){if(-not $client.HasExited){$client.CloseMainWindow()|Out-Null}}
    if($serverLogFiles.Count -gt 0 -and $server.HasExited){
        try{foreach($copy in $serverLogCopies){$copy.GetAwaiter().GetResult()|Out-Null}}
        finally{foreach($file in $serverLogFiles){$file.Dispose()}}
    }
    if($FullModSet){
        @{pid=$server.Id;port=$port;exited=$server.HasExited;exitedByRequest=$exitedByRequest;exitCode=if($server.HasExited){$server.ExitCode}else{$null}} |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $runRoot 'server-exit.json') -Encoding utf8
    }
}
