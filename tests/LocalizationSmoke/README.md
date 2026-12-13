# 本地化运行验证

这是无第三方测试包的 Windows 桌面程序，加载已经构建的 `ROMVault38.dll` 和卫星资源。它在独立目录中检查旧配置与核心默认英文、英文/中文/缺少语言资源时的界面文字、真实空目录扫描进度、侧边按钮启停，以及选择并保存目录规则后枚举值是否一致。不会使用实际 ROM。

用装有 .NET 10 Windows SDK 的环境构建，然后传入应用构建目录和测试输出目录：

```bat
dotnet build tests\LocalizationSmoke\LocalizationSmoke.csproj -c Release
tests\LocalizationSmoke\bin\Release\net10.0-windows\LocalizationSmoke.exe <应用构建目录> <测试输出目录>
```

第二个目录下每次创建随机子目录，测试会在其中生成配置。应用必须先构建，且构建目录内包含 `zh-Hans` 卫星程序集；测试不会修改应用目录。

在本工作区的 macOS + CrossOver 环境中，也可在工作区根目录运行 `OUT_MAC="$PWD/out/i18n-branch" ./rv-smoke.sh`。脚本使用 `romvault` 容器，可通过 `BOTTLE` 指定其他容器。
