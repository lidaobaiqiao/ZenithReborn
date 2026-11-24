#!/usr/bin/env python3
"""对照各场景三个真实进程的同一弹体首见身份，不启动游戏，也不改游戏数据。"""

import json
import sys
from pathlib import Path


EXPECTED = {
    "dusk-own": ("DuskArc",), "dusk-support": ("DuskArc",),
    "night-own": ("NightArc", "NightSpin"), "night-support": ("NightArc", "NightSpin"),
    "day-own": ("DayArc", "DayVisual"), "day-support": ("DayArc", "DayVisual"),
    "terra-own": ("TerraCore",), "terra-support": ("TerraCore",),
    "terra-confluence": ("TerraCore", "TerraEcho"),
}
KEY_FIELDS = ("owner", "identity", "type", "role")
VALUE_FIELDS = ("support", "basis", "critChance", "soulId", "sourceWeapon", "hostSlot", "primaryOrdinal")


def main(root: Path) -> int:
    data = {role: json.loads((root / f"{role}.json").read_text(encoding="utf-8-sig"))
            for role in ("server", "owner", "observer")}
    errors = []
    hashes = {row.get("productionPackageSha256") for row in data.values()}
    if len(hashes) != 1 or not next(iter(hashes), None):
        errors.append("三端生产包哈希不一致或缺失")
    names = [case.get("name") for case in data["owner"].get("cases", [])]
    previous = list(EXPECTED)[2:]
    if names not in (previous, list(EXPECTED)):
        errors.append("拥有端场景名册不完整或顺序错误")
    for side, report in data.items():
        if not report.get("passed") or report.get("state") != "completed" or [case.get("name") for case in report.get("cases", [])] != names:
            errors.append(f"{side}: 夹具未完成、未通过或场景名册不一致")
    if errors:
        print("\n".join(errors))
        return 1
    for index, name in enumerate(names):
        roles = EXPECTED[name]
        for role in roles:
            rows = {}
            for side, report in data.items():
                selected = (sample for sample in report["cases"][index]["sources"] if sample.get("role") == role)
                rows[side] = {tuple(s.get(field) for field in KEY_FIELDS): s for s in selected}
            common = set.intersection(*(set(samples) for samples in rows.values()))
            if not common:
                errors.append(f"阶段 {index} / {role}: 三端没有同一个弹体身份")
                continue
            for key in common:
                baseline = tuple(rows["owner"][key].get(field) for field in VALUE_FIELDS)
                for side in ("server", "observer"):
                    if tuple(rows[side][key].get(field) for field in VALUE_FIELDS) != baseline:
                        errors.append(f"阶段 {index} / {role} / {key}: {side} 载荷与拥有端不一致")
            print(f"阶段 {index} / {role}: 三端共同身份 {len(common)} 个")
    if errors:
        print("\n".join(errors))
        return 1
    print("PASS: 三端相同包且每阶段每角色至少一个共同身份与来源载荷一致；仍须人工检查命中、截图和时序。")
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("用法：python compare.py <运行输出目录>")
    raise SystemExit(main(Path(sys.argv[1])))
