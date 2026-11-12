"""读取当前包的内容验收证据；不沿用旧包哈希，不把局部联机扩大为全模组结论。"""
import json
import math


def content_evidence(output, package_hash):
    def latest(pattern, accepts):
        for path in sorted(output.glob(pattern), key=lambda p: p.stat().st_mtime, reverse=True):
            try:
                data = json.loads(path.read_text(encoding="utf-8-sig"))
                if isinstance(data, dict) and accepts(data):
                    return str(path.relative_to(output))
            except (OSError, ValueError, TypeError, KeyError):
                continue
        return None

    def production_ui(d):
        return (
        d.get("passed") is True and d.get("actualGpu") is True and
        d.get("actualProductionUi") is True and d.get("readOnlySoulSnapshotUnchanged") is True and
        d.get("testedPackageSha256") == package_hash)
    ui = latest("information-ui-*/*/gpu.json", production_ui)
    def journey_ui(d):
        if not production_ui(d) or not isinstance(d.get("journey"), dict):
            return False
        journey = d["journey"]
        return (all(journey.get(k) is True for k in ("passed", "readOnly", "targetsFit", "host", "core", "seals", "catalogue", "environments", "narrowFocus", "bluntTargetVisible", "syntheticProductionInput")) and
                type(journey.get("scenes")) is int and journey["scenes"] >= 10)
    journey = latest("information-ui-*/*/gpu.json", journey_ui)

    def multiplayer(data):
        if data.get("passed") is not True or data.get("actualDedicatedServer") is not True or data.get("actualClients") != 2:
            return False
        records = data.get("records", {})
        if not isinstance(records, dict) or set(records) != {"server", "owner", "observer"}:
            return False
        for role, mode in (("server", 2), ("owner", 1), ("observer", 1)):
            record = records[role]
            if not isinstance(record, dict) or record.get("role") != role or record.get("passed") is not True or record.get("netMode") != mode or \
                    record.get("productionPackageSha256") != package_hash or record.get("worldReady") is not True:
                return False
        players = [records[role].get("player") for role in ("owner", "observer")]
        return all(type(player) is int and 0 <= player < 255 for player in players) and players[0] != players[1]

    mp = latest("flying-mp-*/multiplayer.json", multiplayer)
    mixed = prehard = wood_special = False
    def positive(record, key):
        return type(record.get(key)) is int and record[key] > 0
    if mp:
        record = json.loads((output / mp).read_text(encoding="utf-8-sig"))["records"]
        owner, observer = record["owner"], record["observer"]
        mixed = (owner.get("mixedFamilySetup") is True and observer.get("mixedFamilySetup") is True and
                 all(positive(r, "holyFrames") and positive(r, "oreFrames") for r in (owner, observer)) and
                 positive(owner, "environmentLayers") and positive(owner, "charge"))
        def forge(r):
            value = r.get("dotForgeBonus")
            return type(value) in (int, float) and math.isfinite(value) and 0 < value <= .16
        prehard = (mixed and all(r.get("prehardOreSetup") is True and positive(r, "dotSnapshots") and forge(r)
                                 for r in record.values()) and positive(owner, "guardMaximum") and
                   positive(owner, "guardBlocked") and positive(record["server"], "acceptedSpawns"))
        server = record["server"]
        consumed = server.get("rotBudgetConsumed")
        def damage_counts(r, key):
            values = r.get(key)
            if not isinstance(values, dict) or any(not isinstance(k, str) or not k.isdecimal() or int(k) <= 0 or
                                                  type(v) is not int or v <= 0 for k, v in values.items()):
                return None
            return values
        rot = damage_counts(server, "rotDamages")
        other = damage_counts(server, "otherServerDamages")
        remote = [damage_counts(r, "remoteDamages") for r in (owner, observer)]
        # 用服务器本轮凋蚀独有的伤害值及次数核对两端收包；不能拿印记等其他直伤冒充羁绊送达。
        unique = {k: v for k, v in rot.items() if k not in other} if rot and other is not None else {}
        delivered = bool(unique) and all(r is not None and all(r.get(k, 0) >= v for k, v in unique.items()) for r in remote)
        wood_special = (mixed and all(r.get("woodSpecialSetup") is True for r in record.values()) and
                        all(all(positive(r, k) for k in ("beamFrames", "beeFrames", "remoteBondHits"))
                            for r in (owner, observer)) and
                        all(positive(server, k) for k in ("rotSettlements", "rotDirectHits", "rotDirectDamage")) and
                        type(consumed) in (int, float) and math.isfinite(consumed) and consumed > 0 and delivered)
    return dict(graphics_information_ui_tested=ui is not None, graphics_information_ui_report=ui,
                journey_progression_ui_tested=journey is not None, journey_progression_ui_report=journey,
                flying_blade_multiplayer_fixture_tested=mp is not None,
                flying_blade_multiplayer_fixture_report=mp,
                flying_blade_cross_family_multiplayer_tested=mixed,
                prehard_guard_dot_multiplayer_tested=prehard,
                flying_special_wood_bond_multiplayer_tested=wood_special,
                live_multiplayer_scope="flying_blade_cross_family_specials_and_wood_bond_network" if wood_special else
                    "flying_blade_cross_family_and_prehard_guard_dot_network" if prehard else
                    "flying_blade_cross_family_first_hit_and_mark" if mixed else
                    "flying_blade_mark_and_impact" if mp else None,
                full_mod_multiplayer_tested=False, natural_gameplay_tested=False)
