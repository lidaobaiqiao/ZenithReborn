param([switch]$SkipMatrix)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$loaderRoot='E:/SteamLibrary/steamapps/common/tModLoader'
$dotnet=Join-Path $loaderRoot 'dotnet/dotnet.exe'
$dotnetSdk='C:/Program Files/dotnet/dotnet.exe'
$testProfile=Join-Path $taskRoot 'check-profile'
$buildDir=Join-Path $taskRoot 'living-armament-profile'
New-Item -ItemType Directory -Force -Path "$testProfile/Mods","$buildDir/Mods","$taskRoot/artifacts"|Out-Null
Copy-Item -LiteralPath "$taskRoot/build-profile/Mods/Luminance.tmod" -Destination "$buildDir/Mods/Luminance.tmod" -Force
& $dotnetSdk build "$taskRoot/ZenithReborn/ZenithReborn.csproj" -c Release *> "$taskRoot/artifacts/ZenithReborn-living-build.log"
if($LASTEXITCODE -ne 0){Get-Content -LiteralPath "$taskRoot/artifacts/ZenithReborn-living-build.log";throw '主模组标准编译失败'}
& $dotnetSdk build "$taskRoot/checks/ZenithPrototypeCheck/ZenithPrototypeCheck.csproj" -c Release *> "$taskRoot/artifacts/ZenithPrototypeCheck-living-build.log"
if($LASTEXITCODE -ne 0){Get-Content -LiteralPath "$taskRoot/artifacts/ZenithPrototypeCheck-living-build.log";throw '检查模组标准编译失败'}
foreach($name in @('ZenithReborn','ZenithPrototypeCheck')){
    $source=if($name -eq 'ZenithReborn'){"$taskRoot/ZenithReborn"}else{"$taskRoot/checks/ZenithPrototypeCheck"}
    Push-Location $loaderRoot
    try{
        & $dotnet ./tModLoader.dll -server -build $source -tmlsavedirectory "$buildDir" *> "$taskRoot/artifacts/$name-living-pack.log"
        if($LASTEXITCODE -ne 0){Get-Content -LiteralPath "$taskRoot/artifacts/$name-living-pack.log";throw "打包失败：$name"}
    }finally{Pop-Location}
    Copy-Item -LiteralPath "$buildDir/Mods/$name.tmod" -Destination "$testProfile/Mods/$name.tmod" -Force
}
'["ZenithReborn","ZenithPrototypeCheck"]'|Set-Content -Encoding utf8 -LiteralPath "$testProfile/Mods/enabled.json"
$hash=(Get-FileHash -LiteralPath "$testProfile/Mods/ZenithReborn.tmod" -Algorithm SHA256).Hash.ToLowerInvariant()
$env:ZENITH_LIVING_ARMAMENT='1';$env:ZENITH_MELEE_MATRIX='0';$env:ZENITH_CHILD_SIGHT_REPORT=''
$env:ZENITH_CHECK_REPORT="$taskRoot/artifacts/living-armament-check.txt"
Push-Location $loaderRoot
try{& $dotnet ./tModLoader.dll -server -nosteam -tmlsavedirectory $testProfile *> "$taskRoot/artifacts/living-armament-check-load.log";$result=$LASTEXITCODE}finally{Pop-Location}
Get-Content -LiteralPath "$taskRoot/artifacts/living-armament-check.txt"
if($result -ne 0){throw '剑灵专项检查失败，查看运行日志'}
if(-not $SkipMatrix){
    $env:ZENITH_LIVING_ARMAMENT='0';$env:ZENITH_MELEE_MATRIX='1'
    $env:ZENITH_MELEE_MATRIX_OUTPUT="$taskRoot/artifacts/living-melee-matrix-current.json"
    $env:ZENITH_CHECK_REPORT="$taskRoot/artifacts/living-melee-matrix-current.txt"
    Push-Location $loaderRoot
    try{& $dotnet ./tModLoader.dll -server -nosteam -tmlsavedirectory $testProfile *> "$taskRoot/artifacts/living-melee-matrix-current-load.log";$matrixResult=$LASTEXITCODE}finally{Pop-Location}
    if($matrixResult -ne 0){throw '剑灵逐物品矩阵执行失败'}
    $rows=@(Get-Content -LiteralPath "$taskRoot/artifacts/living-melee-matrix-current.json" -Raw -Encoding UTF8|ConvertFrom-Json)
    $bad=@($rows|Where-Object {$_.error -or $_.normal.hits -ne $_.proxy.hits -or $_.proxy.hits -lt $_.normal.hits -or (($_.normal.types -join ',') -ne ($_.proxy.types -join ','))})
    $passed=$rows.Count -eq 188 -and $bad.Count -eq 0
    $summary=[ordered]@{passed=$passed;coverage='fixed_90_frame_smoke';rows=$rows.Count;rowsWithHits=@($rows|Where-Object {$_.proxy.hits -gt 0}).Count;
        rowsWithProjectileTypes=@($rows|Where-Object {@($_.proxy.types).Count -gt 0}).Count;silentRows=@($rows|Where-Object {$_.proxy.hits -eq 0 -and @($_.proxy.types).Count -eq 0}).Count;
        failures=$bad.Count;packageSha256=$hash;limitations=@('只覆盖固定90帧首次攻击路径','不替代全部后续帧、自然操作、视觉或真实多人验收')}
    $summary|ConvertTo-Json -Depth 5|Set-Content -Encoding utf8 -LiteralPath "$taskRoot/artifacts/living-melee-matrix-summary.json"
    if(-not $passed){$bad|Select-Object id,name,error|Format-Table|Out-String|Write-Output;throw '剑灵矩阵存在行为差异或异常'}
    Write-Output "PASS: $($rows.Count) weapon smoke rows; hit counts and projectile types match; package $hash"
}
