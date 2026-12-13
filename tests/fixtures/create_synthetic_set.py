#!/usr/bin/env python3
"""在独立运行目录中生成可重复的 DAT、ZIP 和待整理文件。"""

import argparse
import hashlib
import json
import zipfile
import zlib
from pathlib import Path


def hashes(data):
    return {
        "size": len(data),
        "crc": f"{zlib.crc32(data):08x}",
        "sha1": hashlib.sha1(data).hexdigest(),
        "md5": hashlib.md5(data).hexdigest(),
    }


def make_zip(path, filename, data):
    info = zipfile.ZipInfo(filename, (1980, 1, 1, 0, 0, 0))
    info.compress_type = zipfile.ZIP_DEFLATED
    with zipfile.ZipFile(path, "x") as archive:
        archive.writestr(info, data)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run_dir", type=Path, help="独立的 RomVault 运行目录")
    args = parser.parse_args()
    root = args.run_dir.resolve()
    if not root.is_dir():
        parser.error("运行目录必须已经存在")

    # 不覆盖现有文件；修复功能会修改样本，只能在专用运行目录中使用。
    destinations = [
        root / "DatRoot" / "synthetic.dat",
        root / "RomRoot" / "Synthetic" / "present.zip",
        root / "RomRoot" / "Synthetic" / "damaged.zip",
        root / "ToSort" / "alternate-name.bin",
        root / "synthetic-manifest.json",
    ]
    existing = [str(path) for path in destinations if path.exists()]
    if existing:
        parser.error("样本文件已存在，拒绝覆盖：" + ", ".join(existing))

    present = b"RomVault synthetic sample: present\n"
    missing = b"RomVault synthetic sample: recoverable\n"
    expected = b"RomVault synthetic sample: expected\n"
    damaged = b"RomVault synthetic sample: damaged!\n"
    games = [
        ("present", "present.bin", present),
        ("missing", "missing.bin", missing),
        ("damaged", "damaged.bin", expected),
    ]

    rows = []
    for game, filename, data in games:
        metadata = hashes(data)
        rows.append(
            f'  <game name="{game}"><description>{game} sample</description>'
            f'<rom name="{filename}" size="{metadata["size"]}" '
            f'crc="{metadata["crc"]}" sha1="{metadata["sha1"]}" '
            f'md5="{metadata["md5"]}" /></game>'
        )
    dat = "\n".join([
        '<?xml version="1.0" encoding="utf-8"?>',
        "<datafile>",
        "  <header><name>Synthetic</name><rootdir>Synthetic</rootdir>"
        "<description>自制测试数据</description><version>1</version></header>",
        *rows,
        "</datafile>",
        "",
    ])

    for directory in {path.parent for path in destinations}:
        directory.mkdir(parents=True, exist_ok=True)
    destinations[0].write_text(dat, encoding="utf-8")
    make_zip(destinations[1], "present.bin", present)
    make_zip(destinations[2], "damaged.bin", damaged)
    destinations[3].write_bytes(missing)
    manifest = {
        "purpose": "自制数据：完整、可由 ToSort 找回、损坏且无来源",
        "expected": {game: {"file": filename, **hashes(data)} for game, filename, data in games},
        "damaged_actual": hashes(damaged),
    }
    destinations[4].write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"已在 {root} 生成独立测试样本")


if __name__ == "__main__":
    main()
