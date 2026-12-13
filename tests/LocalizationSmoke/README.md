# 本地化运行验证

这是无第三方测试包的 Windows 桌面程序，加载已经构建的 `ROMVault38.dll` 和卫星资源。它在独立目录中检查旧配置、语言回退、界面文字和规则持久化；使用自制样本验证 DAT 哈希、扫描、缓存恢复、修复候选及实际修复，比较各语言下的文件状态和修复后内容。CRC 碰撞样本还用于隔离的失败修复实验，检查强哈希错误和来源副本保全。

DatVault 测试打开实际设置对话框，检查公开版无法联网验证时不误报成功、空密钥不会调用验证器，以及模拟验证器返回有效和无效时的三语提示。测试只使用虚构密钥，不发起在线验证。

缺失 DAT 根目录和扫描时文件消失的错误在三种界面语言下分别验证，包含中文及花括号路径；内部扫描错误的诊断回调仅在测试进程内捕获，不连接外部服务。

导入两个指向同一虚拟目录的自制 DAT，并建立与虚拟目录同名的实际目录，分别检查冲突提示、文件名、原始诊断和移除冲突后的目录树；三种界面语言使用各自的隔离目录。

修复目标在数据库中缺失、修复状态异常时，验证三种语言的提示、路径及状态字段；错误上报回调在测试进程内捕获，确认诊断保留原始英文。

SAM 归档窗口在同一窗口连续运行试运行和实际整理，核对选项编号、双语状态、试运行字节不变及整理前后的成员 SHA256。测试覆盖常见错误前缀、真实日志窗口、路径及异常详情原样保留，并启动独立 `sam` 子进程检查保存的中英文设置和未知语言回退；测试结束后关闭该进程。

安全回归仅操作自制副本：在输出前制造目标冲突、锁定源归档或目录内文件，并模拟归档关闭异常，检查失败状态、源数据或已完成输出是否保留；另做 ZIP/7Z 格式往返，比较成员内容。这些实验不代表已覆盖断电、所有文件系统或真实 Windows。

用装有 Python 3 和 .NET 10 Windows SDK 的环境构建，先在空目录生成样本，然后传入应用构建目录、测试输出目录和样本目录：

```bat
dotnet build tests\LocalizationSmoke\LocalizationSmoke.csproj -c Release
mkdir C:\rv-fixture
python tests\fixtures\create_synthetic_set.py C:\rv-fixture
python tests\fixtures\create_hash_boundary_set.py C:\rv-fixture\hash-boundary
tests\LocalizationSmoke\bin\Release\net10.0-windows\LocalizationSmoke.exe <应用构建目录> <测试输出目录> C:\rv-fixture
```

第二个目录下每次创建随机子目录，测试会复制样本、生成配置并修改副本；实际修复前会检查整个文件树及配置路径都在该隔离目录内。损坏缓存用独立子进程测试，避免核心错误处理提前结束主测试。原始样本和应用目录不会被修改。应用必须先构建，且构建目录内包含 `zh-Hans` 卫星程序集。

在本工作区的 macOS + CrossOver 环境中，也可在工作区根目录运行 `OUT_MAC="$PWD/out/i18n-branch" ./rv-smoke.sh`。脚本使用 `romvault` 容器，可通过 `BOTTLE` 指定其他容器。

可选真实样本：设置 `REAL_DATA_ROOT=/Volumes/data/arcade-pool-overflow/testdata` 后运行同一命令。脚本只读原 DAT 和 `1941.zip`，生成单游戏 DAT 和 ZIP 副本，核对原始 ZIP 的 SHA256，并在两个独立副本中比较中英文 Level2 扫描结果；SAM 再复制该 ZIP，检查整理前后 19 个成员的内容。真实 ROM 和提取的 DAT 不应提交到仓库或分发。

再设置 `REAL_FULL_DAT=1` 可额外复制并导入完整 FBNeo Arcade DAT，然后扫描唯一放入的 `1941.zip`；检查导入总数的变化及 19 个成员，并在测试前后对比原 DAT、ZIP 与副本。这项检查需要额外空间，默认关闭。

若系统提供 `7z`，脚本还会生成 ZIP/7Z 格式样本，检查正常数据的哈希以及损坏数据的浅扫、深扫和不支持方法。设置 `REAL_DATA_ROOT` 时会复制四个 CHD 演示样本，验证头部、深检、坏签名及构造的父盘依赖，并检查真实 Ikaruga 单盘副本的头部；设置 `REAL_IKARUGA_DEEP=1` 可对该副本做深检。测试前后会比较原件和副本。未设置真实数据路径时跳过 CHD 部分。
