param(
    [string]$OutputDirectory,
    [string]$LoaderRoot = $env:ZENITH_TML_ROOT,
    [ValidateSet('Both','Wide','Narrow','Native','QHD','Laptop')][string]$Size = 'Native',
    [switch]$Motion,
    [switch]$Arrangement,
    [switch]$Hosting,
    [switch]$Tracks,
    [switch]$FirstVisit,
    [switch]$V21,
    [switch]$Sky,
    [switch]$Books
)
$ErrorActionPreference = 'Stop'
if (@($Arrangement, $Hosting, $Tracks, $Motion).Where({ $_ }).Count -gt 1) { throw '分别运行排布、寄宿和星轨场景' }
$taskRoot = Split-Path $PSScriptRoot -Parent
if (-not $LoaderRoot -and (Test-Path -LiteralPath "$taskRoot/local.props")) {
    [xml]$localProps = Get-Content -LiteralPath "$taskRoot/local.props" -Raw
    $LoaderRoot = ([string]($localProps.Project.PropertyGroup.TmlRoot | Select-Object -Last 1)).Trim()
}
if (-not $LoaderRoot) { $LoaderRoot = 'E:/SteamLibrary/steamapps/common/tModLoader' }
$runId = [Guid]::NewGuid().ToString('N').Substring(0, 12)
if (-not $OutputDirectory) { $OutputDirectory = "$taskRoot/artifacts/jiansu-review/B-$runId" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $output | Out-Null
$seed = Join-Path $taskRoot 'stage-one-playtest/tModLoader'
$wide = @{Width=1920; Height=1080}
$narrow = @{Width=640; Height=720}
$screens = switch ($Size) {
    Native {
        $game = Get-Content -LiteralPath (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games/Terraria/tModLoader/config.json') -Raw | ConvertFrom-Json
        @{Width=$game.DisplayWidth; Height=$game.DisplayHeight; Scale=$game.UIScale; Fullscreen=$game.Fullscreen; Borderless=$game.WindowBorderless}
    }
    QHD { @{Width=2560; Height=1440; Scale=1.25} }
    Laptop { @{Width=1920; Height=1200; Scale=1.25} }
    Wide { $wide } Narrow { $narrow } Both { $wide; $narrow }
}
foreach ($screen in $screens) {
    $dimensions = "$($screen.Width)x$($screen.Height)"
    $reportPath = "$output/B1-$dimensions.json"
    if (Test-Path -LiteralPath $reportPath) { throw "结果已存在，使用新的评审目录：$reportPath" }
    $profile = "$taskRoot/artifacts/jiansu-b1-profile-$runId-$dimensions"
    $workshop = "$profile/isolated-workshop"
    New-Item -ItemType Directory -Force -Path "$profile/Players", "$profile/Worlds", "$profile/Mods", "$workshop/content/1281930" | Out-Null
    foreach ($kind in @('Players', 'Worlds')) {
        if ($FirstVisit -and $kind -eq 'Players') { continue }
        Get-ChildItem -LiteralPath "$seed/$kind" -File |
            Where-Object { $_.BaseName -eq '测试' -and $_.Extension -in @('.plr','.tplr','.wld','.twld') } |
            Copy-Item -Destination "$profile/$kind"
    }
    foreach ($mod in @('ZenithReborn', 'ZenithPrototypeCheck')) {
        Copy-Item -LiteralPath "$taskRoot/build-profile/Mods/$mod.tmod" -Destination "$profile/Mods/$mod.tmod"
    }
    '["ZenithReborn","ZenithPrototypeCheck"]' | Set-Content -Encoding utf8 "$profile/Mods/enabled.json"
    @{
        Language='zh-Hans'; Fullscreen=[bool]$screen.Fullscreen; WindowBorderless=[bool]$screen.Borderless; DisplayWidth=$screen.Width; DisplayHeight=$screen.Height
        AutoSave=$false; AutoPause=$false; VolumeMusic=0; VolumeSound=0; VolumeAmbient=0; UIScale=($screen.Scale ?? 1); LightingMode=3
        LastLaunchedVersion=279; LastLaunchedTModLoaderVersion='2026.10.3.1'; SeenFirstLaunchModderWelcomeMessage=$true
    } | ConvertTo-Json | Set-Content -Encoding utf8 "$profile/config.json"
    $settings = @{
        ZENITH_JIANSU_MOTION=if($Motion){'1'}else{'0'}
        ZENITH_JIANSU_FIRST=if($FirstVisit){'1'}else{'0'}
        ZENITH_JIANSU_GPU=$output; ZENITH_JIANSU_WIDTH=[string]$screen.Width; ZENITH_JIANSU_HEIGHT=[string]$screen.Height
        ZENITH_JIANSU_SCALE=([single]($screen.Scale ?? 1)).ToString([System.Globalization.CultureInfo]::InvariantCulture)
        ZENITH_JIANSU_ARRANGEMENT=if($Arrangement){'1'}else{'0'}
        ZENITH_JIANSU_HOSTING=if($Hosting){'1'}else{'0'}
        ZENITH_JIANSU_TRACKS=if($Tracks){'1'}else{'0'}
        ZENITH_JIANSU_V21=if($V21){'1'}else{'0'}
        ZENITH_JIANSU_SKY=if($Sky){'1'}else{'0'}
        ZENITH_JIANSU_BOOKS=if($Books){'1'}else{'0'}
        ZENITH_INK_FONT_GPU=$null; ZENITH_INFORMATION_GPU=$null; ZENITH_WOOD=$null; SDL_WINDOW_ACTIVATE_WHEN_SHOWN=if($Motion){'1'}else{'0'}
    }
    $loader = Join-Path $LoaderRoot 'dotnet/dotnet.exe'
    $arguments = @('tModLoader.dll','-nosteam','-steamworkshopfolder',('"{0}"' -f $workshop),'-tmlsavedirectory',('"{0}"' -f $profile))
    $process = Start-Process -FilePath $loader -ArgumentList $arguments -WorkingDirectory $LoaderRoot -PassThru -WindowStyle Hidden `
        -Environment $settings -RedirectStandardOutput "$output/B1-$dimensions-stdout.log" -RedirectStandardError "$output/B1-$dimensions-stderr.log"
    Write-Output "剑宿隔离图形客户端 $dimensions，PID $($process.Id)"
    if (-not $process.WaitForExit($(if ($Motion) { 300000 } else { 180000 }))) { throw "剑宿回放超时，看日志 $output；保留客户端正常退出" }
    $packageHash = (Get-FileHash -LiteralPath "$profile/Mods/ZenithReborn.tmod").Hash
    if ($Books) {
        # 三页探针：回执、运行时口径、每一步点击的前后状态和截图摘要都要齐，且受测包与隔离档里的一致。
        $booksPath = Join-Path $output "P-books-$dimensions.json"
        if (-not (Test-Path -LiteralPath $booksPath)) { throw "没有生成三页探针回执：$booksPath" }
        $booksReport = Get-Content -LiteralPath $booksPath -Raw | ConvertFrom-Json
        if ($booksReport.testedPackageSha256 -ne $packageHash -or $process.ExitCode -ne 0) { throw "三页探针回执与受测包不符：$booksPath" }
        # 每一步的页面状态断言与「没有缺字」都是硬条件：有任何一条不过，这一轮就不算通过。
        if (-not $booksReport.passed -or @($booksReport.failures).Count -gt 0 -or @($booksReport.missingGlyphs).Count -gt 0) {
            throw "三页探针有未通过的断言（$dimensions）：$(@($booksReport.failures) -join '；')；缺字：$(@($booksReport.missingGlyphs) -join ' ')。回执 $booksPath"
        }
        foreach ($shot in $booksReport.shots.PSObject.Properties) {
            if ((Get-FileHash -LiteralPath (Join-Path $output $shot.Name)).Hash.ToLowerInvariant() -ne $shot.Value) {
                throw "三页截图摘要不符：$($shot.Name)"
            }
        }
        Write-Output "三页探针 $dimensions 完成：$(@($booksReport.shots.PSObject.Properties).Count) 张截图，$(@($booksReport.log).Count) 条记录，回执 $booksPath"
        continue
    }
    if (-not (Test-Path -LiteralPath $reportPath)) { throw "没有生成本轮回执：$reportPath" }
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    if ($Motion) {
        if (!$report.passed -or $process.ExitCode -ne 0 -or $report.testedPackageSha256 -ne $packageHash -or
            $report.elapsedSeconds -lt 10 -or $report.frames -le 0) { throw "动效证据不完整：$reportPath" }
        $landing = $report.returnEvidence
        if (!$landing -or $landing.fromFilter -ne 2 -or $landing.finalFilter -ne 0 -or
            $landing.endX -ne $landing.rowX -or $landing.endY -ne $landing.rowY) { throw "取回落点与名牌不符：$reportPath" }
        foreach ($action in @('drag','selection')) {
            $rate = @($report.interactionRates | Where-Object action -eq $action)
            if ($rate.Count -ne 1 -or $rate[0].seconds -lt 10 -or $rate[0].frames -le 0) { throw "交互计帧缺失：$action" }
            Write-Output "剑宿 $dimensions，$action $($rate[0].fps) FPS"
        }
        Write-Output "剑宿 $dimensions，静置 $($report.elapsedSeconds) 秒，$($report.frames) 帧，$($report.fps) FPS，游戏时间推进 $($report.gameSeconds) 秒"
        continue
    }
    $imageHash = (Get-FileHash -LiteralPath (Join-Path $output $report.image)).Hash
    if (($Size -eq 'Native' -and $report.offscreen) -or [Math]::Abs($report.uiScale - ($screen.Scale ?? 1)) -gt 0.001) {
        throw "客户端实际分辨率或缩放与目标不符：$reportPath"
    }
    if (-not $report.passed -or ($Arrangement -and -not $report.arrangement.passed) -or ($Hosting -and -not $report.hosting.passed) -or ($Tracks -and -not $report.tracks.passed) -or
        $report.testedPackageSha256 -ne $packageHash -or
        $report.screenshotSha256 -ne $imageHash -or $process.ExitCode -ne 0) {
        throw "剑宿回放结果或摘要不符：$reportPath"
    }
    if ($FirstVisit -and (!$report.firstVisit -or $report.firstVisit.customPositions -ne 0 -or
        $report.firstVisit.preset -ne 0 -or (Get-FileHash -LiteralPath (Join-Path $output $report.firstVisit.image)).Hash -ne $report.firstVisit.sha256)) {
        throw "首次进入截图或阵型不符：$reportPath"
    }
    if ($Tracks) {
        $shots = @($report.trackScreenshots.PSObject.Properties)
        if ($shots.Count -ne 3) { throw "星轨截图数量不符：$reportPath" }
        foreach ($shot in $shots) {
            if ((Get-FileHash -LiteralPath (Join-Path $output $shot.Name)).Hash -ne $shot.Value) {
                throw "星轨截图摘要不符：$($shot.Name)"
            }
        }
    }
    Write-Output "PASS：$dimensions，旧界面往返切换，隔离剑魂与背包不变，受测包 $packageHash"
}
