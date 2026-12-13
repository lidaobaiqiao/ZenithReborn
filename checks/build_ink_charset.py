# -*- coding: utf-8 -*-
"""生成剑宿的分字集，或校验已烘焙的图集（不需要本机字体）。

字集取自界面上真正会显示的文字。只写日志或供检查工具读取的文字不算，
在字面量所在行的行尾注释「诊断文字不上屏」即可，被跳过的文字每次都会打印出来。
标题与画景题名只收名字；正文与楷体收全模组的字面量、本地化，以及游戏自带的简体中文名
（物品名、NPC 名，见 checks/game_names.py，需要本机装有 tModLoader）。
"""

import argparse
import re
import struct
from pathlib import Path

import game_names

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "ZenithReborn"
ATLAS = SOURCE / "Assets/UI/Ink"
OUTPUT = ROOT / "artifacts"
BUDGET = 24 * 1024 * 1024
ASCII = "".join(chr(cp) for cp in range(33, 127))
CSharpToken = re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|"((?:[^"\\\n]|\\.)*)"')
NAME = re.compile(r'\bW\(\s*\d+\s*,\s*ItemID\.\w+\s*,\s*"([^"]+)"')
SAMPLE_TITLE = re.compile(r'\bconst string (?:Title|Seal)\s*=\s*"([^"]+)"')
PREVIEW_TITLE = re.compile(r'\b(?:JText\(jTitle,\s*|JSeal\([^\n"]*)"([^"]+)"')
UNICODE_ESCAPE = re.compile(r'(?<!\\)\\(?:u([a-fA-F0-9]{4})|U([a-fA-F0-9]{8}))')
# 只写日志或供检查工具读取、不会画到界面上的文字，在字面量所在行的行尾写这条注释，采集时跳过。
DIAGNOSTIC = "诊断文字不上屏"
skipped = []

# B 稿已确认的静态字样先进入字集。接入绘制后，同名源码文件会直接参与检查。
TITLES = "天顶剑魂 剑宿 星 剑阵 特性 成长 环境 图鉴"
JIANSU_COPY = (
    "剑阵 特性 成长 环境 图鉴 排布 寄宿 关闭 剑库 阵型 同心环 北斗 剑锋 归位 "
    "主星·主攻位 辅星·支援位 特星·奖励位 暗星·未解锁 新星已亮起 松手，即寄宿为辅星 "
    "列剑为宿，聚星成阵 伤害 暴击 击退 在阵中 成轨 族阶位 下一目标 取回剑库 "
    "角亢氐房心尾箕斗牛女虚危室壁奎娄胃昴毕觜参井鬼柳星张翼轸"
)


def literals(path):
    text = path.read_text(encoding="utf-8-sig")
    for match in CSharpToken.finditer(text):
        literal = match.group(1)
        if literal is None:
            continue
        end = text.find("\n", match.end())
        if DIAGNOSTIC in text[match.end():end if end >= 0 else len(text)]:
            skipped.append((path.name, literal))
            continue
        yield UNICODE_ESCAPE.sub(lambda escape: chr(int(escape[1] or escape[2], 16)), literal)


def characters(strings):
    return {char for string in strings for char in string if not char.isspace()} | set(ASCII)


