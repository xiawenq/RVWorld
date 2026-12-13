#!/usr/bin/env python3
"""生成大小、CRC 相同但内容及强哈希不同的隔离测试数据。"""

import argparse
import json
import zlib
from pathlib import Path

from create_synthetic_set import hashes, make_zip


def collide(prefix, target_crc):
    """通过四字节补丁解 CRC32 的线性方程，得到指定 CRC。"""
    base = zlib.crc32(prefix + bytes(4))
    basis = {}
    for bit in range(32):
        column = zlib.crc32(prefix + (1 << bit).to_bytes(4, "little")) ^ base
        mask = 1 << bit
        while column:
            pivot = column.bit_length() - 1
            if pivot not in basis:
                basis[pivot] = (column, mask)
                break
            column ^= basis[pivot][0]
            mask ^= basis[pivot][1]
    delta = target_crc ^ base
    patch = 0
    while delta:
        pivot = delta.bit_length() - 1
        column, mask = basis[pivot]
        delta ^= column
        patch ^= mask
    return prefix + patch.to_bytes(4, "little")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    root = parser.parse_args().directory.resolve()
    root.mkdir(parents=True, exist_ok=False)
    wanted = b"RomVault expected collision sample A" + bytes(4)
    other = collide(b"RomVault expected collision sample B", zlib.crc32(wanted))
    expected, wrong = hashes(wanted), hashes(other)
    assert expected["size"] == wrong["size"] and expected["crc"] == wrong["crc"]
    assert expected["sha1"] != wrong["sha1"] and expected["md5"] != wrong["md5"]
    (root / "DatRoot").mkdir()
    (root / "ToSort").mkdir()
    dat = ('<?xml version="1.0" encoding="utf-8"?>\n<datafile>\n'
           '  <header><name>HashBoundary</name><rootdir>HashBoundary</rootdir>'
           '<description>自制哈希碰撞样本</description><version>1</version></header>\n'
           f'  <game name="wanted"><rom name="wanted.bin" size="{expected["size"]}" '
           f'crc="{expected["crc"]}" sha1="{expected["sha1"]}" md5="{expected["md5"]}" /></game>\n'
           '</datafile>\n')
    (root / "DatRoot" / "hash-boundary.dat").write_text(dat, encoding="utf-8")
    make_zip(root / "ToSort" / "collision.zip", "wrong.bin", other)
    make_zip(root / "good.zip", "good.bin", wanted)
    (root / "hash-manifest.json").write_text(
        json.dumps({"expected": expected, "collision": wrong}, indent=2) + "\n", encoding="utf-8")
    print("已生成 CRC 相同、强哈希不同的隔离样本")


if __name__ == "__main__":
    main()
