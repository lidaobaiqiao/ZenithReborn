# 单机和联机隔离档读取同一份配套模组版本路径。
function Get-IsolatedTmlWorkshopPackages {
    param([string]$LoaderRoot)

    $workshop=Join-Path (Split-Path (Split-Path $LoaderRoot -Parent) -Parent) 'workshop/content/1281930'
    [ordered]@{
        HEROsMod=(Join-Path $workshop '2564645933/2026.7/HEROsMod.tmod')
        ImproveGame=(Join-Path $workshop '2797518634/2026.3/ImproveGame.tmod')
        SilkyUIFramework=(Join-Path $workshop '3403460014/2026.3/SilkyUIFramework.tmod')
        UpgradableZenith=(Join-Path $workshop '3339387093/2025.7/UpgradableZenith.tmod')
    }
}

# 读取正式启用清单，只把同名模组和自身的配置复制到专用联机档。
function Get-FlyingModSet {
    param([string]$TaskRoot,[string]$LoaderRoot)

    $formal=Join-Path $env:USERPROFILE 'Documents/My Games/Terraria/tModLoader'
    $enabledFile=Join-Path $formal 'Mods/enabled.json'
    $enabled=@(Get-Content -LiteralPath $enabledFile -Raw|ConvertFrom-Json)
    if('ZenithReborn' -notin $enabled -or @($enabled|Select-Object -Unique).Count -ne $enabled.Count){
        throw '正式启用清单缺少ZenithReborn或有重复项'
    }
    $published=Get-IsolatedTmlWorkshopPackages -LoaderRoot $LoaderRoot
    $packages=foreach($name in ($enabled+@('ZenithPrototypeCheck'))){
        if($name -notmatch '^[A-Za-z0-9_]+$'){throw "正式模组名不能用作本地文件：$name"}
        if($name -in @('ZenithReborn','ZenithPrototypeCheck')){
            $path=Join-Path $TaskRoot "build-profile/Mods/$name.tmod"
        }else{
            $path=Join-Path $formal "Mods/$name.tmod"
            if(-not(Test-Path -LiteralPath $path -PathType Leaf)){
                if(!$published.Contains($name)){throw "未找到已启用模组 $name 的本地包"}
                $path=$published[$name]
            }
        }
        [pscustomobject]@{name=$name;path=$path;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
    }
    $configs=foreach($file in Get-ChildItem -LiteralPath (Join-Path $formal 'ModConfigs') -Filter '*.json' -File){
        $owner=($file.Name -split '_',2)[0]
        if($owner -notin $enabled){continue}
        [pscustomobject]@{name=$file.Name;path=$file.FullName;sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}
    }
    [pscustomobject]@{
        formalEnabled=$enabled;formalEnabledSha256=(Get-FileHash -LiteralPath $enabledFile -Algorithm SHA256).Hash.ToLowerInvariant()
        packages=@($packages);configs=@($configs)
    }
}

function Copy-FlyingModSet {
    param($ModSet,[string]$Profile)

    $mods=Join-Path $Profile 'Mods'
    $configPath=Join-Path $Profile 'ModConfigs'
    New-Item -ItemType Directory -Force -Path $mods,$configPath|Out-Null
    foreach($package in $ModSet.packages){Copy-Item -LiteralPath $package.path -Destination (Join-Path $mods "$($package.name).tmod")}
    foreach($config in $ModSet.configs){
        $destination=Join-Path $configPath $config.name
        Copy-Item -LiteralPath $config.path -Destination $destination
        if((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $config.sha256){
            throw "配置在准备隔离档期间发生变化：$($config.name)"
        }
    }
    $ModSet.packages.name|ConvertTo-Json -AsArray|Set-Content -LiteralPath (Join-Path $mods 'enabled.json') -Encoding utf8
}

function Write-FlyingModSetManifest {
    param($ModSet,[string]$RunRoot)

    @{
        formalEnabled=$ModSet.formalEnabled;formalEnabledSha256=$ModSet.formalEnabledSha256
        packages=@($ModSet.packages|Select-Object name,sha256);configs=@($ModSet.configs|Select-Object name,sha256)
    }|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $RunRoot 'mod-set-expected.json') -Encoding utf8
}

function Read-FlyingModSetReports {
    param([string[]]$Roles,[string]$RunRoot)

    $reports=@{}
    foreach($role in $Roles){
        $file=Join-Path $RunRoot "mod-set-$role.json"
        if(Test-Path -LiteralPath $file){$reports[$role]=Get-Content -LiteralPath $file -Raw|ConvertFrom-Json}
    }
    return $reports
}