def collect():
    catalogue = SOURCE / "WeaponCatalogue.cs"
    names = NAME.findall(catalogue.read_text(encoding="utf-8-sig"))
    if not names:
        raise ValueError("武器图鉴没有可索引的名称")
    jiansu = sorted(SOURCE.glob("SoulUIJiansu*.cs"))
    preview_titles = [title for path in jiansu for title in PREVIEW_TITLE.findall(path.read_text(encoding="utf-8-sig"))]
    fixture = ROOT / "checks/ZenithPrototypeCheck/InkFontRenderCheck.cs"
    sample_titles = SAMPLE_TITLE.findall(fixture.read_text(encoding="utf-8-sig"))
    # 正文与楷体收全模组的字面量、本地化和游戏内的中文名。
    # 页面上画出来的不只是界面文件里的文案，还有规则、旅程、记忆、环境、诅咒这些数据文件里的整段文字，
    # 以及 Item.Name、NPC 名这类游戏本地化给出的名字。按文件挑来源漏过字（封印名、环境机制名、鼠标与屏幕的说明
    # 都曾缺字，缺的字退回游戏字体，同一行里粗细和基线都不一样），所以不再挑，源码里的字面量一律收进来。
    # obj、bin 是编译产物，不算源码。
    sources = sorted(path for path in SOURCE.rglob("*.cs") if not {"obj", "bin"} & set(path.relative_to(SOURCE).parts))
    if not sources:
        raise ValueError("模组源码目录里没有 C# 文件")
    locale = (SOURCE / "Localization/zh-Hans.hjson").read_text(encoding="utf-8-sig")
    game = game_names.game_names(ROOT, "\n".join(path.read_text(encoding="utf-8-sig") for path in sources))
    everything = characters([TITLES, JIANSU_COPY, locale, *game["Items"], *game["NPCs"],
                             *(string for path in sources for string in literals(path))])
    environment = (SOURCE / "EnvironmentAttributes.cs").read_text(encoding="utf-8-sig")
    realm_names = re.findall(r'Define\(SwordEnvironment\.\w+,"[^"]+","([^"]+)"\)', environment)
    if not realm_names:
        raise ValueError("环境题名字集为空")
    # 题名只绘制实际环境名称，不要求字库包含 ASCII 或其他界面用字。
    realm = {c for name in realm_names for c in name if not c.isspace()}
    # 标题收图鉴名、印章与预览标题。剑籍的标题行和剑名印章画的是游戏里的物品名（Item.Name，
    # CatalogueName 取 Lang.GetItemNameValue），不是图鉴自己写的名字，两者可能不同字，所以游戏物品名也要进标题图集。
    # Item.Name 不带词缀，词缀只在悬停名里，剑宿不画悬停名，所以词缀不收。
    return {"InkTitle": characters([TITLES, *names, *game["Items"], *sample_titles, *preview_titles]),
            "InkBody": everything, "InkKai": everything, "RealmTitle": realm}


def inspect(name, required):
    path = ATLAS / name
    png = path.with_suffix(".png").read_bytes()
    if png[:16] != b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR" or png[24:26] != b"\x08\x06":
        raise ValueError(f"{name} 必须是 8 位 RGBA PNG")
    width, height = struct.unpack_from(">II", png, 16)
    metrics = path.with_suffix(".bin").read_bytes()
    if len(metrics) < 11 or metrics[:5] != b"INKF1":
        raise ValueError(f"{name} 度量文件头无效")
    count = struct.unpack_from("<H", metrics, 9)[0]
    if len(metrics) != 11 + count * 24:
        raise ValueError(f"{name} 度量字形计数不符")
    present = set()
    for code, x, y, w, h, *_ in struct.iter_unpack("<IHHHHfff", metrics[11:]):
        char = chr(code)
        if char in present or w == 0 or h == 0 or x + w > width or y + h > height:
            raise ValueError(f"{name} 度量无效 U+{code:04X} {char}")
        present.add(char)
    missing = sorted(required - present)
    size = width * height * 4
    print(f"{name}：{len(required)} 字，{width}×{height}，{size / 2**20:.2f} MiB")
    if missing:
        print(f"{name} 缺字：{' '.join(f'{char}(U+{ord(char):04X})' for char in missing)}")
        print(f"    缺字若来自只写日志或供检查读取的文字，在其字面量所在行的行尾注释「{DIAGNOSTIC}」；界面上要显示的文字必须补进图集。")
    return size, not missing


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="检查已生成的字形度量和图集预算")
    args = parser.parse_args()
    subsets = collect()
    # 跳过了哪些文字始终打印出来，避免把真正的界面文案误标成诊断文字。
    for name, literal in skipped:
        print(f"{DIAGNOSTIC}：{name}「{literal}」")
    if args.check:
        reports = [inspect(name, required) for name, required in subsets.items()]
        total = sum(size for size, _ in reports)
        print(f"字形图集合计：{total:,} 字节 / {BUDGET:,} 字节")
        return int(total > BUDGET or not all(ok for _, ok in reports))
    OUTPUT.mkdir(exist_ok=True)
    for name, required in subsets.items():
        path = OUTPUT / f"{name}-charset.txt"
        path.write_text("".join(sorted(required)), encoding="utf-8")
        print(f"{name}：{len(required)} 字 → {path.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
