# -*- coding: utf-8 -*-
"""读出游戏自带的简体中文名（物品名、NPC 名），供剑宿字集对账。

剑宿界面会直接显示 Item.Name、NPC 名这类由游戏本地化提供的名字，它们不在模组源码的字面量里，
只收源码字面量会漏字。这里不依赖 .NET 运行时：按 PE 与 CLI 文件头找到程序集内嵌的资源，
取出简体中文的 Items.json 与 NPCs.json，再按模组源码里引用到的 ItemID.X / NPCID.X 挑出用到的名字。
词缀不用收：Item.Name 不带词缀（词缀只在悬停名 HoverName 里），剑宿画的是 Item.Name。
"""

import json
import os
import re
import struct
from pathlib import Path

# 与 checks/run_wood_checks.ps1 的默认值一致
DEFAULT_ROOT = "E:/SteamLibrary/steamapps/common/tModLoader"
CULTURE = "zh_Hans"


def loader_root(repo_root):
    """tModLoader 安装目录：环境变量 ZENITH_TML_ROOT > 仓库根 local.props 的 TmlRoot > 默认值。"""
    value = os.environ.get("ZENITH_TML_ROOT")
    if value:
        return Path(value)
    props = Path(repo_root) / "local.props"
    if props.exists():
        # PropertyGroup 与 TmlRoot 都可能是数组：跳过空项后取最后一个，与 MSBuild 同名属性后者覆盖前者的语义一致
        found = re.findall(r"<TmlRoot>\s*(.*?)\s*</TmlRoot>", props.read_text(encoding="utf-8-sig"), re.S)
        if found:
            return Path(found[-1])
    return Path(DEFAULT_ROOT)


def embedded_resource(data, name):
    """从程序集字节里取出一个内嵌资源。data 是 tModLoader.dll 的全部字节。"""
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    section_count = struct.unpack_from("<H", data, pe + 6)[0]
    optional_size = struct.unpack_from("<H", data, pe + 20)[0]
    optional = pe + 24
    # 可选头的目录表：PE32 从第 96 字节开始，PE32+ 从第 112 字节开始；第 14 项是 CLI 头
    directory = optional + (112 if struct.unpack_from("<H", data, optional)[0] == 0x20B else 96)
    sections = []
    for i in range(section_count):
        # 节头：名字 8 字节，其后依次是虚拟大小、虚拟地址、原始大小、原始偏移
        row = optional + optional_size + i * 40 + 8
        virtual_size, address, raw_size, raw_at = struct.unpack_from("<IIII", data, row)
        sections.append((address, max(virtual_size, raw_size), raw_at))

    def offset(rva):
        for address, size, raw_at in sections:
            if address <= rva < address + size:
                return rva - address + raw_at
        raise ValueError(f"虚拟地址 {rva:#x} 不在任何节里")

    cli = offset(struct.unpack_from("<I", data, directory + 14 * 8)[0])
    resources, resources_size = struct.unpack_from("<II", data, cli + 24)
    meta = offset(struct.unpack_from("<I", data, cli + 8)[0])
    version_length = struct.unpack_from("<I", data, meta + 12)[0]
    stream_count = struct.unpack_from("<H", data, meta + 18 + version_length)[0]
    # 元数据根之后依次是各条流的表头：偏移、大小、以 0 结尾且补齐到 4 字节的名字
    tables = strings = None
    header = meta + 20 + version_length
    for _ in range(stream_count):
        stream_offset, stream_size = struct.unpack_from("<II", data, header)
        end = data.index(b"\0", header + 8)
        if data[header + 8:end] == b"#~":
            tables = (meta + stream_offset, meta + stream_offset + stream_size)
        elif data[header + 8:end] == b"#Strings":
            strings = (meta + stream_offset, meta + stream_offset + stream_size)
        header = (end + 4) & ~3
    if tables is None or strings is None:
        raise ValueError("程序集缺少元数据表流或字符串堆")
    # 资源名在字符串堆里；资源表的一行是「数据偏移、标志、名字索引、所属文件」，所属文件为空值即内嵌资源
    needle = b"\0" + name.encode("utf-8") + b"\0"
    at = data.find(needle, strings[0], strings[1])
    if at < 0:
        raise KeyError(name)
    index = at + 1 - strings[0]
    base = offset(resources)
    # 名字索引宽度跟字符串堆大小走（超过 65536 字节就是 4 字节）。「所属文件」是文件表的行号，0 即内嵌资源，
    # 通常只有 2 字节。这里不去解析整张表的各列宽度，几种排法依次找：
    # 数据偏移必须落在资源区内、长度为正，才算找到这一行。
    for name_width, file_width in ((4, 2), (4, 4), (2, 2)):
        if name_width == 2 and index > 0xFFFF:
            continue
        target = struct.pack("<I" if name_width == 4 else "<H", index) + b"\0" * file_width
        row = data.find(target, tables[0], tables[1])
        while row >= 8:
            blob = base + struct.unpack_from("<I", data, row - 8)[0]
            length = struct.unpack_from("<I", data, blob)[0] if blob + 4 <= base + resources_size else 0
            if 0 < length <= resources_size and blob + 4 + length <= base + resources_size:
                return data[blob + 4:blob + 4 + length]
            row = data.find(target, row + 1, tables[1])
    raise KeyError(name)


def game_names(repo_root, sources):
    """模组源码里引用到的原版物品与 NPC 的简体中文名。sources 是全部 C# 源码拼成的文本。

    返回 {"Items": [...], "NPCs": [...]}。Item.Name、Lang.GetItemNameValue 取到的就是这些名字。
    """
    dll = loader_root(repo_root) / "tModLoader.dll"
    if not dll.exists():
        raise FileNotFoundError(f"找不到游戏程序集 {dll}，无法取游戏内的中文名；可用环境变量 ZENITH_TML_ROOT 指定安装目录")
    data = dll.read_bytes()
    wanted = (("Items", "ItemName", r"\bItemID\.([A-Za-z0-9_]+)"),
              ("NPCs", "NPCName", r"\bNPCID\.([A-Za-z0-9_]+)"))
    names = {}
    for kind, section, pattern in wanted:
        table = json.loads(embedded_resource(data, f"Terraria.Localization.Content.{CULTURE}.{kind}.json").decode("utf-8-sig"))[section]
        # ItemID.Search、NPCID.Sets 这类不是具体物品或 NPC 的成员，表里没有对应名字，自然跳过
        names[kind] = [table[key] for key in sorted(set(re.findall(pattern, sources))) if key in table]
    return names
