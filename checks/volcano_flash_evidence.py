"""核对火山无伤短闪的三端共同身份和实际截图，不把它当作伤害弹体。"""
import json
import sys
from pathlib import Path

from catalogue_evidence import image_matches


def verify(root):
    root = Path(root)
    summary = json.loads((root / "multiplayer.json").read_text(encoding="utf-8-sig"))
    if summary.get("passed") is not True or summary.get("actualDedicatedServer") is not True or summary.get("actualClients") != 2:
        raise ValueError("未证明真实专服与两个客户端完成")
    data = {role: json.loads((root / f"{role}.json").read_text(encoding="utf-8-sig"))
            for role in ("server", "owner", "observer")}
    hashes = {record.get("productionPackageSha256") for record in data.values()}
    if len(hashes) != 1 or not next(iter(hashes), None):
        raise ValueError("三端生产包不同")
    owner = data["owner"]["player"]
    soul = data["owner"]["ownerSoulId"]
    for role, record in data.items():
        if record.get("passed") is not True or record.get("state") != "completed" or record.get("metadataErrors") != 0 or \
                record.get("role") != role or record.get("netMode") != (2 if role == "server" else 1) or record.get("actualClients") != 2:
            raise ValueError(f"{role} 未完成或来源错误")
    fields = ("projectile", "sourceWeapon", "hostSlot", "primaryOrdinal", "soulId", "damage", "friendly", "hostile")
    for index, name in ((6, "volcano-own"), (7, "volcano-support")):
        rows = {}
        for role, record in data.items():
            case = record["cases"][index]
            if case.get("name") != name or case.get("sourceErrors") != 0 or case.get("volcanoFlashes", 0) <= 0 or case.get("volcanoFlashFrames", 0) <= 0:
                raise ValueError(f"{role}/{name} 缺少有效短闪")
            samples = case.get("flashSources", [])
            if not samples or any(s.get("owner") != owner or s.get("soulId") != soul or s.get("damage") != 0 or
                                  s.get("friendly") is not False or s.get("hostile") is not False for s in samples):
                raise ValueError(f"{role}/{name} 短闪来源或无伤合同错误")
            rows[role] = {(s["owner"], s["identity"]): s for s in samples}
            if role != "server":
                screenshot = root / case["screenshot"]
                if not screenshot.resolve().is_relative_to(root.resolve()) or not image_matches(screenshot, case["screenshotSha256"], (960, 720)):
                    raise ValueError(f"{role}/{name} 截图缺失或摘要错误")
        common = set.intersection(*(set(row) for row in rows.values()))
        if not common:
            raise ValueError(f"{name} 没有三端共同短闪身份")
        for key in common:
            expected = tuple(rows["owner"][key].get(field) for field in fields)
            if any(tuple(rows[role][key].get(field) for field in fields) != expected for role in ("server", "observer")):
                raise ValueError(f"{name}/{key} 短闪来源不一致")
            sample = rows["owner"][key]
            slot = sample.get("hostSlot")
            phase_types = (198, 199, 200, 201, 202, 203)
            weapon = phase_types[slot] if type(slot) is int and 0 <= slot < 6 else {6: 121 if index == 6 else 1166, 7: 24, 8: 3508, 9: 2745}.get(slot)
            if weapon is None or sample.get("sourceWeapon") != weapon or sample.get("primaryOrdinal") != slot or \
                    (index == 6 and (slot != 6 or weapon != 121)) or (index == 7 and weapon == 121):
                raise ValueError(f"{name}/{key} 真实主槽或支援来源无效")
        hits = data["owner"]["cases"][index]
        if hits.get("earlyHits", 0) <= 0 or hits.get("earlyDamage", 0) <= 0:
            raise ValueError(f"{name} 没有拥有端实际火山命中")
        print(f"{name}: 三端共同无伤短闪 {len(common)}，拥有端实际火山命中 {hits['earlyHits']} 次")
    print(f"PASS: 火山视觉与实际伤害分别取证；生产包 {next(iter(hashes))}")
    return True


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("用法：python checks/volcano_flash_evidence.py <运行输出目录>")
    try:
        verify(sys.argv[1])
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit(str(error))
