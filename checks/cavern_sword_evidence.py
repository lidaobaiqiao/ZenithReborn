"""洞穴双剑同包 UI 与真实三进程证据；缺字段和失败回执均不能扩大为验收通过。"""
import json
import math
import re

from catalogue_evidence import catalogue_snapshot, catalogue_files, image_matches


CASE_NAMES = ("bone-own", "bone-support", "blood-own", "blood-support")
WEAPONS = (1166, 795)
PHASES = (198, 199, 200, 201, 202, 203)
ROLES = ("server", "owner", "observer")
DURATION = 2400


def cavern_catalogue_ui(data, production_ui):
    return catalogue_snapshot(data, production_ui, "cavernSwordCatalogue", "cavern", {27: "bone", 35: "blood"})


def cavern_catalogue_files(report_path):
    return catalogue_files(report_path, "cavernSwordCatalogue")


def cavern_effects_snapshot(data):
    effects = data.get("cavernSwordEffects", {})
    if not isinstance(effects, dict) or effects.get("Passed") is not True or effects.get("ActualProductionDraw") is not True or \
            effects.get("MagicPixelWidth") != 1 or effects.get("MagicPixelHeight") != 1000:
        return False
    frames = effects.get("Frames")
    expected = {f"cavern-blood-{background}-{age}.png": age for background in ("light", "dark") for age in (0, 10, 12)}
    if not isinstance(frames, list) or len(frames) != 6:
        return False
    names = set()
    for frame in frames:
        if not isinstance(frame, dict) or any(not _integer(frame.get(k), 1, maximum) for k, maximum in
                (("Pixels", 256), ("Width", 48), ("Height", 48))) or not _digest(frame.get("Sha256")):
            return False
        name = frame.get("Name")
        if not isinstance(name, str) or name in names or expected.get(name) != frame.get("Age"):
            return False
        names.add(name)
    return names == set(expected)


def cavern_effects_files(report_path):
    try:
        data = json.loads(report_path.read_text(encoding="utf-8-sig"))
        return cavern_effects_snapshot(data) and all(image_matches(report_path.parent / frame["Name"], frame["Sha256"], (128, 96))
            for frame in data["cavernSwordEffects"]["Frames"])
    except (OSError, KeyError, TypeError, ValueError):
        return False


def _integer(value, minimum=0, maximum=None):
    return type(value) is int and value >= minimum and (maximum is None or value <= maximum)


def _positive(row, key):
    return _integer(row.get(key), 1)


def _zero(row, key):
    return type(row.get(key)) is int and row[key] == 0


def _finite(value):
    return type(value) in (int, float) and math.isfinite(value)


def _guid(value):
    return isinstance(value, str) and re.fullmatch(r"[0-9a-f]{32}", value) is not None and value != "0" * 32


def _digest(value):
    return isinstance(value, str) and re.fullmatch(r"[0-9a-f]{64}", value) is not None and value != "0" * 64


def _case_tick(value, index):
    # 最后一次服务器更新仍归第四场；截图另行要求严格早于完成帧。
    return _integer(value, 0, DURATION) and min(value, DURATION - 1) // 600 == index


