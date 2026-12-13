# 自制测试样本

`create_synthetic_set.py` 用标准库生成三个虚构游戏的 DAT、两个 ZIP 和一个 ToSort 文件，不包含商业 ROM。完整项、可从 ToSort 找回的缺失项以及没有正确来源的损坏项分别用于比较扫描和修复前后的行为。

```sh
python3 src/RVWorld/tests/fixtures/create_synthetic_set.py out/i18n-branch/run
```

只对专用运行目录执行，脚本拒绝覆盖已有的同名样本。清单 `synthetic-manifest.json` 记录 DAT 中的期望大小和哈希，以及损坏文件的实际哈希。RomVault 的修复操作会移动或修改样本，复测前应另建空的独立运行目录并重新生成；不要对自己的 ROM 集合执行验证。

`create_fbneo_fixture.py` 可从用户提供的只读 FBNeo Arcade DAT 和 `1941.zip` 制作单游戏副本：它校验 19 个成员的大小和 CRC，验证 ZIP 解压，记录原始 DAT 与 ZIP 的 SHA256，并拒绝在非空目录中运行。`tests/LocalizationSmoke/README.md` 说明如何通过工作区脚本运行；真实资产与生成副本均不加入仓库。
