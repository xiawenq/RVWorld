#!/usr/bin/env python3
"""生成用于验证 ZIP、7Z 和损坏数据识别的虚构样本。"""

import argparse
import hashlib
import json
import shutil
import struct
import subprocess
import zipfile
import zlib
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run_dir", type=Path, help="已存在的空测试目录")
    parser.add_argument("--seven-zip", default="7z", help="7z 命令路径")
    args = parser.parse_args()
    if not args.run_dir.is_dir() or any(args.run_dir.iterdir()):
        parser.error("测试目录必须已存在且为空")
    if shutil.which(args.seven_zip) is None:
        parser.error("找不到 7z 命令")

    data = bytes(range(256)) * 16 + b"RomVault archive fixture\n"
    payload = args.run_dir / "payload.bin"
    payload.write_bytes(data)
    valid_zip = args.run_dir / "valid.zip"
    with zipfile.ZipFile(valid_zip, "x", compression=zipfile.ZIP_STORED) as archive:
        archive.writestr("payload.bin", data)
    subprocess.run([args.seven_zip, "a", "-t7z", "-m0=lzma2", "-ms=off", "-mhc=off", "valid.7z", payload.name],
                   cwd=args.run_dir, check=True, stdout=subprocess.DEVNULL)

    original = valid_zip.read_bytes()
    broken = bytearray(original)
    filename_length, extra_length = struct.unpack_from("<HH", broken, 26)
    data_start = 30 + filename_length + extra_length
    broken[data_start + 1024] ^= 0x80
    (args.run_dir / "corrupt.zip").write_bytes(broken)
    unsupported = bytearray(original)
    central = unsupported.find(b"PK\x01\x02")
    if central < 0:
        raise ValueError("无法定位 ZIP 中央目录")
    struct.pack_into("<H", unsupported, 8, 222)
    struct.pack_into("<H", unsupported, central + 10, 222)
    (args.run_dir / "unsupported.zip").write_bytes(unsupported)
    (args.run_dir / "corrupt.7z").write_bytes((args.run_dir / "valid.7z").read_bytes()[:12])
    manifest = {
        "filename": payload.name,
        "size": len(data),
        "crc": f"{zlib.crc32(data):08x}",
        "sha1": hashlib.sha1(data).hexdigest(),
        "md5": hashlib.md5(data).hexdigest(),
    }
    (args.run_dir / "archive-manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"已在 {args.run_dir} 生成 ZIP、7Z 与损坏样本")


if __name__ == "__main__":
    main()
