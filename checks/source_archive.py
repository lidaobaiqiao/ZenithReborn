"""打包工作区发布源码，固定目录顺序、压缩级别和 ZIP 文件属性。"""

import argparse
from pathlib import Path
from tempfile import NamedTemporaryFile
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

BUILD_FOLDERS = {'bin', 'obj', '__pycache__'}
SOURCE_FOLDERS = ('ZenithReborn', 'docs', 'checks', 'VfxLibrary', 'tools')
WITHDRAWN_ASSETS = ('OniCrimsonSlash.fx', 'OniCrimsonSlash.fxc', 'NoiseSoft01.rawimg', 'SlashBrush01.rawimg')


def production_files(root):
    source = root / 'ZenithReborn'
    return sorted(path for path in source.rglob('*')
                  if path.is_file() and not BUILD_FOLDERS.intersection(path.relative_to(source).parts))


def archive_files(root):
    files = [root / name for name in ('README.md', 'AGENTS.md', 'CODEBUDDY.md')]
    files.extend(production_files(root))
    for folder in SOURCE_FOLDERS[1:]:
        for path in (root / folder).rglob('*'):
            relative = path.relative_to(root)
            if folder == 'tools' and (relative.parts[1] in ('decomp', 'ilspy') or
                                      path.suffix.lower() in ('.dll', '.exe', '.pdb', '.zip', '.tmod')):
                continue
            if path.is_file() and not BUILD_FOLDERS.intersection(relative.parts):
                files.append(path)
    return sorted(files, key=lambda path: path.relative_to(root).as_posix())


def write_source_archive(root, destination):
    root, destination = Path(root), Path(destination)
    files = archive_files(root)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with NamedTemporaryFile(dir=destination.parent, suffix='.zip', delete=False) as temporary:
        pending = Path(temporary.name)
    try:
        with ZipFile(pending, 'w') as archive:
            for path in files:
                name = path.relative_to(root).as_posix()
                if name.endswith(WITHDRAWN_ASSETS):
                    raise ValueError(f'源码归档含已撤下的材质：{name}')
                info = ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
                info.create_system = 3
                info.external_attr = 0o100644 << 16
                archive.writestr(info, path.read_bytes(), compress_type=ZIP_DEFLATED, compresslevel=6)
        with ZipFile(pending) as archive:
            invalid = archive.testzip()
            if invalid is not None:
                raise ValueError(f'源码归档校验失败：{invalid}')
        pending.replace(destination)
    finally:
        pending.unlink(missing_ok=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-root', type=Path, default=Path(__file__).resolve().parent.parent)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    write_source_archive(args.source_root, args.output)
