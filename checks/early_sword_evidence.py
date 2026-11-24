"""肉前武器的同包界面及真实多人证据；不替代自然游玩或全模组验收。"""
import hashlib
import json
import re


from catalogue_evidence import catalogue_snapshot, catalogue_files, image_matches


def early_catalogue_ui(d, production_ui):
    legacy = {14: "cactus", 30: "ice", 40: "grass", 41: "volcano"}
    return catalogue_snapshot(d, production_ui, "earlySwordCatalogue", "early", legacy) or catalogue_snapshot(
        d, production_ui, "earlySwordCatalogue", "early", {**legacy, 26: "antlion"})


CASE_NAMES = ("cactus-own", "cactus-support", "ice-own", "ice-support", "grass-own", "grass-support", "volcano-own", "volcano-support")
WEAPONS = (881, 724, 190, 121)
PHASES = (198, 199, 200, 201, 202, 203)


def _positive(row, key):
    return type(row.get(key)) is int and row[key] > 0


def early_multiplayer(data, package_hash, base_multiplayer):
    if not base_multiplayer(data):
        return False
    records = data["records"]
    owner_cases = records["owner"].get("cases", [])
    names = tuple(c.get("name") for c in owner_cases if isinstance(c, dict))
    if names == CASE_NAMES:
        weapons, duration = WEAPONS, 4000
    elif names == CASE_NAMES + ("antlion-own", "antlion-support"):
        weapons, duration = WEAPONS + (3772,), 5000
    else:
        return False
    owner_id = records["owner"]["player"]
    soul_id = records["owner"].get("ownerSoulId")
    if not isinstance(soul_id, str) or not re.fullmatch(r"[0-9a-f]{32}", soul_id) or soul_id == "0" * 32:
        return False
    for role, record in records.items():
        if record.get("earlySwordSetup") is not True or record.get("state") != "completed" or \
                type(record.get("tick")) is not int or record["tick"] < duration or \
                type(record.get("metadataErrors")) is not int or record["metadataErrors"] != 0 or \
                type(record.get("actualClients")) is not int or record["actualClients"] != 2 or record.get("ownerSoulId") != soul_id:
            return False
        cases = record.get("cases")
        if not isinstance(cases, list) or len(cases) != len(names) or [c.get("name") for c in cases if isinstance(c, dict)] != list(names):
            return False
        for index, case in enumerate(cases):
            flash = index in (6, 7) and _positive(case, "volcanoFlashes") and _positive(case, "volcanoFlashFrames")
            if not (flash or (_positive(case, "activityFrames") and _positive(case, "observedProjectiles"))) or \
                    type(case.get("sourceErrors")) is not int or case["sourceErrors"] != 0 or (not flash and case.get("packageSha256") != package_hash):
                return False
            sources = case.get("flashSources") if flash else case.get("sources")
            if not isinstance(sources, list) or not sources:
                return False
            for sample in sources:
                integer_fields = ("owner", "identity", "projectile", "sourceWeapon", "hostSlot", "primaryOrdinal")
                if not isinstance(sample, dict) or any(type(sample.get(k)) is not int for k in integer_fields):
                    return False
                if flash and (sample.get("damage") != 0 or sample.get("friendly") is not False or sample.get("hostile") is not False):
                    return False
                if not flash and (type(sample.get("crit")) is not int or type(sample.get("cooldown")) is not int or sample["cooldown"] != -1 or sample["crit"] < 0):
                    return False
                slot = sample["hostSlot"]
                expected = PHASES[slot] if 0 <= slot < 6 else {6: weapons[index // 2] if index % 2 == 0 else 1166, 7: 24, 8: 3508, 9: 2745}.get(slot)
                if sample["owner"] != owner_id or sample["identity"] < 0 or sample["projectile"] <= 0 or \
                        sample.get("soulId") != soul_id or not 0 <= slot < 10 or sample["primaryOrdinal"] != slot or \
                        sample["sourceWeapon"] != expected:
                    return False
                if index % 2 == 0 and (slot != 6 or sample["sourceWeapon"] != weapons[index // 2]):
                    return False
                if index % 2 and sample["sourceWeapon"] == weapons[index // 2]:
                    return False
            if role == "owner" and not (_positive(case, "earlyHits") and _positive(case, "earlyDamage")):
                return False
            if role != "server":
                image = case.get("screenshot")
                frame = case.get("screenshotTick")
                if image != role + "-" + names[index] + ".png" or type(frame) is not int or not 0 <= frame < duration or \
                        frame // 1000 * 2 + (frame % 1000 >= 480) != index or not isinstance(case.get("screenshotSha256"), str):
                    return False
        if role == "server":
            if record.get("screenAvailable") is not False or record.get("serverDamaged") is not True or not _positive(record, "serverLifeLoss"):
                return False
        elif record.get("screenAvailable") is not True or record.get("captured") != len(names):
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
                if not image_matches(path, case["screenshotSha256"], (960, 720)):
                    return False
        return True
    except (OSError, ValueError, KeyError, TypeError):
        return False


def early_catalogue_files(report_path):
    return catalogue_files(report_path, "earlySwordCatalogue")