def _expected_weapon(slot, index):
    if 0 <= slot < 6:
        return PHASES[slot]
    return {6: WEAPONS[index // 2] if index % 2 == 0 else 989, 7: 24, 8: 3508, 9: 2745}.get(slot)


def _source(row, index, owner, soul_id, target):
    if not isinstance(row, dict) or any(type(row.get(key)) is not int for key in
            ("tick", "owner", "identity", "projectile", "weapon", "slot", "ordinal", "targetSlot", "token")):
        return False
    slot = row["slot"]
    if not _case_tick(row["tick"], index) or row["owner"] != owner or row["identity"] < 0 or row["projectile"] <= 0 or \
            not 0 <= slot < 10 or row["ordinal"] != slot or row["weapon"] != _expected_weapon(slot, index) or \
            row.get("soulId") != soul_id or (row["targetSlot"], row["token"]) != target or type(row.get("primary")) is not bool:
        return False
    if index % 2 == 0 and (slot != 6 or row["weapon"] != WEAPONS[index // 2]):
        return False
    if index % 2 and row["weapon"] == WEAPONS[index // 2]:
        return False
    return index >= 2 or row["primary"] is True


def _fingerprint(row):
    # 服务端与客户端时钟可有网络延迟，只匹配真实弹体身份和来源，不捏造相同采样时刻。
    return tuple(row[key] for key in ("owner", "identity", "projectile", "weapon", "slot", "ordinal", "soulId", "primary", "targetSlot", "token"))


def _bone_motion(case, index, role, target):
    maximum = 12 if index == 0 else 6
    if not all(_positive(case, key) for key in ("controlFrames", "baselineFrames", "maximumBoneLeft", "npcPackets", "npcControlPackets")) or \
            case["maximumBoneLeft"] > maximum or case["npcControlPackets"] > case["npcPackets"]:
        return False
    velocities = case.get("velocitySamples")
    if not isinstance(velocities, list) or not velocities or len(velocities) > min(16, case["controlFrames"]):
        return False
    for row in velocities:
        if not isinstance(row, dict) or not _case_tick(row.get("tick"), index) or type(row.get("token")) is not int or row["token"] != target[1] or \
                not _integer(row.get("boneLeft"), 1, maximum) or not all(_finite(row.get(key)) for key in ("x", "y", "baselineY")) or \
                abs(row["x"]) > .001 or abs(row["baselineY"]) < .001 or abs(row["y"] - row["baselineY"]) > .001:
            return False
    packets = case.get("networkSamples")
    if not isinstance(packets, list) or not packets or len(packets) > case["npcPackets"]:
        return False
    controlled = 0
    for row in packets:
        if not isinstance(row, dict) or not _case_tick(row.get("tick"), index) or type(row.get("token")) is not int or row["token"] != target[1] or \
                type(row.get("sending")) is not bool or row["sending"] != (role == "server") or \
                not _integer(row.get("left"), 0, maximum) or not _integer(row.get("resistance"), 0, 150) or \
                row["left"] > row["resistance"] or not _finite(row.get("netSpam")) or row["netSpam"] < 0:
            return False
        controlled += row["left"] > 0
    return controlled == case["npcControlPackets"] and controlled > 0


def _control_requests(case, index, owner_rows, owner, target):
    controls = case.get("controls")
    if not _positive(case, "acceptedControlRequests") or not isinstance(controls, list) or len(controls) != case["acceptedControlRequests"]:
        return False
    maximum = 12 if index == 0 else 6
    for row in controls:
        if not isinstance(row, dict) or any(type(row.get(key)) is not int for key in ("tick", "who", "identity", "index", "netId", "token", "boneLeft")) or \
                not _case_tick(row["tick"], index) or row["who"] != owner or row["identity"] < 0 or row["netId"] <= 0 or \
                (row["index"], row["token"]) != target or not 1 <= row["boneLeft"] <= maximum or row.get("sourceValid") is not True or \
                not all(_finite(row.get(key)) for key in ("x", "y", "beforeY")) or abs(row["x"]) > .001 or abs(row["y"] - row["beforeY"]) > .001:
            return False
        # 服务器旁听器在同一 tick 附加实际主攻来源；它还必须确实出现在拥有端的本场观察中。
        matches = [sample for sample in case["sources"] if sample["primary"] is True and sample["tick"] == row["tick"] and
                   sample["owner"] == row["who"] and sample["identity"] == row["identity"]]
        if not matches or not any(_fingerprint(sample) in owner_rows for sample in matches):
            return False
    return True


def _screenshot(case, role, index):
    frame = case.get("screenshotTick")
    return case.get("screenshot") == role + "-" + CASE_NAMES[index] + ".png" and \
        _integer(frame, 0, DURATION - 1) and frame // 600 == index and _digest(case.get("screenshotSha256"))


def cavern_multiplayer(data, package_hash, base_multiplayer):
    try:
        if not isinstance(data, dict) or not _digest(package_hash) or not base_multiplayer(data):
            return False
        records = data.get("records")
        if not isinstance(records, dict) or set(records) != set(ROLES) or any(not isinstance(records[role], dict) for role in ROLES):
            return False
        owner, observer = records["owner"].get("player"), records["observer"].get("player")
        if not _integer(owner, 0, 254) or not _integer(observer, 0, 254) or owner == observer:
            return False
        soul_id, observer_soul = records["owner"].get("ownerSoulId"), records["owner"].get("observerSoulId")
        if not _guid(soul_id) or not _guid(observer_soul) or soul_id == observer_soul:
            return False
        target = None
        all_primary_types, all_blood_types = set(), set()
        owner_sources = {}
        for role in ROLES:
            record = records[role]
            if record.get("role") != role or record.get("cavernSwordSetup") is not True or record.get("state") != "completed" or \
                    not _integer(record.get("tick"), DURATION) or type(record.get("duration")) is not int or record["duration"] != DURATION or \
                    type(record.get("actualClients")) is not int or record["actualClients"] != 2 or record.get("productionPackageSha256") != package_hash or \
                    record.get("ownerSoulId") != soul_id or record.get("observerSoulId") != observer_soul or \
                    record.get("naturalGameplayTested") is not False or record.get("fullModMultiplayerTested") is not False:
                return False
            clients = record.get("clients")
            if not isinstance(clients, list) or len(clients) != 2 or any(not isinstance(row, dict) for row in clients):
                return False
            expected = {("CS_owner", owner, soul_id), ("CS_observer", observer, observer_soul)}
            if any(type(row.get("whoAmI")) is not int for row in clients) or \
                    {(row.get("name"), row["whoAmI"], row.get("heldSoul")) for row in clients} != expected:
                return False
            cases = record.get("cases")
            if not isinstance(cases, list) or len(cases) != 4 or any(not isinstance(case, dict) for case in cases) or \
                    [case.get("name") for case in cases] != list(CASE_NAMES):
                return False
            for index, case in enumerate(cases):
                counters = ("launches", "primaryHits", "bloodHits", "bloodDamage", "primaryObserved", "bloodObserved", "bloodActivityFrames",
                            "npcPackets", "npcControlPackets", "controlFrames", "baselineFrames", "controlVelocityErrors", "sourceErrors",
                            "rootOrRepeatErrors", "acceptedControlRequests", "maximumBoneLeft", "serverLifeLossAllSources", "screenshotTick")
                if any(not _integer(case.get(key)) for key in counters) or \
                        any(not isinstance(case.get(key), list) for key in ("controls", "velocitySamples", "networkSamples")):
                    return False
                if not _integer(case.get("targetSlot"), 0, 199) or not _integer(case.get("targetToken"), 1, 2**63 - 1):
                    return False
                pair = (case["targetSlot"], case["targetToken"])
                if target is None:
                    target = pair
                if pair != target or not _positive(case, "primaryObserved") or \
                        not all(_zero(case, key) for key in ("sourceErrors", "rootOrRepeatErrors", "controlVelocityErrors")):
                    return False
                sources = case.get("sources")
                if not isinstance(sources, list) or not sources or any(not _source(row, index, owner, soul_id, target) for row in sources):
                    return False
                primaries = [row for row in sources if row["primary"]]
                bloods = [row for row in sources if not row["primary"]]
                if not primaries or (index >= 2 and not bloods):
                    return False
                all_primary_types.update(row["projectile"] for row in primaries)
                all_blood_types.update(row["projectile"] for row in bloods)
                if role == "owner":
                    owner_sources[index] = {_fingerprint(row) for row in primaries}
                    if not _positive(case, "launches") or not _positive(case, "primaryHits"):
                        return False
                if index < 2:
                    if not _bone_motion(case, index, role, target):
                        return False
                elif not _positive(case, "bloodObserved") or not _positive(case, "bloodActivityFrames") or \
                        (role == "owner" and not (_positive(case, "bloodHits") and _positive(case, "bloodDamage") and case["bloodHits"] <= case["bloodObserved"])):
                    return False
                if role == "server":
                    if not _positive(case, "serverLifeLossAllSources"):
                        return False
                elif not _screenshot(case, role, index):
                    return False
            if type(record.get("captured")) is not int or record["captured"] != (0 if role == "server" else 4):
                return False
        if not all_primary_types or not all_blood_types or all_primary_types & all_blood_types:
            return False
        for index in (0, 1):
            if records["server"]["cases"][index]["acceptedControlRequests"] > records["owner"]["cases"][index]["primaryHits"] or \
                    not _control_requests(records["server"]["cases"][index], index, owner_sources[index], owner, target):
                return False
        return data.get("naturalGameplayTested") is False and data.get("fullModMultiplayerTested", False) is False
    except (KeyError, TypeError, ValueError, OverflowError):
        return False


def cavern_multiplayer_files(report_path):
    try:
        data = json.loads(report_path.read_text(encoding="utf-8-sig"))
        base = report_path.parent.resolve()
        for role in ("owner", "observer"):
            record = data["records"][role]
            cases = record["cases"]
            if not isinstance(cases, list) or len(cases) != 4 or any(not isinstance(case, dict) for case in cases) or \
                    [case.get("name") for case in cases] != list(CASE_NAMES):
                return False
            for index, case in enumerate(cases):
                if not _screenshot(case, role, index):
                    return False
                image = report_path.parent / case["screenshot"]
                if not image.resolve().is_relative_to(base) or not image_matches(image, case["screenshotSha256"], (960, 720)):
                    return False
        return True
    except (OSError, KeyError, TypeError, ValueError, OverflowError):
        return False
