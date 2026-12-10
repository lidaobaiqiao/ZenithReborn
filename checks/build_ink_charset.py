# -*- coding: utf-8 -*-
"""汇总模组界面会显示的字符，供 checks/build_ink_font_atlas.js 烘焙字形图集。
来源：ZenithReborn 下 .cs 源码里字符串字面量中的非 ASCII 字符，加上本地化文件的全部非 ASCII 字符。
只看字符串字面量而不看注释，是为了让图集保持在几十 KB 量级；漏掉的字符运行时会被跳过，
所以新增文案后要重跑本脚本并重新烘焙。
用法：python checks/build_ink_charset.py  → 写出 artifacts/ink-charset.txt"""
import glob
import io
import os
import re

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
OUT = os.path.join(ROOT, "artifacts", "ink-charset.txt")
EXTRA = "·，。；：、「」『』（）"
# 字形夹具 InkFontRenderCheck 自己使用的示例文字
EXTRA += "铜短剑矿石族主攻其一剑宿挥臂时这一颗星自己位列第相邻即连成轨位愈高亮击败骷髅王解三道封印伤害暴击击退对照原版字体"
LITERAL = re.compile(r'"((?:[^"\\\n]|\\.)*)"')

chars = set(EXTRA)
files = 0
for f in glob.glob(os.path.join(ROOT, "ZenithReborn", "**", "*.cs"), recursive=True):
    files += 1
    with io.open(f, encoding="utf-8", errors="ignore") as fh:
        for m in LITERAL.finditer(fh.read()):
            chars |= {c for c in m.group(1) if ord(c) > 127 and not c.isspace()}
for f in glob.glob(os.path.join(ROOT, "ZenithReborn", "**", "*.hjson"), recursive=True):
    files += 1
    with io.open(f, encoding="utf-8", errors="ignore") as fh:
        chars |= {c for c in fh.read() if ord(c) > 127 and not c.isspace()}

os.makedirs(os.path.dirname(OUT), exist_ok=True)
with io.open(OUT, "w", encoding="utf-8") as fh:
    fh.write("".join(sorted(chars)))
print(f"字符集 {len(chars)} 个字符，来自 {files} 个文件 → {os.path.relpath(OUT, ROOT)}")
