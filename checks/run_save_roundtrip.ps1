param(
    [string]$RunLabel=(Get-Date -Format 'yyyyMMdd-HHmmss'),
    [int]$TimeoutSec=75,
    [string]$BaselinePackage,
    [string]$CandidatePackage,
    [switch]$Jiansu
)
$ErrorActionPreference='Stop'
if($RunLabel -notmatch '^[a-z0-9-]+$'){throw '隔离档标签仅可使用小写字母、数字和连字符'}
if([bool]$BaselinePackage -ne [bool]$CandidatePackage -or ($Jiansu -and -not $BaselinePackage)){
    throw '请同时提供旧档基线包和待测包；剑宿专项需要明确选定两个本地包。'
}
$taskRoot=Split-Path $PSScriptRoot -Parent
$output=Join-Path $taskRoot "artifacts/save-roundtrip-$RunLabel"
if(Test-Path -LiteralPath $output){throw '需要新的隔离输出目录，防止沿用旧阶段文件'}
$profile=Join-Path $output 'save-roundtrip-profile'
$buildProfile=Join-Path $output 'probe-build-profile'
$probeSource=Join-Path $output 'ZenithSaveRoundTrip'
$original=Join-Path $output 'pre-upgrade-backup'
$upgraded=Join-Path $output 'upgraded-backup'
$workshop=Join-Path $output 'isolated-workshop'
New-Item -ItemType Directory -Force -Path "$profile/Mods","$profile/Players","$profile/Worlds","$buildProfile/Mods",$probeSource,
    "$original/Players","$original/Worlds","$upgraded/Players","$upgraded/Worlds","$workshop/content/1281930"|Out-Null

