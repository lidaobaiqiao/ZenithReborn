# -*- coding: utf-8 -*-
"""生成剑宿的分字集，或校验已烘焙的图集（不需要本机字体）。

字集取自界面上真正会显示的文字。只写日志或供检查工具读取的文字不算，
在字面量所在行的行尾注释「诊断文字不上屏」即可，被跳过的文字每次都会打印出来。
"""

import argparse
import re
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "ZenithReborn"
ATLAS = SOURCE / "Assets/UI/Ink"
OUTPUT = ROOT / "artifacts"
BUDGET = 16 * 1024 * 1024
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
    # 标题只收图鉴武器名和剑宿文案；正文同时覆盖复用的界面说明、族名和获取提示。
    shared = jiansu + [catalogue, fixture]
    shared += [SOURCE / name for name in ("WeaponFamilyTags.cs", "SlotProgression.cs", "Progression.cs",
                                         "BondSnapshot.cs", "LivingArmamentProgression.cs")]
    # 右栏能力说明直接复用这些规则全文，正文图集必须覆盖，不能只收短名。
    shared.append(SOURCE / "WeaponFamilies.cs")
    rules = ("PrehardOreTypes", "EarlySwordRules", "CavernSwordRules", "MainlineSwordRules",
             "PhaseSwordRules", "HardOreTypes", "FalconBreakerRules")
    ability = [text for rule in rules for text in literals(SOURCE / (rule + ".cs"))]
    locale = (SOURCE / "Localization/zh-Hans.hjson").read_text(encoding="utf-8-sig")
    body = characters([TITLES, JIANSU_COPY, locale, *(s for path in shared for s in literals(path))])
    reading = body | characters(ability)
    return {"InkTitle": characters([TITLES, *names, *sample_titles, *preview_titles]), "InkBody": reading, "InkKai": body}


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
