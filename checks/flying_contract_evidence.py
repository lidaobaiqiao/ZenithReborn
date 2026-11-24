"""142飞刃合同回执：只接受冻结生成器实际提供且相互吻合的证据。"""
import json
import math
import re
from pathlib import Path

from catalogue_evidence import image_matches


ROLES = ("server", "owner", "observer")
CASES = ("blunt-cursed3", "blunt-weakened5", "blunt-released", "retire", "far-scale")
# 根代理已从本机tModLoader.dll核实Large=1、Massive=2；不是由词缀名猜整数。
LEGAL_PREFIXES = frozenset((1, 2))
DURATION = 2400


def _need(condition):
    if not condition:
        raise ValueError("合同证据不成立")


def _int(value, low=0, high=None):
    return type(value) is int and value >= low and (high is None or value <= high)


def _num(value):
    return type(value) in (int, float) and math.isfinite(value)


def _close(a, b, tolerance=.001):
    return _num(a) and _num(b) and abs(a - b) <= tolerance


def _hex(value, length):
    return isinstance(value, str) and re.fullmatch(r"[0-9a-f]{%d}" % length, value) is not None and value != "0" * length


def _fields(row, ints=(), nums=(), bools=(), lists=(), strings=()):
    _need(isinstance(row, dict))
    _need(all(_int(row.get(k)) for k in ints))
    _need(all(_num(row.get(k)) for k in nums))
    _need(all(type(row.get(k)) is bool for k in bools))
    _need(all(isinstance(row.get(k), list) for k in lists))
    _need(all(isinstance(row.get(k), str) for k in strings))