function Digest([string]$Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
function Read-Package([string]$Path){
    $target=(Resolve-Path -LiteralPath $Path).Path
    $version=python -c 'import sys; sys.path.insert(0,sys.argv[1]); from tmod_archive import read_archive; print(read_archive(sys.argv[2])[2])' $PSScriptRoot $target
    if($LASTEXITCODE -ne 0 -or -not $version){throw "无法读取包版本：$target"}
    return @{target=$target; version=$version; sha256=(Digest $target)}
}
if($BaselinePackage){
    $installed=Read-Package $BaselinePackage
    $candidate=Read-Package $CandidatePackage
    $archived=$installed.target
}else{
    $installed=Get-Content -LiteralPath (Join-Path $taskRoot 'artifacts/install-result.json') -Raw|ConvertFrom-Json
    $candidateVersion=((Get-Content -LiteralPath (Join-Path $taskRoot 'ZenithReborn/build.txt')|Where-Object {$_ -match '^version\s*='}) -split '=',2)[1].Trim()
    $candidate=Get-Content -LiteralPath (Join-Path $taskRoot "artifacts/package-result-$candidateVersion.json") -Raw|ConvertFrom-Json
    $archived=Join-Path $taskRoot "artifacts/ZenithReborn-$($installed.version).tmod"
    if((Digest $installed.target) -ne $installed.sha256 -or (Digest $archived) -ne $installed.sha256 -or
       (Digest $candidate.target) -ne $candidate.sha256){throw '正式包、正式归档或候选包的摘要与回执不符'}
}
Copy-Item -LiteralPath $archived -Destination "$buildProfile/Mods/ZenithReborn.tmod"
Copy-Item -LiteralPath "$PSScriptRoot/ZenithSaveRoundTrip/build.txt","$PSScriptRoot/ZenithSaveRoundTrip/SaveRoundTripProbe.cs","$PSScriptRoot/ZenithSaveRoundTrip/JiansuSaveProbe.cs" -Destination $probeSource
Copy-Item -LiteralPath "$taskRoot/stage-one-playtest/tModLoader/Players/测试.plr","$taskRoot/stage-one-playtest/tModLoader/Players/测试.tplr" -Destination "$profile/Players/"
Copy-Item -LiteralPath "$taskRoot/stage-one-playtest/tModLoader/Worlds/测试.wld","$taskRoot/stage-one-playtest/tModLoader/Worlds/测试.twld" -Destination "$profile/Worlds/"

$loaderRoot='E:/SteamLibrary/steamapps/common/tModLoader'
$dotnet=Join-Path $loaderRoot 'dotnet/dotnet.exe'
Push-Location $loaderRoot
try{
    & $dotnet './tModLoader.dll' '-server' '-nosteam' '-steamworkshopfolder' $workshop '-build' $probeSource '-tmlsavedirectory' $buildProfile *> "$output/probe-build.log"
    if($LASTEXITCODE -ne 0){Get-Content -LiteralPath "$output/probe-build.log" -Tail 20;throw '旧包目标的隔离探针编译失败'}
}finally{Pop-Location}
Copy-Item -LiteralPath "$buildProfile/Mods/ZenithSaveRoundTrip.tmod" -Destination "$profile/Mods/ZenithSaveRoundTrip.tmod"
'["ZenithReborn","ZenithSaveRoundTrip"]'|Set-Content -LiteralPath "$profile/Mods/enabled.json" -Encoding utf8

$saveFiles=@('Players/测试.plr','Players/测试.tplr','Worlds/测试.wld','Worlds/测试.twld')
function Copy-Saves([string]$From,[string]$To){foreach($part in $saveFiles){Copy-Item -LiteralPath (Join-Path $From $part) -Destination (Join-Path $To $part)}}
function Save-Digests([string]$From){
    $checks=[ordered]@{}
    foreach($part in $saveFiles){$checks[$part]=Digest (Join-Path $From $part)}
    return $checks
}
function Comparable($Value){$Value|ConvertTo-Json -Depth 18 -Compress}

function Run-SaveStep([string]$Phase,[string]$Package,[string]$Version,[string]$Sha256){
    Copy-Item -LiteralPath $Package -Destination "$profile/Mods/ZenithReborn.tmod"
    $env:ZENITH_SAVE_ROUNDTRIP_PHASE=$Phase
    $env:ZENITH_SAVE_ROUNDTRIP_OUTPUT=$output
    $env:ZENITH_SAVE_ROUNDTRIP_JIANSU=if($Jiansu){'1'}else{'0'}
    $listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $listener.Start()
    try{$port=$listener.LocalEndpoint.Port}finally{$listener.Stop()}
    $config=Join-Path $output "$Phase-server.txt"
    @("world=$profile/Worlds/测试.wld","port=$port",'maxplayers=1','upnp=0','secure=1')|Set-Content -LiteralPath $config -Encoding utf8
    $process=Start-Process -FilePath $dotnet -WorkingDirectory $loaderRoot -WindowStyle Hidden -PassThru `
        -ArgumentList @('tModLoader.dll','-server','-nosteam','-ip','127.0.0.1','-steamworkshopfolder',('"{0}"' -f $workshop),
        '-config',('"{0}"' -f $config),'-tmlsavedirectory',('"{0}"' -f $profile)) `
        -RedirectStandardOutput "$output/$Phase-stdout.log" -RedirectStandardError "$output/$Phase-stderr.log"
    if(-not $process.WaitForExit($TimeoutSec*1000)){
        Stop-Process -InputObject $process -ErrorAction SilentlyContinue
        throw "$Phase 隔离专服超时，PID $($process.Id)"
    }
    $path=Join-Path $output "$Phase.json"
    if(!(Test-Path -LiteralPath $path)){Get-Content -LiteralPath "$output/$Phase-stdout.log" -Tail 12;throw "$Phase 没有写出读档凭据，退出码 $($process.ExitCode)"}
    $report=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
    if(!$report.passed -or $report.version -ne $Version -or $report.packageSha256 -ne $Sha256 -or $process.ExitCode -ne 0){
        if($report.error){Write-Host $report.error}
        throw "$Phase 存档核验未通过，见 $path"
    }
    Write-Host "PASS $Phase $Version"
    return $report
}

$seed=Run-SaveStep 'seed' $archived $installed.version $installed.sha256
Copy-Saves $profile $original
$preUpgrade=Save-Digests $original
$baseline=Run-SaveStep 'baseline' $archived $installed.version $installed.sha256
if((Comparable (Save-Digests $profile)) -ne (Comparable $preUpgrade)){throw '只读旧档基线阶段改动了文件'}
foreach($index in 0..1){
    $initial=$seed.common.souls[$index]
    $saved=$baseline.common.souls[$index]
    foreach($key in @('identity','kills','cores','seals','legacy','blessings','charge','awakened','slots')){
        if((Comparable $initial.$key) -cne (Comparable $saved.$key)){throw "旧包首次存盘未保留剑魂 $index 的 $key"}
    }
}
foreach($key in @('backpack','bank','world')){
    if((Comparable $seed.common.$key) -cne (Comparable $baseline.common.$key)){throw "旧包首次存盘未保留 $key"}
}
$upgrade=Run-SaveStep 'upgrade' $candidate.target $candidate.version $candidate.sha256
Copy-Saves $profile $upgraded
$afterUpgrade=Save-Digests $upgraded
$reload=Run-SaveStep 'candidate-reload' $candidate.target $candidate.version $candidate.sha256
$rollback=Run-SaveStep 'downgrade-save' $archived $installed.version $installed.sha256
$returned=Run-SaveStep 'candidate-after-downgrade' $candidate.target $candidate.version $candidate.sha256
Copy-Saves $upgraded $profile
$recovered=Run-SaveStep 'candidate-backup-restored' $candidate.target $candidate.version $candidate.sha256
$candidateBackupMatches=(Comparable (Save-Digests $profile)) -ceq (Comparable $afterUpgrade)
Copy-Saves $original $profile
$restored=Run-SaveStep 'backup-restored' $archived $installed.version $installed.sha256

$common=Comparable $baseline.common
foreach($phase in @($upgrade,$reload,$rollback,$returned,$recovered,$restored)){
    if((Comparable $phase.common) -cne $common){throw "公共存档状态发生变化：$($phase.phase)，详情见 $output"}
}
if($Jiansu){
    $oldTags=Comparable $baseline.jiansu.originalSoulTags
    foreach($phase in @($upgrade,$reload,$rollback,$returned,$recovered,$restored)){
        if((Comparable $phase.jiansu.originalSoulTags) -cne $oldTags){
            throw "剑宿阶段改动了既有剑魂存档字段：$($phase.phase)"
        }
    }
    $points=Comparable $upgrade.jiansu.positions
    if($baseline.jiansu.supported -or -not $upgrade.jiansu.supported -or
        $upgrade.jiansu.before[0].Count -ne 0 -or $upgrade.jiansu.before[1].Count -ne 0 -or
        $upgrade.jiansu.positions[0].Count -ne 26 -or $upgrade.jiansu.positions[1].Count -ne 2 -or
        (Comparable $reload.jiansu.positions) -cne $points -or
        (Comparable $recovered.jiansu.positions) -cne $points -or
        $returned.jiansu.positions[0].Count -ne 0 -or $returned.jiansu.positions[1].Count -ne 0){
        throw '剑宿坐标旧档回落、隔离写入读回、回退或备份恢复未通过'
    }
}
$newProgress=Comparable $upgrade.progress
if($reload.progress.plans.Count -ne 2 -or $reload.progress.statistics.survivalClears -ne 2 -or
   $reload.progress.statistics.gauntletClears -ne 3 -or $reload.progress.statistics.precisionClears -ne 4 -or
   (Comparable $reload.progress) -cne $newProgress){throw '候选包新增资料没有正确落盘'}
$roundTripProgress=(Comparable $returned.progress) -ceq $newProgress
$backupMatches=(Comparable (Save-Digests $profile)) -ceq (Comparable $preUpgrade)
if(!$backupMatches -or !$candidateBackupMatches -or (Comparable $recovered.progress) -cne $newProgress -or
   (Digest $installed.target) -ne $installed.sha256){throw '备份恢复或正式包摘要复核失败'}

@{passed=$true;formalVersion=$installed.version;formalSha256=$installed.sha256;candidateVersion=$candidate.version;candidateSha256=$candidate.sha256;
  fixtureSha256=(Digest "$profile/Mods/ZenithSaveRoundTrip.tmod");actualPlayerWorldIo=$true;
  commonEqual=$true;pausedSlots=$upgrade.paused;newProgressPreservedByOlderResave=$roundTripProgress;
  pristineBackupRestored=$backupMatches;candidateBackupRestored=$candidateBackupMatches;
  baselineFiles=$preUpgrade;upgradedFiles=$afterUpgrade;
  jiansu=if($Jiansu){@{oldMissingCoordinates=$true; originalSoulTagsEqual=$true; writtenPerSoul=@(26,2); reloadMatches=$true;
    candidateBackupCoordinatesRestored=$true; olderResaveDropsCoordinates=$true; baselineKind='explicit-isolated-package'}}else{$null};
  stages=@('seed','baseline','upgrade','candidate-reload','downgrade-save','candidate-after-downgrade','candidate-backup-restored','backup-restored')}
    | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$output/save-roundtrip.json" -Encoding utf8
Write-Output "PASS：八阶段实际读写及备份恢复，报告 $output/save-roundtrip.json"
