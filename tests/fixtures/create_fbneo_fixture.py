#!/usr/bin/env python3
"""从只读 FBNeo 原始资产提取单个游戏，复制到隔离的测试目录。"""

import argparse
import hashlib
import json
import shutil
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dat", type=Path, help="只读 FBNeo Arcade 原始 DAT")
    parser.add_argument("archive", type=Path, help="只读 1941.zip 原件")
    parser.add_argument("run_dir", type=Path, help="已存在的空测试目录")
    args = parser.parse_args()
    if not args.run_dir.is_dir() or any(args.run_dir.iterdir()):
        parser.error("测试目录必须已存在且为空")

    root = ET.parse(args.dat).getroot()
    games = [game for game in root.findall("game") if game.get("name") == "1941"]
    header = root.find("header")
    if len(games) != 1 or header is None:
        parser.error("原始 DAT 必须包含一个 1941 游戏和 header")
    game = games[0]
    if game.get("cloneof") or game.get("romof"):
        parser.error("样本有父游戏依赖，不能直接提取为单游戏 DAT")
    roms = game.findall("rom")
    expected = {rom.get("name"): (int(rom.get("size")), int(rom.get("crc"), 16)) for rom in roms}
    if len(roms) != 19 or len(expected) != 19:
        parser.error("DAT 中的 1941 游戏必须包含 19 个名称不同的 ROM")
    with zipfile.ZipFile(args.archive) as archive:
        members = archive.infolist()
        actual = {info.filename: (info.file_size, info.CRC) for info in members}
        if len(members) != 19 or actual != expected:
            parser.error("ZIP 的文件名、大小或 CRC 与 DAT 不一致")
        damaged = archive.testzip()
        if damaged:
            parser.error("ZIP 解压 CRC 校验失败：" + damaged)

    # 仅调整新 DAT 的根目录，游戏条目和原始档案均不改动。
    for item in header.findall("rootdir"):
        header.remove(item)
    ET.SubElement(header, "rootdir").text = "Real1941"
    subset = ET.Element("datafile")
    subset.extend([header, game])
    dat_dir = args.run_dir / "DatRoot"
    rom_dir = args.run_dir / "RomRoot" / "Real1941"
    dat_dir.mkdir(parents=True)
    rom_dir.mkdir(parents=True)
    (args.run_dir / "ToSort").mkdir()
    ET.ElementTree(subset).write(dat_dir / "1941.dat", encoding="utf-8", xml_declaration=True)
    shutil.copyfile(args.archive, rom_dir / "1941.zip")
    manifest = {
        "game": "1941",
        "member_count": len(expected),
        "original_dat_sha256": sha256(args.dat),
        "original_zip_sha256": sha256(args.archive),
        "members": {name: {"size": size, "crc": f"{crc:08x}"} for name, (size, crc) in sorted(expected.items())},
    }
    if sha256(rom_dir / "1941.zip") != manifest["original_zip_sha256"]:
        raise ValueError("ZIP 副本的 SHA256 与原件不一致")
    (args.run_dir / "real-manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"已在 {args.run_dir} 生成 FBNeo 1941 隔离样本，19 个文件均已校验")


if __name__ == "__main__":
    main()
