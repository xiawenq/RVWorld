#!/usr/bin/env python3
"""仅修改隔离副本，构造坏标识和缺少父盘的 CHD 测试输入。"""

import argparse
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="已复制 2048.chd 的隔离目录")
    args = parser.parse_args()
    source = (args.directory / "2048.chd").read_bytes()
    if len(source) < 124 or source[:16] != b"MComprHD\x00\x00\x00\x7c\x00\x00\x00\x05":
        parser.error("源副本不是预期的 CHD v5")
    broken = bytearray(source)
    broken[0] ^= 0x01
    parent = bytearray(source)
    parent[104] = 0x01
    for name, contents in (("invalid-header.chd", broken), ("parent-required.chd", parent)):
        with (args.directory / name).open("xb") as output:
            output.write(contents)
    print("已生成 CHD 坏标识和缺少父盘测试副本")


if __name__ == "__main__":
    main()
