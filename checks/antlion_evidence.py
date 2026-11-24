"""核验颌骨剑两场景的三端同包、共同弹体身份、来源和实际截图。"""
import json
import sys
from pathlib import Path

from catalogue_evidence import image_matches


def verify(root):
    root = Path(root)
    summary = json.loads((root / "multiplayer.json").read_text(encoding="utf-8-sig"))
    if summary.get("passed") is not True or summary.get("actualDedicatedServer") is not True or summary.get("actualClients") != 2:
        raise ValueError("未证明真实专服和两个客户端完成场景")
    data = {role: json.loads((root / f"{role}.json").read_text(encoding="utf-8-sig"))
            for role in ("server", "owner", "observer")}
    package_hashes = {record.get("productionPackageSha256") for record in data.values()}
    if len(package_hashes) != 1 or not next(iter(package_hashes), None):
        raise ValueError("三端生产包摘要不同或缺失")
    names = ("antlion-own", "antlion-support")
    full_names = ("cactus-own", "cactus-support", "ice-own", "ice-support", "grass-own", "grass-support",
                  "volcano-own", "volcano-support") + names
    owner_names = tuple(c.get("name") for c in data["owner"].get("cases", []))
    if owner_names == names:
        offset = 0
    elif owner_names == full_names:
        offset = 8
    else:
        raise ValueError("颌骨剑场景名册不完整")
    owner = data["owner"]["player"]
    observer = data["observer"]["player"]
    if type(owner) is not int or type(observer) is not int or not 0 <= owner < 255 or not 0 <= observer < 255 or owner == observer:
        raise ValueError("两个客户端玩家身份无效或重复")
    soul = data["owner"]["ownerSoulId"]
    for role, record in data.items():
        mode = 2 if role == "server" else 1
        if record.get("role") != role or record.get("netMode") != mode or record.get("actualClients") != 2 or \
                record.get("passed") is not True or record.get("state") != "completed" or record.get("metadataErrors") != 0:
            raise ValueError(f"{role} 未通过或存在来源错误")
        if tuple(c.get("name") for c in record.get("cases", [])) != owner_names or record.get("ownerSoulId") != soul:
            raise ValueError(f"{role} 场景或剑魂身份不一致")
    fields = ("projectile", "sourceWeapon", "hostSlot", "primaryOrdinal", "soulId", "crit", "cooldown")
    if data["server"].get("serverDamaged") is not True or data["server"].get("serverLifeLoss", 0) <= 0:
        raise ValueError("服务端没有观察到目标生命损失")
    for index, name in enumerate(names):
        rows = {}
        for role, record in data.items():
            case = record["cases"][index + offset]
            if case.get("sourceErrors") != 0 or case.get("observedProjectiles", 0) <= 0 or case.get("activityFrames", 0) <= 0:
                raise ValueError(f"{role}/{name} 缺少有效弹体观察")
            samples = case.get("sources", [])
            if not samples or any(s.get("owner") != owner or s.get("soulId") != soul for s in samples):
                raise ValueError(f"{role}/{name} 来源身份错误")
            rows[role] = {(s["owner"], s["identity"]): s for s in samples}
            if role != "server":
                screenshot = root / case["screenshot"]
                if not screenshot.resolve().is_relative_to(root.resolve()) or not image_matches(screenshot, case["screenshotSha256"], (960, 720)):
                    raise ValueError(f"{role}/{name} 截图缺失或摘要不符")
        common = set.intersection(*(set(row) for row in rows.values()))
        if not common:
            raise ValueError(f"{name} 没有三端共同弹体身份")
        for key in common:
            expected = tuple(rows["owner"][key].get(field) for field in fields)
            if any(tuple(rows[role][key].get(field) for field in fields) != expected for role in ("server", "observer")):
                raise ValueError(f"{name}/{key} 三端来源不一致")
            sample = rows["owner"][key]
            if (index == 0 and (sample["sourceWeapon"] != 3772 or sample["hostSlot"] != 6)) or \
                    (index == 1 and sample["sourceWeapon"] == 3772) or sample["primaryOrdinal"] != sample["hostSlot"] or sample["cooldown"] != -1:
                raise ValueError(f"{name}/{key} 主槽或支援来源不合法")
        case = data["owner"]["cases"][index + offset]
        if case.get("earlyHits", 0) <= 0 or case.get("earlyDamage", 0) <= 0:
            raise ValueError(f"{name} 拥有端没有实际衍生命中")
        print(f"{name}: 三端共同砂牙 {len(common)}，实际命中 {case['earlyHits']} 次")
    print(f"PASS: 两场景三端同包、来源和截图一致；生产包 {next(iter(package_hashes))}")
    return True


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("用法：python checks/antlion_evidence.py <运行输出目录>")
    try:
        verify(sys.argv[1])
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit(str(error))
