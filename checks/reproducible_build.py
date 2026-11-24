"""用固定 .NET SDK 编译，在 tModLoader 原生封装后输出可复现发布包。"""

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path

from source_archive import production_files
from tmod_archive import contents, read_archive, write_reproducible_package

SDK_VERSION = '8.0.426'
NAME = 'ZenithReborn'
ROOT = Path(__file__).resolve().parent.parent


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def loader_root(root):
    if location := os.environ.get('ZENITH_TML_ROOT'):
        return Path(location)
    config = root / 'local.props'
    if config.exists():
        entries = ET.parse(config).iterfind('.//TmlRoot')
        values = [entry.text.strip() for entry in entries if entry.text and entry.text.strip()]
        if values:
            return Path(values[-1])
    return Path('E:/SteamLibrary/steamapps/common/tModLoader')


def run_logged(command, working_dir, log):
    with log.open('wb') as stream:
        result = subprocess.run(command, cwd=working_dir, stdout=stream, stderr=subprocess.STDOUT)
    if result.returncode:
        raise RuntimeError(f'构建失败，退出码 {result.returncode}，日志 {log}')


def build(root, work, loader, dotnet):
    root, work, loader, dotnet = (path.resolve() for path in (root, work, loader, dotnet))
    if work.is_relative_to(root / NAME):
        raise ValueError('构建输出必须在生产源码目录之外')
    sdk = dotnet.parent / 'sdk' / SDK_VERSION
    msbuild, loader_dll = sdk / 'MSBuild.dll', loader / 'tModLoader.dll'
    if not msbuild.is_file() or not loader_dll.is_file():
        raise FileNotFoundError(f'需要 .NET SDK {SDK_VERSION} 和本机 tModLoader：{msbuild}；{loader_dll}')
    work.mkdir(parents=True, exist_ok=False)
    for path in production_files(root):
        staging = work / path.relative_to(root)
        staging.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, staging)
    source = work / NAME
    profile, workshop, offline = (work / path for path in ('native-profile', 'workshop', 'offline-feed'))
    (profile / 'Mods').mkdir(parents=True)
    (workshop / 'content' / '1281930').mkdir(parents=True)
    offline.mkdir()
    run_logged([str(dotnet), str(msbuild), str(source / f'{NAME}.csproj'), '-restore', '-nologo', '-verbosity:minimal',
                '-p:Configuration=Release', '-p:BuildMod=false', f'-p:TmlRoot={loader}',
                f'-p:PathMap={source}=/_/{NAME}', f'-p:RestoreSources={offline}', '-p:NuGetAudit=false',
                '-p:Deterministic=true', '-p:DebugType=portable', '-p:UseSharedCompilation=false',
                '-p:ImportDirectoryBuildProps=false', '-p:ImportDirectoryBuildTargets=false'], work, work / 'compile.log')
    assembly = source / 'bin' / 'Release' / 'net8.0' / f'{NAME}.dll'
    native_host = loader / 'dotnet' / dotnet.name
    run_logged([str(native_host), str(loader_dll), '-server', '-nosteam', '-steamworkshopfolder', str(workshop),
                '-build', str(source), '-eac', str(assembly), '-tmlsavedirectory', str(profile)], loader, work / 'bundle.log')

    native = profile / 'Mods' / f'{NAME}.tmod'
    package = work / f'{NAME}.tmod'
    write_reproducible_package(native, package, NAME)
    loader_version, _, version, entries = read_archive(package, require_unsigned=True)
    files = {row['name']: row for row in entries}
    symbol = assembly.with_suffix('.pdb')
    if contents(files[assembly.name]) != assembly.read_bytes() or contents(files[symbol.name]) != symbol.read_bytes():
        raise RuntimeError('封装内容与确定性编译输出不一致')
    result = dict(version=version, loader=loader_version, sdk=SDK_VERSION, package=package.name,
                  sha256=digest(package), nativeSha256=digest(native), entries=len(files),
                  assemblySha256=digest(assembly), symbolsSha256=digest(symbol), loaderSha256=digest(loader_dll),
                  compilerSha256=digest(sdk / 'Roslyn' / 'bincore' / 'csc.dll'),
                  targetsSha256=digest(loader / 'tMLMod.targets'))
    (work / 'reproducible-build.json').write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-root', type=Path, default=ROOT)
    parser.add_argument('--work-dir', type=Path, required=True)
    parser.add_argument('--tml-root', type=Path)
    parser.add_argument('--dotnet', type=Path)
    options = parser.parse_args()
    sdk_host = options.dotnet or shutil.which('dotnet')
    if not sdk_host:
        raise SystemExit(f'找不到 dotnet，请安装 SDK {SDK_VERSION} 或指定 --dotnet')
    print(json.dumps(build(options.source_root, options.work_dir,
                           options.tml_root or loader_root(options.source_root), Path(sdk_host)), indent=2))