def _case_tick(tick, index):
    return _int(tick, 0, DURATION) and min(min(tick, DURATION - 1) // 300, 4) == index


def _identity(life):
    return life["owner"], life["identity"]


def _birth(life):
    return tuple(life[k] for k in ("owner", "identity", "weapon", "slot", "ordinal", "soulId", "firstDistance",
                                   "firstScale", "firstProjectileScale", "width", "height", "birthX", "birthY", "thinbladeDisabled"))


LIFE_INTS = ("caseIndex", "sequence", "owner", "identity", "weapon", "slot", "ordinal", "firstTick", "firstLife", "width", "height",
             "activeFrames", "positiveHits", "maximumLedger", "retiredPackets", "killTick")
LIFE_NUMS = ("firstDistance", "firstScale", "firstProjectileScale", "firstX", "firstY", "firstCenterX", "firstCenterY", "birthX", "birthY", "maximumDistance", "maximumTravel")
CASE_INTS = ("targetSlot", "targetToken", "launches", "activityFrames", "sourceErrors", "ownerHits", "ownerDamage", "serverLifeLossAllSources",
             "serverAcceptedReports", "serverRejectedReports", "maximumLedger", "snapshotChanges", "retiredPackets", "retiredHitErrors", "completeReturns", "screenshotTick")


def _life(row, index, role, owner, soul_id, scale):
    _fields(row, LIFE_INTS, LIFE_NUMS, ("firstWire", "thinbladeDisabled", "retiredSeen", "killed"), strings=("soulId", "killReason"))
    _need(row["caseIndex"] == index and row["owner"] == owner and row["weapon"] == 198 and row["slot"] == row["ordinal"] == 0)
    _need(row["soulId"] == soul_id and row["width"] == row["height"] == 16 and row["activeFrames"] > 0)
    _need(_case_tick(row["firstTick"], index) and row["firstLife"] > 0 and row["birthX"] == row["birthY"] == 0 and not row["thinbladeDisabled"])
    _need(_close(row["firstDistance"], 5000 if index == 4 else 600, .01) and _close(row["firstScale"], scale) and _close(row["firstProjectileScale"], scale))
    _need(_close(row["firstCenterX"] - row["firstX"], 8) and _close(row["firstCenterY"] - row["firstY"], 8))
    _need(row["maximumDistance"] >= 0 and row["maximumTravel"] >= 0)
    _need(role == "owner" or row["firstWire"] is True)
    _need(row["retiredSeen"] or row["retiredPackets"] == 0)
    if row["killed"]:
        _need(row["firstTick"] <= row["killTick"] <= DURATION)
    else:
        _need(row["killTick"] == 0 and row["killReason"] == "")
    if role != "owner":
        _need(row["positiveHits"] == 0)
    _fields(row, ("sentPackets", "sentRetiredPackets", "receivedPackets"), bools=("expectedOwnerSpawn", "qualifiedReturn"))
    _need(row["sentRetiredPackets"] <= row["sentPackets"] and row["retiredPackets"] <= row["receivedPackets"])
    if role == "owner":
        _need(row["expectedOwnerSpawn"])
    else:
        _need(not row["expectedOwnerSpawn"] and not row["qualifiedReturn"])


def _wire(case, role, index, owner):
    _fields(case, ("sentPackets", "sentRetiredPackets", "receivedPackets", "expectedOwnerSpawns", "unexpectedOwnerSpawns",
                   "expectedNativeSpawns", "unexpectedNativeSpawns"), lists=("wireSamples", "inputSamples"))
    _need(case["unexpectedOwnerSpawns"] == case["unexpectedNativeSpawns"] == 0)
    _need(case["expectedOwnerSpawns"] == ((2 if index == 3 else 1) if role == "owner" else 0))
    _need(case["expectedNativeSpawns"] == (1 if role == "owner" and index == 4 else 0))
    for key in ("sentPackets", "sentRetiredPackets", "receivedPackets"):
        _need(case[key] == sum(life[key] for life in case["lives"]))
    rows = case["wireSamples"]
    _need(len(rows) == case["sentPackets"] + case["receivedPackets"] <= 96)
    sent_retired, received_retired = 0, 0
    for row in rows:
        _fields(row, ("tick", "owner", "identity", "netSpam", "timeLeft", "damage"),
                bools=("sending", "retired", "netUpdate"), strings=("role", "profile"))
        _need(_case_tick(row["tick"], index) and row["role"] == role and row["owner"] == owner)
        _need(row["identity"] in {life["identity"] for life in case["lives"]})
        if row["retired"]:
            _need(index == 3 and row["identity"] == case["oldIdentity"] and row["damage"] == 0 and row["timeLeft"] <= 8)
            if row["sending"]:
                sent_retired += 1
            else:
                received_retired += 1
    _need(sent_retired == case["sentRetiredPackets"] and received_retired == case["retiredPackets"])
    if index == 3:
        _need(sent_retired > 0 if role == "owner" else received_retired > 0)


def _screenshot(case, role, index):
    return case.get("screenshot") == f"{role}-{CASES[index]}.png" and _case_tick(case.get("screenshotTick"), index) and \
        case["screenshotTick"] < DURATION and _hex(case.get("screenshotSha256"), 64)


def _reports(case, index, owner):
    rows = case["reports"]
    # 生成器上限64；截断后不能再用不完整明细证明完整账本，直接拒绝。
    _need(len(rows) == case["serverAcceptedReports"] + case["serverRejectedReports"] <= 64)
    identities = {_identity(life) for life in case["lives"]}
    previous, accepted, rejected, net_ids = {}, 0, 0, set()
    for row in rows:
        _fields(row, ("tick", "who", "identity", "index", "netId", "before", "after"), ("distance",), ("active", "retired"), strings=("profile",))
        _need(_int(row.get("delta")) and type(row.get("damage")) is int)
        key = row["who"], row["identity"]
        _need(_case_tick(row["tick"], index) and row["who"] == owner and key in identities and row["index"] == case["targetSlot"] and row["netId"] > 0)
        _need(row["delta"] in (0, 1) and row["after"] == row["before"] + row["delta"] and row["before"] == previous.get(key, 0))
        previous[key] = row["after"]
        net_ids.add(row["netId"])
        if row["delta"]:
            _need(row["active"] and not row["retired"] and row["damage"] > 0 and row["distance"] >= 0 and row["profile"] != "missing")
            accepted += 1
        else:
            rejected += 1
    _need(accepted == case["serverAcceptedReports"] and rejected == case["serverRejectedReports"] and len(net_ids) == 1)
    ledgers = {key: max(life["maximumLedger"] for life in case["lives"] if _identity(life) == key) for key in identities}
    _need(previous == ledgers and sum(ledgers.values()) == accepted and case["maximumLedger"] == max(ledgers.values()))
    return next(iter(net_ids))


def contract_multiplayer(data, package_hash):
    try:
        _need(isinstance(data, dict) and _hex(package_hash, 64))
        if "passed" in data:
            _need(data["passed"] is True)
        records = data.get("records")
        _need(isinstance(records, dict) and set(records) == set(ROLES))
        owner, observer = records["owner"]["player"], records["observer"]["player"]
        _need(_int(owner, 0, 254) and _int(observer, 0, 254) and owner != observer)
        soul_id, observer_soul = records["owner"]["ownerSoulId"], records["owner"]["observerSoulId"]
        _need(_hex(soul_id, 32) and _hex(observer_soul, 32) and soul_id != observer_soul)
        scale, prefix = records["owner"]["legalHostScale"], records["owner"]["legalPrefix"]
        _need(_num(scale) and scale > 1 and type(prefix) is int and prefix in LEGAL_PREFIXES)
        fingerprints = {role: {} for role in ROLES}
        target_pairs = {}
        net_ids = set()
        for role in ROLES:
            record = records[role]
            _fields(record, ("tick", "duration", "netMode", "player", "actualClients", "legalPrefix", "captured"), ("legalHostScale",),
                    ("passed", "worldReady", "flyingContractSetup", "screenAvailable", "naturalGameplayTested", "fullModMultiplayerTested"),
                    ("clients", "cases"), ("role", "state", "ownerSoulId", "observerSoulId", "productionPackageSha256", "damageAttribution"))
            _need(record["passed"] and record["role"] == role and record["state"] == "completed" and record["tick"] >= DURATION and record["duration"] == DURATION)
            _need(record["netMode"] == (2 if role == "server" else 1) and record["actualClients"] == 2 and record["worldReady"] and record["flyingContractSetup"])
            _need(record["screenAvailable"] == (role != "server") and record["captured"] == (0 if role == "server" else 5))
            _need(not record["naturalGameplayTested"] and not record["fullModMultiplayerTested"] and record["productionPackageSha256"] == package_hash)
            _need(record.get("probeRevision") == "T142M2-native-wire-and-real-reserve")
            _need(all(_int(record.get(k)) for k in ("inputQuiesceCalls", "suppressedUseInputs", "suppressedAnimations")))
            _need(record["inputQuiesceCalls"] > 0 if role != "server" else record["inputQuiesceCalls"] == 0)
            _need(record["ownerSoulId"] == soul_id and record["observerSoulId"] == observer_soul and record["legalPrefix"] == prefix and _close(record["legalHostScale"], scale))
            _need(len(record["clients"]) == 2)
            clients = set()
            for peer in record["clients"]:
                _fields(peer, ("whoAmI", "host", "prefix"), ("scale",), strings=("name", "heldSoul"))
                _need(peer["host"] == 198 and peer["prefix"] == prefix and _close(peer["scale"], scale))
                clients.add((peer["whoAmI"], peer["name"], peer["heldSoul"]))
            _need(clients == {(owner, "FC_owner", soul_id), (observer, "FC_observer", observer_soul)})
            _need(len(record["cases"]) == 5)
            sequences = set()
            for index, case in enumerate(record["cases"]):
                _fields(case, CASE_INTS, ("returnDistance",), ("ownerOldRetired", "ownerNewAlive", "nativeReturnArmed"),
                        ("lives", "reports"), ("name", "packageSha256", "screenshot", "screenshotSha256"))
                _need(all(type(case.get(k)) is int and case[k] >= -1 for k in ("oldIdentity", "newIdentity", "nativeIdentity")))
                _need(case["name"] == CASES[index] and case["packageSha256"] == package_hash and case["targetSlot"] < 200 and case["targetToken"] > 0)
                pair = case["targetSlot"], case["targetToken"]
                if index in target_pairs:
                    _need(target_pairs[index] == pair)
                target_pairs[index] = pair
                _need(case["activityFrames"] > 0 and all(case[k] == 0 for k in ("sourceErrors", "snapshotChanges", "retiredHitErrors")))
                _need(bool(case["lives"]))
                births, rounds = {}, {}
                for life in case["lives"]:
                    _life(life, index, role, owner, soul_id, scale)
                    _need(life["sequence"] not in sequences)
                    sequences.add(life["sequence"])
                    key = _identity(life)
                    if key in births:
                        _need(births[key] == _birth(life))
                    births[key] = _birth(life)
                    rounds.setdefault(key, []).append(life)
                fingerprints[role][index] = births
                _wire(case, role, index, owner)
                _need(case["retiredPackets"] == sum(life["retiredPackets"] for life in case["lives"]))
                if role == "owner":
                    _need(case["launches"] == (2 if index == 3 else 1) and case["ownerHits"] == sum(life["positiveHits"] for life in case["lives"]) and case["ownerHits"] > 0 and case["ownerDamage"] > 0)
                    _need(case["maximumLedger"] == max(life["maximumLedger"] for life in case["lives"]) and case["maximumLedger"] <= case["ownerHits"])
                else:
                    _need(case["launches"] == case["ownerHits"] == case["ownerDamage"] == 0)
                if role == "server":
                    _need(case["serverLifeLossAllSources"] > 0 and case["screenshot"] == case["screenshotSha256"] == "")
                    net_ids.add(_reports(case, index, owner))
                else:
                    _need(_screenshot(case, role, index) and case["reports"] == [] and case["serverAcceptedReports"] == case["serverRejectedReports"] == case["serverLifeLossAllSources"] == 0)
                if index < 3:
                    _need(len(rounds) == 1)
                    if role != "observer":
                        count = case["serverAcceptedReports"] if role == "server" else case["ownerHits"]
                        _need(count == (3 if index == 0 else 5) if index < 2 else count > 5)
                        _need(case["maximumLedger"] == count)
                elif index == 3:
                    old, new = (owner, case["oldIdentity"]), (owner, case["newIdentity"])
                    _need(len(rounds) == 2 and old != new and set(rounds) == {old, new})
                    _need(any(l["retiredSeen"] for l in rounds[old]) and any(l["killed"] for l in rounds[old]) and not any(l["retiredSeen"] for l in rounds[new]))
                    if role == "owner":
                        _need(case["ownerOldRetired"] and case["ownerNewAlive"] and sum(l["positiveHits"] for l in rounds[new]) > 0)
                    else:
                        _need(case["retiredPackets"] > 0 and sum(l["retiredPackets"] for l in rounds[old]) > 0)
                    if role == "server":
                        _need(max(l["maximumLedger"] for l in rounds[new]) > 0)
                else:
                    _need(len(rounds) == 1 and min(case["lives"], key=lambda l: (l["firstTick"], l["sequence"]))["firstLife"] > 600)
                    _need(max(l["maximumDistance"] for l in case["lives"]) >= 4800 and max(l["maximumTravel"] for l in case["lives"]) >= 4800)
                    if role == "owner":
                        _need(case["maximumLedger"] == case["ownerHits"] and case["completeReturns"] == 1 and 0 <= case["returnDistance"] < 24 and case["nativeReturnArmed"] and case["nativeIdentity"] >= 0)
                        _fields(case, bools=("reserveBeforeFarLaunch", "reserveAtActualKill", "reserveBeforeNative", "reserveAfterNative"))
                        _need(not case["reserveBeforeFarLaunch"] and case["reserveAtActualKill"] and case["reserveBeforeNative"] and not case["reserveAfterNative"])
                        _need(_case_tick(case.get("returnTick"), index) and _int(case.get("returnIdentity")))
                        _need(sum(l["qualifiedReturn"] for l in case["lives"]) == 1)
                        _need(any(l["qualifiedReturn"] and l["killed"] and l["killReason"].startswith("kill: back=") and
                                  l["identity"] == case["returnIdentity"] and l["killTick"] == case["returnTick"] for l in case["lives"]))
        _need(len(net_ids) == 1 and len({token for slot, token in target_pairs.values()}) == 5)
        for index in range(5):
            _need(fingerprints["server"][index] == fingerprints["owner"][index] == fingerprints["observer"][index])
            server, own = records["server"]["cases"][index], records["owner"]["cases"][index]
            _need(server["serverAcceptedReports"] == own["ownerHits"])
            if index == 3:
                _need(all(records[r]["cases"][index][k] == own[k] for r in ROLES for k in ("oldIdentity", "newIdentity")))
        return True
    except (KeyError, TypeError, ValueError, OverflowError, AttributeError):
        return False


def _load(path):
    def pairs(items):
        result = {}
        for key, value in items:
            _need(key not in result)
            result[key] = value
        return result
    return json.loads(Path(path).read_text(encoding="utf-8-sig"), object_pairs_hook=pairs,
                      parse_constant=lambda value: (_ for _ in ()).throw(ValueError(value)))


def contract_multiplayer_files(report_path):
    try:
        path = Path(report_path)
        data = _load(path)
        _need(contract_multiplayer(data, data["records"]["server"]["productionPackageSha256"]))
        return all(image_matches(path.parent / case["screenshot"], case["screenshotSha256"], (960, 720))
                   for role in ("owner", "observer") for case in data["records"][role]["cases"])
    except (OSError, KeyError, TypeError, ValueError, OverflowError):
        return False


def contract_render(data, package_hash):
    try:
        _fields(data, ("expectedBaselineImages", "images"), bools=("passed", "actualGpu", "actualProductionShot", "productionPreDraw", "fixedGpuInput",
                "physicalPrefixTested", "baselineRendererUnchanged", "baselineReplayedInThisRun", "worldCombatTested", "multiplayerTested"), lists=("frames", "groups"))
        _need(_hex(package_hash, 64) and data.get("testedPackageSha256") == package_hash)
        _need(all(data[k] for k in ("passed", "actualGpu", "actualProductionShot", "productionPreDraw", "fixedGpuInput")))
        # 142 回执没有版本字段。后续版本保留同一绘制合同，但允许生产表现改变。
        if "testedPackageVersion" in data:
            version = data["testedPackageVersion"]
            _need(isinstance(version, str) and re.fullmatch(r"[0-9]+(?:\.[0-9]+){2,3}", version))
            _need(data["baselineRendererUnchanged"] == (version == "0.3.142"))
        else:
            _need(data["baselineRendererUnchanged"])
        _need(not any(data[k] for k in ("physicalPrefixTested", "baselineReplayedInThisRun", "worldCombatTested", "multiplayerTested")))
        _need(data["images"] == 96 and data["expectedBaselineImages"] == 45 and len(data["frames"]) == 96 and len(data["groups"]) == 8)
        expected = {f"{host}-{background}-{mode}": (host, background == "bright", scale) for host in (795, 198)
                    for background in ("dark", "bright") for mode, scale in (("scale100", 1), ("fixed150", 1.5))}
        groups, frames, centers = set(), {}, {}
        for row in data["groups"]:
            _fields(row, ("hostType", "finalRetireAge"), ("fixedInputScale",), ("bright", "birthContract", "naturalStages", "retiredSafe", "fade", "finalActive"), strings=("group",))
            group = row["group"]
            _need(group not in groups and expected.get(group) == (row["hostType"], row["bright"], row["fixedInputScale"]))
            _need(all(row[k] for k in ("birthContract", "naturalStages", "retiredSafe", "fade")) and not row["finalActive"] and row.get("finalCanDamage") is False and row["finalRetireAge"] == 8)
            groups.add(group)
        _need(groups == set(expected))
        for row in data["frames"]:
            _fields(row, ("hostType", "width", "height", "damage"), ("fixedInputScale", "pScale", "flightScale", "centerX", "centerY", "opacity"),
                    ("bright", "active", "friendly", "collisionInside", "collisionEdge", "collisionOutside", "collisionContract"), strings=("name", "sha256", "group", "stage"))
            group = row["group"]
            _need(group in expected and expected[group] == (row["hostType"], row["bright"], row["fixedInputScale"]) and _hex(row["sha256"], 64))
            scale = row["fixedInputScale"]
            _need(row["pScale"] == row["flightScale"] == scale and row["width"] == row["height"] == 16 and 0 <= row["opacity"] <= 1)
            _need(row["collisionInside"] and not row["collisionOutside"] and row["collisionEdge"] == (scale > 1) and row["collisionContract"])
            age = row.get("retireAge")
            _need(type(age) is int)
            if row["stage"] == "Retired":
                _need(0 <= age <= 8 and row.get("canDamage") is False and not row["friendly"] and row["damage"] == 0 and row["active"] == (age < 8))
                if age < 8:
                    _need(_close(row["opacity"], 1 - age / 8, .01))
                label = "retire-" + str(age)
            else:
                _need(row["stage"] in ("Fly", "Rotate", "Return") and age == -1 and "canDamage" in row and row["canDamage"] is None)
                _need(row["active"] and row["friendly"] and row["opacity"] == 1 and row["damage"] == (0 if row["stage"] == "Return" else 100))
                label = row["stage"].lower()
            _need(row["name"] == group + "-" + label + ".png" and (group, label) not in frames)
            frames[group, label] = row
            if label in centers:
                _need(_close(row["centerX"], centers[label][0]) and _close(row["centerY"], centers[label][1]))
            centers[label] = row["centerX"], row["centerY"]
        for group in expected:
            _need(all((group, label) in frames for label in ("fly", "rotate", "return", *("retire-" + str(i) for i in range(9)))))
            previous = frames[group, "retire-0"]["opacity"]
            for age in range(1, 9):
                value = frames[group, "retire-" + str(age)]["opacity"]
                _need(value < previous if age < 8 else value <= previous + .01)
                previous = value
        return True
    except (KeyError, TypeError, ValueError, OverflowError, AttributeError):
        return False


def contract_render_files(report_path):
    try:
        path = Path(report_path)
        data = _load(path)
        return contract_render(data, data["testedPackageSha256"]) and all(
            image_matches(path.parent / row["name"], row["sha256"], (640, 400)) for row in data["frames"])
    except (OSError, KeyError, TypeError, ValueError, OverflowError):
        return False
