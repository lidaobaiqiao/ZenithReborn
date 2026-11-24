"""读取当前包的内容验收证据；不沿用旧包哈希，不把局部联机扩大为全模组结论。"""
import json
import math
import contextlib
import io
from antlion_evidence import verify as verify_antlion
from volcano_flash_evidence import verify as verify_volcano_flash
from lifecycle_evidence import verify as verify_lifecycle
from flying_contract_evidence import contract_multiplayer, contract_multiplayer_files, contract_render, contract_render_files
from cavern_sword_evidence import cavern_catalogue_ui, cavern_catalogue_files, cavern_multiplayer, cavern_multiplayer_files, cavern_effects_snapshot, cavern_effects_files
from early_sword_evidence import early_catalogue_ui, early_catalogue_files, early_multiplayer, early_multiplayer_files


def content_evidence(output, package_hash):
    antlion_mp = None
    volcano_flash_mp = None
    lifecycle_mp = {"flying-lifecycle": None, "living-lifecycle": None}
    for path in sorted(output.glob("flying-mp-*/multiplayer.json"), key=lambda p: p.stat().st_mtime, reverse=True):
        try:
            data = json.loads(path.read_text(encoding="utf-8-sig"))
            kind = data.get("scenario")
            if kind not in lifecycle_mp or lifecycle_mp[kind] is not None:
                continue
            with contextlib.redirect_stdout(io.StringIO()):
                verify_lifecycle(path.parent, package_hash, kind)
            lifecycle_mp[kind] = str(path.relative_to(output))
        except (OSError, ValueError, KeyError, TypeError):
            continue
    for path in sorted(output.glob("flying-mp-*/multiplayer.json"), key=lambda p: p.stat().st_mtime, reverse=True):
        try:
            server = json.loads((path.parent / "server.json").read_text(encoding="utf-8-sig"))
            if server.get("productionPackageSha256") != package_hash:
                continue
            with contextlib.redirect_stdout(io.StringIO()):
                verify_antlion(path.parent)
            if antlion_mp is None:
                antlion_mp = str(path.relative_to(output))
            if volcano_flash_mp is None:
                try:
                    with contextlib.redirect_stdout(io.StringIO()):
                        verify_volcano_flash(path.parent)
                    volcano_flash_mp = str(path.relative_to(output))
                except (OSError, ValueError, KeyError, TypeError, IndexError):
                    pass
            if volcano_flash_mp is not None:
                break
        except (OSError, ValueError, KeyError, TypeError):
            continue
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
    early_ui = latest("information-ui-*/*/gpu.json", lambda d: early_catalogue_ui(d, production_ui))
    if early_ui and not early_catalogue_files(output / early_ui):
        early_ui = None

    cavern_ui = latest("information-ui-*/*/gpu.json", lambda d: cavern_catalogue_ui(d, production_ui) and cavern_effects_snapshot(d))
    if cavern_ui and not (cavern_catalogue_files(output / cavern_ui) and cavern_effects_files(output / cavern_ui)):
        cavern_ui = None

    def multiplayer(data):
        if data.get("passed") is not True or data.get("actualDedicatedServer") is not True or type(data.get("actualClients")) is not int or data.get("actualClients") != 2:
            return False
        records = data.get("records", {})
        if not isinstance(records, dict) or set(records) != {"server", "owner", "observer"}:
            return False
        for role, mode in (("server", 2), ("owner", 1), ("observer", 1)):
            record = records[role]
            if not isinstance(record, dict) or record.get("role") != role or record.get("passed") is not True or type(record.get("netMode")) is not int or record.get("netMode") != mode or \
                    record.get("productionPackageSha256") != package_hash or record.get("worldReady") is not True:
                return False
        players = [records[role].get("player") for role in ("owner", "observer")]
        return all(type(player) is int and 0 <= player < 255 for player in players) and players[0] != players[1]

    mp = latest("flying-mp-*/multiplayer.json", lambda d: multiplayer(d) and
                all(r.get("earlySwordSetup") is not True and r.get("cavernSwordSetup") is not True and r.get("flyingContractSetup") is not True for r in d["records"].values()))
    early_mp = latest("flying-mp-*/multiplayer.json", lambda d: early_multiplayer(d, package_hash, multiplayer))
    if early_mp and not early_multiplayer_files(output / early_mp):
        early_mp = None
    cavern_mp = latest("flying-mp-*/multiplayer.json", lambda d: cavern_multiplayer(d, package_hash, multiplayer))
    if cavern_mp and not cavern_multiplayer_files(output / cavern_mp):
        cavern_mp = None
    contract_mp = latest("flying-mp-*/multiplayer.json", lambda d: contract_multiplayer(d, package_hash))
    if contract_mp and not contract_multiplayer_files(output / contract_mp):
        contract_mp = None
    contract_gpu = latest("flying-contract-render-*/*/gpu.json", lambda d: contract_render(d, package_hash))
    if contract_gpu and not contract_render_files(output / contract_gpu):
        contract_gpu = None
    mixed = prehard = wood_special = birth_curse = False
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
        def births(r):
            rows = r.get("birthSnapshots")
            if r.get("birthCurseSetup") is not True or type(r.get("birthChanges")) is not int or r["birthChanges"] != 0 or \
                    not isinstance(rows, list) or len(rows) < 80:
                return None
            result = []
            for row in rows:
                if not isinstance(row, dict) or any(type(row.get(k)) is not int for k in ("owner", "identity", "host")) or \
                        row["owner"] != owner["player"] or row["identity"] < 0 or row["host"] <= 0 or type(row.get("disabled")) is not bool or \
                        any(type(row.get(k)) not in (int, float) or not math.isfinite(row[k]) for k in ("x", "y")):
                    return None
                if not 0 < row["x"] ** 2 + row["y"] ** 2 <= 48 ** 2:
                    return None
                result.append((row["owner"], row["identity"], row["host"], row["x"], row["y"], row["disabled"]))
            # 远端预测移除后可重建同一出生实体；完整指纹用于去掉此类重复观察。
            return set(result) if {v[5] for v in result} == {False, True} else None
        snapshots = [births(record[r]) for r in ("server", "owner", "observer")]
        # 本次拥有端的实际出生指纹必须全部唯一；若碰巧重复则证据不具备区分力，不能直接盖章。
        birth_curse = (wood_special and snapshots[0] is not None and snapshots[0] == snapshots[1] == snapshots[2] and
                       len(snapshots[1]) == len(owner["birthSnapshots"]))
    return dict(antlion_multiplayer_tested=antlion_mp is not None, antlion_multiplayer_report=antlion_mp,
                volcano_flash_multiplayer_tested=volcano_flash_mp is not None, volcano_flash_multiplayer_report=volcano_flash_mp,
                flying_lifecycle_multiplayer_tested=lifecycle_mp["flying-lifecycle"] is not None,
                flying_lifecycle_multiplayer_report=lifecycle_mp["flying-lifecycle"],
                living_lifecycle_multiplayer_tested=lifecycle_mp["living-lifecycle"] is not None,
                living_lifecycle_multiplayer_report=lifecycle_mp["living-lifecycle"],
                cavern_sword_catalogue_ui_tested=cavern_ui is not None, cavern_sword_catalogue_ui_report=cavern_ui,
                graphics_cavern_sword_effects_tested=cavern_ui is not None,
                cavern_sword_multiplayer_tested=cavern_mp is not None, cavern_sword_multiplayer_report=cavern_mp,
                graphics_information_ui_tested=ui is not None, graphics_information_ui_report=ui,
                journey_progression_ui_tested=journey is not None, journey_progression_ui_report=journey,
                early_sword_catalogue_ui_tested=early_ui is not None, early_sword_catalogue_ui_report=early_ui,
                early_sword_multiplayer_tested=early_mp is not None, early_sword_multiplayer_report=early_mp,
                flying_blade_multiplayer_fixture_tested=mp is not None,
                flying_blade_multiplayer_fixture_report=mp,
                flying_blade_cross_family_multiplayer_tested=mixed,
                prehard_guard_dot_multiplayer_tested=prehard,
                flying_special_wood_bond_multiplayer_tested=wood_special,
                flying_birth_curse_multiplayer_tested=birth_curse,
                live_multiplayer_scope="flying_contracts_blunt_retire_range_scale_return" if contract_mp else
                    "cavern_swords_authoritative_control_and_locked_cut" if cavern_mp else
                    "early_four_swords_own_support_network" if early_mp else
                    "flying_blade_birth_curses_specials_and_wood_bond_network" if birth_curse else
                    "flying_blade_cross_family_specials_and_wood_bond_network" if wood_special else
                    "flying_blade_cross_family_and_prehard_guard_dot_network" if prehard else
                    "flying_blade_cross_family_first_hit_and_mark" if mixed else
                    "flying_blade_mark_and_impact" if mp else None,
                flying_contract_multiplayer_tested=contract_mp is not None,
                flying_contract_multiplayer_report=contract_mp,
                flying_contract_production_gpu_tested=contract_gpu is not None,
                flying_contract_production_gpu_report=contract_gpu,
                full_mod_multiplayer_tested=False, natural_gameplay_tested=False)
