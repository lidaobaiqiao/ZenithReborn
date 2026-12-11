param(
    [string]$OutputDirectory = $env:ZENITH_GPU_OUTPUT,
    [string]$LoaderRoot = $env:ZENITH_TML_ROOT
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path $PSScriptRoot -Parent
if (-not $LoaderRoot -and (Test-Path -LiteralPath "$taskRoot/local.props")) {
    [xml]$localProps = Get-Content -LiteralPath "$taskRoot/local.props" -Raw
    $LoaderRoot = ([string]($localProps.Project.PropertyGroup.TmlRoot | Select-Object -Last 1)).Trim()
}
if (-not $LoaderRoot) { $LoaderRoot = 'E:/SteamLibrary/steamapps/common/tModLoader' }
$runId = [Guid]::NewGuid().ToString('N').Substring(0, 12)
if (-not $OutputDirectory) { $OutputDirectory = "$taskRoot/artifacts/jiansu-review/A-$runId" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ((Test-Path -LiteralPath $output) -and (Get-ChildItem -LiteralPath $output -Force)) {
    throw "输出目录已有内容，请使用新目录：$output"
}
$profile = "$taskRoot/artifacts/ink-font-profile-$runId"
New-Item -ItemType Directory -Force -Path "$profile/Mods", $output | Out-Null
foreach ($name in @('ZenithReborn', 'ZenithPrototypeCheck')) {
    Copy-Item -LiteralPath "$taskRoot/build-profile/Mods/$name.tmod" -Destination "$profile/Mods/$name.tmod"
}
'["ZenithReborn","ZenithPrototypeCheck"]' | Set-Content -Encoding utf8 "$profile/Mods/enabled.json"
@{
    Language='en-US'; Fullscreen=$false; WindowBorderless=$false; DisplayWidth=1280; DisplayHeight=720
    AutoSave=$false; VolumeMusic=0; VolumeSound=0; VolumeAmbient=0; LastLaunchedVersion=279
    LastLaunchedTModLoaderVersion='2026.9.3.1'; SeenFirstLaunchModderWelcomeMessage=$true
} | ConvertTo-Json | Set-Content -Encoding utf8 "$profile/config.json"

# 单独构造子进程环境，调用者的设置保持原样。
$gpuEnvironment = @{
    ZENITH_INK_FONT_GPU=$output; SDL_WINDOW_ACTIVATE_WHEN_SHOWN='0'
}
foreach ($key in @('ZENITH_SOUL_FLIGHT_WORLD','ZENITH_SOUL_TRAIL_RENDER','ZENITH_WOOD','ZENITH_SOUL_INPUT_CHECK',
    'ZENITH_AIRFLOW_WORLD','ZENITH_SURFACE_WORLD','ZENITH_HYBRID_GPU','ZENITH_WORLD_LIGHT_PRESET')) {
    $gpuEnvironment[$key] = $null
}
$dotnet = Join-Path $LoaderRoot 'dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = (Get-Command dotnet -ErrorAction Stop).Source }
$process = Start-Process -FilePath $dotnet -ArgumentList @('tModLoader.dll','-nosteam','-tmlsavedirectory',('"{0}"' -f $profile)) `
    -WorkingDirectory $LoaderRoot -WindowStyle Hidden -PassThru -Environment $gpuEnvironment `
    -RedirectStandardOutput "$output/stdout.log" -RedirectStandardError "$output/stderr.log"
Write-Output "字形验证客户端 PID $($process.Id)，结果目录 $output"
if (-not $process.WaitForExit(120000)) { throw "等待图形验证超时：$output" }
$reportPath = Join-Path $output 'gpu.json'
if (-not (Test-Path -LiteralPath $reportPath)) { throw "图形客户端未生成回执，请查看 $output" }
$report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
$hash = (Get-FileHash -LiteralPath "$profile/Mods/ZenithReborn.tmod").Hash
if (-not $report.passed -or $report.testedPackageSha256 -ne $hash -or $process.ExitCode -ne 0) {
    throw "图形验证失败，请查看 $reportPath"
}
Write-Output "PASS：$($report.textureBytes) 字节；$($report.frames.Image -join '、')"
