#!/usr/bin/env python3
"""把已有边条镜像拼接成循环纹理，并输出用于检查的平铺图。"""

import argparse
from pathlib import Path
from PIL import Image


def main():
    parser = argparse.ArgumentParser(description="为界面边框制作双向对称的可重复边条")
    parser.add_argument("--horizontal", required=True, type=Path, help="原水平边条 PNG")
    parser.add_argument("--vertical", required=True, type=Path, help="原竖直边条 PNG")
    parser.add_argument("--outdir", required=True, type=Path, help="输出目录，不覆盖原图")
    args = parser.parse_args()
    args.outdir.mkdir(parents=True, exist_ok=True)

    for name, source, horizontal in (("OrnateTopV2", args.horizontal, True),
                                     ("OrnateSideV2", args.vertical, False)):
        original = Image.open(source).convert("RGBA")
        size = (original.width * 2, original.height) if horizontal else (original.width, original.height * 2)
        tile = Image.new("RGBA", size)
        tile.paste(original, (0, 0))
        flip = Image.Transpose.FLIP_LEFT_RIGHT if horizontal else Image.Transpose.FLIP_TOP_BOTTOM
        tile.paste(original.transpose(flip), (original.width, 0) if horizontal else (0, original.height))
        tile.save(args.outdir / (name + ".png"))
        preview = Image.new("RGBA", (tile.width * (4 if horizontal else 1), tile.height * (1 if horizontal else 4)))
        for i in range(4):
            preview.paste(tile, (i * tile.width, 0) if horizontal else (0, i * tile.height))
        preview.save(args.outdir / (name + "-平铺预览.png"))
        first = [tile.getpixel((0, y)) for y in range(tile.height)] if horizontal else [tile.getpixel((x, 0)) for x in range(tile.width)]
        last = [tile.getpixel((tile.width - 1, y)) for y in range(tile.height)] if horizontal else [tile.getpixel((x, tile.height - 1)) for x in range(tile.width)]
        print(f"{name}: {tile.width}x{tile.height}，接缝像素一致={first == last}")


if __name__ == "__main__":
    main()
