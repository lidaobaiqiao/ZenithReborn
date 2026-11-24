import hashlib
import io
import json
import struct
import sys
import zlib
from pathlib import Path

def read_string(f):
    n = shift = 0
    while True:
        b = f.read(1)[0]
        n |= (b & 127) << shift
        if b < 128:
            break
        shift += 7
    return f.read(n).decode('utf-8')

def read_archive(path, *, require_unsigned=False):
    raw = Path(path).read_bytes()
    f = io.BytesIO(raw)
    assert f.read(4) == b'TMOD'
    loader = read_string(f)
    digest = f.read(20)
    signature = f.read(256)
    if require_unsigned and signature != bytes(256):
        raise ValueError('不能改写签名模组包')
    length = struct.unpack('<i', f.read(4))[0]
    start = f.tell()
    assert length == len(raw) - start
    assert hashlib.sha1(raw[start:]).digest() == digest
    name, version = read_string(f), read_string(f)
    count = struct.unpack('<i', f.read(4))[0]
    entries = []
    for _ in range(count):
        filename = read_string(f)
        size, stored_size = struct.unpack('<ii', f.read(8))
        entries.append(dict(name=filename, size=size, stored_size=stored_size))
    for e in entries:
        e['offset'] = f.tell()
        e['stored'] = f.read(e['stored_size'])
        assert len(e['stored']) == e['stored_size']
    assert f.tell() == len(raw)
    return loader, name, version, entries

def contents(e):
    data = zlib.decompress(e['stored'], -15) if e['size'] != e['stored_size'] else e['stored']
    assert len(data) == e['size']
    return data


def write_string(output, value):
    data = value.encode('utf-8')
    length = len(data)
    while length >= 128:
        output.write(bytes([(length & 127) | 128]))
        length >>= 7
    output.write(bytes([length]))
    output.write(data)


def release_info(data):
    # tModLoader 的 BuildProperties.ToBytes 将标记、单字符串、字符串表和 side 写入同一流。
    flags = {'noCompile', '!playableOnPreview', 'translationMod', 'libraryMod',
             '!hideCode', '!hideResources', 'includeSource'}
    strings = {'author', 'version', 'displayName', 'homepage', 'description', 'buildVersion', 'modSource', 'eacPath'}
    lists = {'dllReferences', 'modReferences', 'weakReferences', 'sortBefore', 'sortAfter'}
    stream = io.BytesIO(data)
    output = bytearray()
    while True:
        start = stream.tell()
        key = read_string(stream)
        if not key:
            if stream.tell() != len(data):
                raise ValueError('Info 结束标记后还有内容')
            return bytes(output) + b'\0'
        if key in strings:
            read_string(stream)
        elif key in lists:
            while read_string(stream):
                pass
        elif key == 'side':
            if not stream.read(1):
                raise ValueError('Info 缺少 side 的值')
        elif key not in flags:
            raise ValueError(f'未识别的模组 Info 字段：{key}')
        # 开发机的源码与热重载符号路径不进入发布包。保留调试符号文件本身。
        if key not in {'modSource', 'eacPath'}:
            output.extend(data[start:stream.tell()])


def write_reproducible_package(source, destination, expected_name):
    loader, name, version, entries = read_archive(source, require_unsigned=True)
    if name != expected_name:
        raise ValueError(f'模组名不符：{name}')
    by_name = {entry['name']: entry for entry in entries}
    if len(by_name) != len(entries) or 'Info' not in by_name:
        raise ValueError('模组包缺少 Info 或存在重名条目')
    info = release_info(contents(by_name['Info']))
    by_name['Info'] = dict(name='Info', size=len(info), stored_size=len(info), stored=info)
    ordered = sorted(by_name.values(), key=lambda entry: entry['name'])
    body = io.BytesIO()
    write_string(body, name)
    write_string(body, version)
    body.write(struct.pack('<i', len(ordered)))
    for entry in ordered:
        write_string(body, entry['name'])
        body.write(struct.pack('<ii', entry['size'], entry['stored_size']))
    for entry in ordered:
        body.write(entry['stored'])
    payload = body.getvalue()
    with Path(destination).open('wb') as target:
        target.write(b'TMOD')
        write_string(target, loader)
        target.write(hashlib.sha1(payload).digest())
        target.write(bytes(256))
        target.write(struct.pack('<i', len(payload)))
        target.write(payload)

if __name__ == '__main__':
    loader, name, version, entries = read_archive(sys.argv[1])
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    info = dict(loader=loader, name=name, version=version, entries=[{k:v for k,v in e.items() if k != 'stored'} for e in entries])
    (out/'archive-index.json').write_text(json.dumps(info, ensure_ascii=False, indent=2), encoding='utf-8')
    selected = [e for e in entries if e['name'].endswith(('.dll','.hjson','.cs','.json')) or e['name'] == 'Info']
    for e in selected:
        target = out/e['name']
        assert target.resolve().is_relative_to(out.resolve())
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(contents(e))
    print(json.dumps(dict(loader=loader, name=name, version=version, files=len(entries), extracted=len(selected))))
