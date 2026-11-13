"""生产图鉴的布局矩阵及同包图片产物检查，供逐剑内容批次共用。"""
import hashlib
import json
import re


def catalogue_snapshot(data, production_ui, key, prefix, entries):
    count = len(entries) * 4
    if not production_ui(data) or data.get(key) is not True or type(data.get(key + "Scenes")) is not int or data[key + "Scenes"] != count:
        return False
    rows = data.get(key + "Frames")
    if not isinstance(rows, list) or len(rows) != count:
        return False
    layouts = (("wide", 1440, 900, 1, False), ("compact", 800, 600, 1, False),
               ("compact-scrolled", 800, 600, 1, True), ("scale125", 1600, 1000, 1.25, False))
    expected = {f"{prefix}-catalogue-{number}-{name}-{mode}": (number, width, height, scale, scroll)
                for number, name in entries.items() for mode, width, height, scale, scroll in layouts}
    actual = set()
    for row in rows:
        if not isinstance(row, dict) or any(type(row.get(k)) is not int for k in
                ("number", "focus", "scope", "era", "width", "height", "detailScroll")) or \
                type(row.get("scale")) not in (int, float) or row.get("selected") is not True or row.get("scrolled") is not True or \
                row["focus"] != row["number"] or row["scope"] != 0 or row["era"] != -1 or row["detailScroll"] < 0:
            return False
        name = row.get("name")
        if not isinstance(name, str) or name in actual or expected.get(name) != \
                (row["number"], row["width"], row["height"], row["scale"], row["detailScroll"] > 0):
            return False
        actual.add(name)
    return actual == set(expected)


def image_matches(path, digest, size):
    # 资产检查已使用Pillow；缺少解码器时不能宣称图片验收通过。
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


def catalogue_files(report_path, key):
    try:
        data = json.loads(report_path.read_text(encoding="utf-8-sig"))
        rows = data[key + "Frames"]
        if not isinstance(rows, list) or not rows:
            return False
        for row in rows:
            name = row["name"]
            if not isinstance(name, str) or not re.fullmatch(r"[a-z]+-catalogue-\d+-[a-z]+-(wide|compact|compact-scrolled|scale125)", name):
                return False
            if not image_matches(report_path.parent / (name + ".png"), row["screenshotSha256"], (row["width"], row["height"])):
                return False
        return len(rows) == data[key + "Scenes"]
    except (OSError, ValueError, KeyError, TypeError):
        return False
