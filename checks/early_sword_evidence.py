"""肉前四剑的同包界面及真实多人证据；不替代自然游玩或全模组验收。"""
import hashlib
import json
import re


def early_catalogue_ui(d, production_ui):
    if not production_ui(d) or d.get("earlySwordCatalogue") is not True or \
            type(d.get("earlySwordCatalogueScenes")) is not int or d["earlySwordCatalogueScenes"] != 16:
        return False
    rows = d.get("earlySwordCatalogueFrames")
    if not isinstance(rows, list) or len(rows) != 16:
        return False
    expected = {(number, width, height, scale, scroll) for number in (14, 30, 40, 41)
                for width, height, scale, scroll in ((1440, 900, 1, False), (800, 600, 1, False),
                                                    (800, 600, 1, True), (1600, 1000, 1.25, False))}
    actual = set()
    for row in rows:
        if not isinstance(row, dict) or any(type(row.get(k)) is not int for k in
                ("number", "focus", "scope", "era", "width", "height", "detailScroll")) or \
                type(row.get("scale")) not in (int, float) or row.get("selected") is not True or row.get("scrolled") is not True or \
                row["focus"] != row["number"] or row["scope"] != 0 or row["era"] != -1 or row["detailScroll"] < 0:
            return False
        actual.add((row["number"], row["width"], row["height"], row["scale"], row["detailScroll"] > 0))
    return actual == expected


CASE_NAMES = ("cactus-own", "cactus-support", "ice-own", "ice-support", "grass-own", "grass-support", "volcano-own", "volcano-support")
WEAPONS = (881, 724, 190, 121)
PHASES = (198, 199, 200, 201, 202, 203)


def _positive(row, key):
    return type(row.get(key)) is int and row[key] > 0


def early_multiplayer(data, package_hash, base_multiplayer):
    if not base_multiplayer(data):
        return False
    records = data["records"]
    owner_id = records["owner"]["player"]
    soul_id = records["owner"].get("ownerSoulId")
    if not isinstance(soul_id, str) or not re.fullmatch(r"[0-9a-f]{32}", soul_id) or soul_id == "0" * 32:
        return False
    for role, record in records.items():
        if record.get("earlySwordSetup") is not True or record.get("state") != "completed" or \
                type(record.get("tick")) is not int or record["tick"] < 4000 or \
                type(record.get("metadataErrors")) is not int or record["metadataErrors"] != 0 or \
                type(record.get("actualClients")) is not int or record["actualClients"] != 2 or record.get("ownerSoulId") != soul_id:
            return False
        cases = record.get("cases")
        if not isinstance(cases, list) or len(cases) != 8 or [c.get("name") for c in cases if isinstance(c, dict)] != list(CASE_NAMES):
            return False
        for index, case in enumerate(cases):
            if not _positive(case, "activityFrames") or not _positive(case, "observedProjectiles") or \
                    type(case.get("sourceErrors")) is not int or case["sourceErrors"] != 0 or case.get("packageSha256") != package_hash:
                return False
            sources = case.get("sources")
            if not isinstance(sources, list) or not sources:
                return False
            for sample in sources:
                if not isinstance(sample, dict) or any(type(sample.get(k)) is not int for k in
                        ("owner", "identity", "projectile", "sourceWeapon", "hostSlot", "primaryOrdinal", "crit", "cooldown")):
                    return False
                slot = sample["hostSlot"]
                expected = PHASES[slot] if 0 <= slot < 6 else {6: WEAPONS[index // 2] if index % 2 == 0 else 1166, 7: 24, 8: 3508, 9: 2745}.get(slot)
                if sample["owner"] != owner_id or sample["identity"] < 0 or sample["projectile"] <= 0 or \
                        sample.get("soulId") != soul_id or not 0 <= slot < 10 or sample["primaryOrdinal"] != slot or \
                        sample["sourceWeapon"] != expected or sample["cooldown"] != -1 or sample["crit"] < 0:
                    return False
                if index % 2 == 0 and (slot != 6 or sample["sourceWeapon"] != WEAPONS[index // 2]):
                    return False
                if index % 2 and sample["sourceWeapon"] == WEAPONS[index // 2]:
                    return False
            if role == "owner" and not (_positive(case, "earlyHits") and _positive(case, "earlyDamage")):
                return False
            if role != "server":
                image = case.get("screenshot")
                frame = case.get("screenshotTick")
                if image != role + "-" + CASE_NAMES[index] + ".png" or type(frame) is not int or not 0 <= frame < 4000 or \
                        frame // 1000 * 2 + (frame % 1000 >= 480) != index or not isinstance(case.get("screenshotSha256"), str):
                    return False
        if role == "server":
            if record.get("screenAvailable") is not False or record.get("serverDamaged") is not True or not _positive(record, "serverLifeLoss"):
                return False
        elif record.get("screenAvailable") is not True or record.get("captured") != 8:
            return False
    return True


def early_multiplayer_files(report_path):
    try:
        data = json.loads(report_path.read_text(encoding="utf-8-sig"))
        for role in ("owner", "observer"):
            for case in data["records"][role]["cases"]:
                path = report_path.parent / case["screenshot"]
                if not path.resolve().is_relative_to(report_path.parent.resolve()):
                    return False
                if not _image(path, case["screenshotSha256"], (960, 720)):
                    return False
        return True
    except (OSError, ValueError, KeyError, TypeError):
        return False


def _image(path, digest, size):
    # 发布检查与既有资产检查共用 Pillow；缺少解码器时不能宣称图片验收通过。
    try:
        from PIL import Image
        if hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            return False
        with Image.open(path) as image:
            if image.format != "PNG" or image.size != size:
                return False
            image.verify()
        with Image.open(path) as image:
            image.load()
        return True
    except (ImportError, OSError, ValueError, TypeError):
        return False


def early_catalogue_files(report_path):
    try:
        data = json.loads(report_path.read_text(encoding="utf-8-sig"))
        for row in data["earlySwordCatalogueFrames"]:
            name = row["name"]
            if not isinstance(name, str) or not re.fullmatch(r"early-catalogue-\d+-(cactus|ice|grass|volcano)-(wide|compact|compact-scrolled|scale125)", name):
                return False
            if not _image(report_path.parent / (name + ".png"), row["screenshotSha256"], (row["width"], row["height"])):
                return False
        return len(data["earlySwordCatalogueFrames"]) == 16
    except (OSError, ValueError, KeyError, TypeError):
        return False
