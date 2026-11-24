"""核对飞刃及剑灵真实三端迟加入、退出与重连的范围化证据。"""
import json
import sys
from pathlib import Path

def verify(root, package_hash, kind):
    try:
        from PIL import Image
    except ImportError as error:
        raise ValueError("缺少 PNG 解码器，不能核验生命周期截图") from error
    root = Path(root)
    data = json.loads((root / "multiplayer.json").read_text(encoding="utf-8-sig"))
    if kind not in ("flying-lifecycle", "living-lifecycle") or data.get("scenario") != kind or \
            data.get("passed") is not True or data.get("actualDedicatedServer") is not True or \
            data.get("actualClients") != 2 or data.get("lateJoin") is not True or data.get("ownerReconnect") is not True:
        raise ValueError("真实连接场景或总状态不符")
    records = data.get("records")
    if not isinstance(records, dict) or set(records) != {"server", "owner", "observer", "owner-reconnect"}:
        raise ValueError("缺少三端及重连记录")
    for name, record in records.items():
        expected_role = "owner" if name == "owner-reconnect" else name
        expected_state = "disconnected" if name == "owner" else "completed"
        if record.get("role") != expected_role or record.get("state") != expected_state or record.get("passed") is not True or \
                record.get("netMode") != (2 if name == "server" else 1) or record.get("productionPackageSha256") != package_hash:
            raise ValueError(f"{name} 状态、端类型或包摘要不符")
    server, observer = records["server"], records["observer"]
    if observer.get("capturedLate") is not True or observer.get("capturedReconnect") is not True:
        raise ValueError("缺少迟加入或重连画面")
    for name in ("observer-late-join.png", "observer-reconnect-impact.png"):
        with Image.open(root / name) as image:
            if image.format != "PNG" or image.width <= 0 or image.height <= 0:
                raise ValueError(f"截图无效：{name}")
            image.verify()
    if kind == "flying-lifecycle":
        valid = server.get("firstHitTick", -1) >= 0 and server.get("lateJoinFrames", -1) >= 30 and \
            server.get("ownerLeftTick", -1) > server.get("observerFirstSeen", -1) >= 0 and \
            0 <= server.get("serverCleanupFrames", -1) <= 180 and server.get("acceptedAfterDisconnect") == 0 and \
            server.get("otherPlayerAccepted", 0) > 0 and server.get("acceptedAfterReconnect", 0) > 0 and \
            server.get("marksAfterDisconnect") == 0 and server.get("marksAtReconnect") == 0 and \
            observer.get("observerControlLaunches", 0) > 0 and observer.get("oldDamageErrors") == 0 and \
            observer.get("expiredReplayErrors") == 0 and observer.get("postDisconnectBursts") == 0 and \
            0 <= observer.get("cleanupFrames", -1) <= 180 and observer.get("reconnectImpacts", 0) > 0
    else:
        valid = server.get("initialDamage", 0) > 0 and server.get("observerFirstSeenTick", -1) > server.get("initialDamageTick", -1) >= 0 and \
            server.get("oldSummonCount", 0) >= 8 and server.get("oldAttackCount", 0) > 0 and \
            0 <= server.get("summonCleanupFrames", -1) <= 180 and 0 <= server.get("attackCleanupFrames", -1) <= 180 and \
            server.get("postDisconnectDirectDamage") == 0 and server.get("reconnectSourceValid") is True and \
            server.get("reconnectSummons", 0) >= 8 and server.get("reconnectDamage", 0) > 0 and \
            observer.get("lateJoinSummons", 0) >= 8 and observer.get("lateJoinAttacks", 0) > 0
    if not valid:
        raise ValueError(f"{kind} 关键清理、来源或正对照条件未满足")
    print(f"PASS: {kind} 迟加入、离线清理与重连通过；生产包 {package_hash}")
    return True


if __name__ == "__main__":
    if len(sys.argv) != 4:
        raise SystemExit("用法：python checks/lifecycle_evidence.py <运行目录> <生产包sha256> <场景>")
    try:
        verify(sys.argv[1], sys.argv[2], sys.argv[3])
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit(str(error))
