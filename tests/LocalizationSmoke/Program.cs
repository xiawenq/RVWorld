using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;
using System.Xml.Serialization;

internal static class Program
{
    private static Assembly _app;
    private static Assembly _core;
    private static Type _settingsType;
    private static string _appDirectory;
    private static string _testDirectory;
    private static string _fixtureDirectory;
    private static readonly List<string> ProgressMessages = new List<string>();
    private static readonly List<string> WorkerErrors = new List<string>();
    private static readonly List<string> WorkerErrorFiles = new List<string>();
    private static string _referenceSnapshot;
    private static string _referenceRepairedSnapshot;
    private static string _referenceDatExport;
    private static object _cancelWorker;
    private static readonly List<string> DatErrors = new List<string>();
    private static readonly List<string> DatErrorFiles = new List<string>();
    private static readonly List<string> SentDiagnostics = new List<string>();
    private static string _samCollisionTarget;
    private static bool _samCollisionInjected;
    private static string _samLockTarget;
    private static FileStream _samLockHandle;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 4 && args[0] == "--cache-corrupt-child")
                return TestCorruptCacheChild(args);
            bool keyValidationOnly = args.Length == 4 && args[0] == "--datvault-only";
            if (keyValidationOnly)
                args = args.Skip(1).ToArray();
            if (args.Length < 3 || args.Length > 4)
                throw new ArgumentException("参数：RomVault 构建目录、独立测试输出目录、自制样本目录、可选的 FBNeo 1941 样本目录");

            _appDirectory = Path.GetFullPath(args[0]);
            _testDirectory = Path.Combine(Path.GetFullPath(args[1]), Guid.NewGuid().ToString("N"));
            _fixtureDirectory = Path.GetFullPath(args[2]);
            Directory.CreateDirectory(_testDirectory);
            AssemblyLoadContext.Default.Resolving += ResolveAssembly;
            _core = Assembly.LoadFrom(Path.Combine(_appDirectory, "RomVaultCore.dll"));
            _app = Assembly.LoadFrom(Path.Combine(_appDirectory, "ROMVault38.dll"));
            _settingsType = _core.GetType("RomVaultCore.Settings", true);
            Type reportError = _core.GetType("RomVaultCore.ReportError", true);
            reportError.GetField("ErrorForm").SetValue(null, Delegate.CreateDelegate(
                reportError.GetNestedType("ShowError"), typeof(Program).GetMethod(nameof(RecordError), BindingFlags.Static | BindingFlags.NonPublic)));
            reportError.GetField("Dialog").SetValue(null, Delegate.CreateDelegate(
                reportError.GetNestedType("MessageDialog"), typeof(Program).GetMethod(nameof(RecordDialog), BindingFlags.Static | BindingFlags.NonPublic)));
            Application.SetCompatibleTextRenderingDefault(false);

            TestDatVaultKeyValidation();
            if (keyValidationOnly)
            {
                Console.WriteLine("DATVAULT_VALIDATION_TEST_OK");
                return 0;
            }

            TestSamFailureSafety(Environment.GetEnvironmentVariable("RV_ARCHIVE_FIXTURE"));
            TestOldConfig();
            TestSettingsDiagnostics();
            TestCoreDefaultLanguage();
            TestScanAndDatErrors();
            TestFixErrorTexts();
            TestArchiveErrorText();
            TestDatInputs();
            TestCacheFailures();
            string english = TestLanguage("en", "Set DAT Rules", "Uncompressed", "Update DATs");
            string chinese = TestLanguage("zh-Hans", "设置 DAT 规则", "不压缩", "更新 DAT");
            string fallback = TestLanguage("fr-FR", "Set DAT Rules", "Uncompressed", "Update DATs");
            Assert(english == chinese && english == fallback, "不同语言保存的规则值不一致");
            TestSamProcess("en");
            TestSamProcess("zh-Hans");
            TestSamProcess("unsupported-language");
            TestHashBoundary();
            TestCollisionRepairFailure();
            if (args.Length == 4)
            {
                string realEnglish = TestRealFixture("en", args[3]);
                string realChinese = TestRealFixture("zh-Hans", args[3]);
                Assert(realEnglish == realChinese, "真实样本的中英文扫描结果不一致");
                TestSam("zh-Hans", Path.Combine(args[3], @"RomRoot\Real1941\1941.zip"));
            }
            string fullDat = Environment.GetEnvironmentVariable("RV_FBNEO_FULL_FIXTURE");
            if (!string.IsNullOrEmpty(fullDat))
                TestFullDat(fullDat);
            string archives = Environment.GetEnvironmentVariable("RV_ARCHIVE_FIXTURE");
            if (!string.IsNullOrEmpty(archives))
                TestArchiveFormats(archives);
            Console.WriteLine("通过：旧配置、资源回退、自制样本导入和扫描、查找修复、界面选项及规则持久化");
            Console.WriteLine("独立测试数据：" + _testDirectory);
            Console.WriteLine("本地化回归全部完成");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("本地化验证失败：" + error);
            return 1;
        }
    }

    private static Assembly ResolveAssembly(AssemblyLoadContext context, AssemblyName name)
    {
        string directory = string.IsNullOrEmpty(name.CultureName)
            ? _appDirectory : Path.Combine(_appDirectory, name.CultureName);
        string path = Path.Combine(directory, name.Name + ".dll");
        return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
    }

    private static void TestOldConfig()
    {
        XmlSerializer serializer = new XmlSerializer(_settingsType);
        using StringReader oldConfig = new StringReader("<Settings />");
        object settings = serializer.Deserialize(oldConfig);
        Assert((string)_settingsType.GetField("UILanguage").GetValue(settings) == "en", "旧配置未回退到英文");
    }

    private static void TestSettingsDiagnostics()
    {
        string directory = Path.Combine(_testDirectory, "duplicate-config");
        Directory.CreateDirectory(directory);
        Directory.SetCurrentDirectory(directory);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        IList rules = (IList)_settingsType.GetField("DatRules").GetValue(settings);
        IList mappings = (IList)_settingsType.GetField("DirMappings").GetValue(settings);
        rules.Add(rules[0]);
        mappings.Add(mappings[0]);
        using (FileStream file = File.Create(Path.Combine("config", "RomVault3cfg.xml")))
            new XmlSerializer(_settingsType).Serialize(file, settings);

        object[] legacyArgs = { null };
        object legacy = _settingsType.GetMethod("SetDefaults").Invoke(null, legacyArgs);
        string expected = "Multiple DAT rules / directory mappings exist for the following paths:\n\n" +
            "DAT Rules:\nRomVault\n\n\nDirectory Mappings:\nRomVault\n\n\n" +
            "The first instance of any duplicate rule will be used. Unused duplicates will be removed on the next configuration save.";
        Assert((string)legacyArgs[0] == expected, "命令行重复配置诊断的英文内容发生变化");
        Assert(((IList)_settingsType.GetField("DatRules").GetValue(legacy)).Count == 1 &&
            ((IList)_settingsType.GetField("DirMappings").GetValue(legacy)).Count == 1, "重复配置未按原规则去重");

        object[] diagnosticArgs = { null };
        object typed = _settingsType.GetMethod("SetDefaultsWithDiagnostics").Invoke(null, diagnosticArgs);
        object diagnostics = diagnosticArgs[0];
        Assert(((IList)_settingsType.GetField("DatRules").GetValue(typed)).Count == 1 &&
            ((IList)_settingsType.GetField("DirMappings").GetValue(typed)).Count == 1, "界面配置去重结果与命令行不一致");
        Type program = _app.GetType("ROMVault.Program", true);
        MethodInfo format = program.GetMethod("FormatSettingsDiagnostics", BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo getCulture = program.GetMethod("GetUiCulture", BindingFlags.Static | BindingFlags.NonPublic);
        foreach ((string input, string output) in new[] { ("zh-Hans", "zh-Hans"), ("en", "en"), ("zh-CN", "en"), ("unknown-language", "en") })
            Assert(((CultureInfo)getCulture.Invoke(null, new object[] { input })).Name == output, "界面语言回退错误：" + input);
        Assert(((CultureInfo)getCulture.Invoke(null, new object[] { null })).Name == "en", "空界面语言未回退英文");
        foreach (string language in new[] { "en", "zh-Hans", "fr-FR" })
        {
            Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            string message = (string)format.Invoke(null, new[] { diagnostics });
            if (language == "zh-Hans")
                Assert(message.Contains("DAT 规则：\nRomVault") && message.Contains("目录映射：\nRomVault"), "中文重复配置诊断或路径错误");
            else
                Assert(message == expected, language + " 重复配置诊断未回退到原英文");
        }
    }

    private static void TestCoreDefaultLanguage()
    {
        CultureInfo previous = Thread.CurrentThread.CurrentUICulture;
        Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hans");
        Type coreText = _core.GetType("RomVaultCore.CoreText", true);
        string value = (string)coreText.GetMethod("Get").Invoke(null, new object[] { "ScanDats" });
        Assert(value == "Scanning Dats", "核心默认语言应保持英文");
        foreach (string hash in new[] { "CRC", "SHA1", "MD5" })
        {
            string key = hash == "CRC" ? "FixCrcChecksumError" : hash == "SHA1" ? "FixSha1ChecksumError" : "FixMd5ChecksumError";
            Assert((string)coreText.GetMethod("Get").Invoke(null, new object[] { key }) == hash + " checksum error. Level 2 scan your files", "核心默认校验错误发生变化：" + hash);
        }
        Thread.CurrentThread.CurrentUICulture = previous;
    }

    private static void TestArchiveErrorText()
    {
        Assembly compress = Assembly.LoadFrom(Path.Combine(_appDirectory, "Compress.dll"));
        Type resultType = compress.GetType("Compress.ZipReturn", true);
        MethodInfo original = compress.GetType("Compress.CompressUtils", true).GetMethod("ZipErrorMessageText");
        Type coreText = _core.GetType("RomVaultCore.CoreText", true);
        MethodInfo translated = coreText.GetMethod("ArchiveError");
        foreach (string language in new[] { "en", "fr-FR", "zh-Hans" })
        {
            coreText.GetProperty("UICulture").SetValue(null, CultureInfo.GetCultureInfo(language));
            foreach (object code in Enum.GetValues(resultType))
            {
                string actual = (string)translated.Invoke(null, new[] { code });
                string english = (string)original.Invoke(null, new[] { code });
                if (language != "zh-Hans" || code.ToString() == "ZipGood")
                    Assert(actual == english, language + " 压缩错误改变了默认内容：" + code);
                else
                    Assert(!string.IsNullOrWhiteSpace(actual), "缺少压缩错误译文：" + code);
            }
        }
        coreText.GetProperty("UICulture").SetValue(null, CultureInfo.GetCultureInfo("en"));
    }

    private static void TestScanAndDatErrors()
    {
        Type coreText = _core.GetType("RomVaultCore.CoreText", true);
        PropertyInfo uiCulture = coreText.GetProperty("UICulture");
        object oldCulture = uiCulture.GetValue(null);
        FieldInfo currentSettings = _settingsType.GetField("rvSettings");
        object oldSettings = currentSettings.GetValue(null);
        Type report = _core.GetType("RomVaultCore.ReportError", true);
        FieldInfo external = report.GetField("SendErrorMessageExternalLink");
        object oldExternal = external.GetValue(null);
        object settings = Activator.CreateInstance(_settingsType);
        _settingsType.GetField("DoNotReportFeedback").SetValue(settings, false);
        currentSettings.SetValue(null, settings);
        // 拦截本地回调以核对诊断文本，不连接外部服务。
        external.SetValue(null, Delegate.CreateDelegate(report.GetNestedType("SendError"), typeof(Program).GetMethod(nameof(RecordDiagnostic), BindingFlags.Static | BindingFlags.NonPublic)));
        try
        {
            string directory = Path.Combine(_testDirectory, "errors {0}");
            Directory.CreateDirectory(directory);
            string datPath = Path.Combine(directory, "missing DAT {1}");
            _settingsType.GetField("DatRoot").SetValue(settings, datPath);
            Type datDir = _core.GetType("RomVaultCore.Storage.Dat.DatImportDir", true);
            MethodInfo scanDats = datDir.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .Single(method => method.Name == "RecursiveDatTree" && method.GetParameters()[0].IsOut);
            Assembly scanner = Assembly.LoadFrom(Path.Combine(_appDirectory, "FileScanner.dll"));
            Type scannedType = scanner.GetType("FileScanner.ScannedFile", true);
            Type fileType = scannedType.GetConstructors()[0].GetParameters()[0].ParameterType;
            Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
            Type levelType = _core.GetType("RomVaultCore.EScanLevel", true);
            MethodInfo scanFile = _core.GetType("RomVaultCore.Scanner.Populate", true).GetMethod("FromAFile");
            MethodInfo internalFailure = _core.GetType("RomVaultCore.Scanner.FileScanning", true).GetMethod("NewFileFound", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (string language in new[] { "en", "zh-Hans", "fr-FR" })
            {
                bool chinese = language == "zh-Hans";
                uiCulture.SetValue(null, CultureInfo.GetCultureInfo(language));
                WorkerErrors.Clear();
                object[] datArgs = { null, 0 };
                Assert(!(bool)scanDats.Invoke(null, datArgs) && (int)datArgs[1] == 0, language + " 不存在的 DAT 路径应停止导入");
                string expectedDat = chinese ? "路径不存在：" + datPath : "Path: " + datPath + " Not Found.";
                Assert(WorkerErrors.SequenceEqual(new[] { "RomVault: " + expectedDat }), language + " DAT 路径错误文字或路径发生变化");

                WorkerErrors.Clear();
                string name = "lost {1}.rom";
                string filename = Path.Combine(directory, name);
                object file = Activator.CreateInstance(scannedType, new[] { Enum.Parse(fileType, "File") });
                scannedType.GetField("Name").SetValue(file, name);
                object worker = Activator.CreateInstance(workerType, new object[] { null });
                object[] fileArgs = { file, directory, Enum.Parse(levelType, "Level2"), worker, false };
                scanFile.Invoke(null, fileArgs);
                string expectedFile = chinese ? "扫描文件时出错：" + filename + "。错误代码：ErrorFileNotFound。扫描已中止。"
                    : "File: " + filename + " Error: ErrorFileNotFound. Scan Aborted.";
                Assert((bool)fileArgs[4] && scannedType.GetField("GotStatus").GetValue(file).ToString() == "FileLocked", language + " 缺失文件扫描状态发生变化");
                Assert(WorkerErrors.SequenceEqual(new[] { "RomVault: " + expectedFile }), language + " 文件扫描错误文字或错误代码发生变化");

                WorkerErrors.Clear();
                SentDiagnostics.Clear();
                Assert(!(bool)internalFailure.Invoke(null, new object[] { null, null, 0, 0 }), language + " 扫描内部错误应停止当前处理");
                string expectedInternal = chinese ? "文件扫描程序出现内部错误。" : "Error in File Scanning Code.";
                Assert(WorkerErrors.SequenceEqual(new[] { "RomVault: " + expectedInternal }), language + " 扫描内部错误未显示正确语言");
                Assert(SentDiagnostics.SequenceEqual(new[] { "Error in File Scanning Code." }), language + " 本地捕获的原始诊断信息发生变化");
            }
            Console.WriteLine("DAT 路径和扫描错误：中英文、回退及本地诊断文本通过");
        }
        finally
        {
            external.SetValue(null, oldExternal);
            currentSettings.SetValue(null, oldSettings);
            uiCulture.SetValue(null, oldCulture);
            WorkerErrors.Clear();
            SentDiagnostics.Clear();
        }
    }

    private static void TestDatVaultKeyValidation()
    {
        string directory = Path.Combine(_testDirectory, "datvault-key-validation");
        Directory.CreateDirectory(directory);
        string previousDirectory = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(directory);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        FieldInfo currentSettings = _settingsType.GetField("rvSettings");
        object previousSettings = currentSettings.GetValue(null);
        CultureInfo previousCulture = Thread.CurrentThread.CurrentUICulture;
        currentSettings.SetValue(null, settings);
        try
        {
            foreach (string language in new[] { "zh-Hans", "en", "fr-FR" })
            {
                Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                Type formType = _app.GetType("ROMVault.FrmSettings", true);
                bool chinese = language == "zh-Hans";
                const string key = "not-a-real-datvault-key";
                string unavailable = chinese ? "当前构建未包含 DatVault 在线验证模块，无法验证密钥。请使用官方发行版验证。" :
                    "This build does not include the DatVault online validation module. Use the official release to validate the key.";
                using (Form form = (Form)Activator.CreateInstance(formType))
                {
                    string displayed = CaptureDatVaultDialog(formType, form, language, key);
                    Assert(displayed.Contains(unavailable) && !displayed.Contains(chinese ? "密钥有效" : "Valid Key"),
                        language + " 未验证的密钥没有显示验证不可用：" + displayed);
                }

                ConstructorInfo constructor = formType.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Func<string, bool>) }, null);
                foreach (bool valid in new[] { true, false })
                {
                    int calls = 0;
                    string receivedKey = null;
                    Func<string, bool> verifier = value => { calls++; receivedKey = value; return valid; };
                    using Form form = (Form)constructor.Invoke(new object[] { verifier });
                    string missing = CaptureDatVaultDialog(formType, form, language, "  ");
                    Assert(missing.Contains(chinese ? "请输入 DATVault 密钥。" : "Please enter a DATVault key.") && calls == 0,
                        language + " 空密钥未提示输入或错误调用了验证器");
                    string displayed = CaptureDatVaultDialog(formType, form, language, key);
                    string expected = chinese ? (valid ? "密钥有效" : "密钥无效") : (valid ? "Valid Key" : "Invalid Key");
                    Assert(displayed.Contains(expected) && calls == 1 && receivedKey == key,
                        language + " 模拟验证结果或传入密钥错误：" + displayed);
                }
            }
            Console.WriteLine("DATVault：公开版不可用提示、空密钥及模拟验证结果的三语显示通过");
        }
        finally
        {
            currentSettings.SetValue(null, previousSettings);
            Thread.CurrentThread.CurrentUICulture = previousCulture;
            Directory.SetCurrentDirectory(previousDirectory);
        }
    }

    private static string CaptureDatVaultDialog(Type formType, Form form, string language, string key)
    {
        Find<TextBox>(form, "txtDATVaultKey").Text = key;
        string title = language == "zh-Hans" ? "验证 DATVault 密钥" : "DATVault Key Validation";
        string displayed = null;
        uint ownPid = (uint)Process.GetCurrentProcess().Id;
        Thread watcher = new Thread(() =>
        {
            Stopwatch timeout = Stopwatch.StartNew();
            while (displayed == null && timeout.Elapsed < TimeSpan.FromSeconds(10))
            {
                EnumWindows((window, _) =>
                {
                    GetWindowThreadProcessId(window, out uint pid);
                    if (pid != ownPid || WindowText(window) != title)
                        return true;
                    List<string> labels = new List<string>();
                    EnumChildWindows(window, (child, _) => { labels.Add(WindowText(child)); return true; }, IntPtr.Zero);
                    displayed = string.Join("\n", labels);
                    PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    return false;
                }, IntPtr.Zero);
                Thread.Sleep(25);
            }
        }) { IsBackground = true };
        watcher.Start();
        formType.GetMethod("btnValidate_Click", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(form, new object[] { form, EventArgs.Empty });
        Assert(watcher.Join(11000) && displayed != null, language + " 未捕获 DATVault 验证对话框");
        return displayed;
    }

    private static void TestFixErrorTexts()
    {
        string directory = Path.Combine(_testDirectory, "fix-errors");
        Directory.CreateDirectory(directory);
        Directory.SetCurrentDirectory(directory);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        FieldInfo currentSettings = _settingsType.GetField("rvSettings");
        object oldSettings = currentSettings.GetValue(null);
        currentSettings.SetValue(null, settings);
        Type report = _core.GetType("RomVaultCore.ReportError", true);
        FieldInfo external = report.GetField("SendErrorMessageExternalLink");
        object oldExternal = external.GetValue(null);
        external.SetValue(null, Delegate.CreateDelegate(report.GetNestedType("SendError"), typeof(Program).GetMethod(nameof(RecordDiagnostic), BindingFlags.Static | BindingFlags.NonPublic)));
        Type coreText = _core.GetType("RomVaultCore.CoreText", true);
        PropertyInfo uiCulture = coreText.GetProperty("UICulture");
        object oldCulture = uiCulture.GetValue(null);
        try
        {
            _core.GetType("RomVaultCore.RepairStatus", true).GetMethod("InitStatusCheck").Invoke(null, null);
            Type rvFile = _core.GetType("RomVaultCore.RvDB.RvFile", true);
            Type fileType = rvFile.GetConstructors()[0].GetParameters()[0].ParameterType;
            object parent = Activator.CreateInstance(rvFile, new[] { Enum.Parse(fileType, "Dir") });
            object file = Activator.CreateInstance(rvFile, new[] { Enum.Parse(fileType, "File") });
            rvFile.GetField("Name").SetValue(parent, "RomVault");
            rvFile.GetField("Name").SetValue(file, "待修复 {1}.rom");
            rvFile.GetField("Parent").SetValue(file, parent);
            string path = (string)rvFile.GetProperty("FullName").GetValue(file);
            string statuses = rvFile.GetProperty("RepStatus").GetValue(file) + " : " + rvFile.GetProperty("DatStatus").GetValue(file) + " : " + rvFile.GetProperty("GotStatus").GetValue(file);
            MethodInfo precheck = _core.GetType("RomVaultCore.FixFile.FixAFile", true).GetMethod("FixFilePreCheckFixFile", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo statusError = _core.GetType("RomVaultCore.FixFile.Utils.FixFileUtils", true).GetMethod("ReportFixStatus", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (string language in new[] { "en", "zh-Hans", "fr-FR" })
            {
                bool chinese = language == "zh-Hans";
                uiCulture.SetValue(null, CultureInfo.GetCultureInfo(language));
                WorkerErrors.Clear();
                object[] args = { file, null };
                Assert(precheck.Invoke(null, args).ToString() == "LogicError", language + " 待修复文件缺失应返回逻辑错误");
                string expectedFile = chinese ? "查找待修复文件时发生逻辑错误：" + path : "Logic error trying to find the file we are fixing " + path;
                Assert(WorkerErrors.SequenceEqual(new[] { "RomVault: " + expectedFile }), language + " 待修复文件错误或路径不正确");

                WorkerErrors.Clear();
                SentDiagnostics.Clear();
                statusError.Invoke(null, new[] { file });
                string expectedStatus = chinese ? "修复 ROM 时状态错误：" + statuses : "Error in Fix Rom Status " + statuses;
                Assert(WorkerErrors.SequenceEqual(new[] { "RomVault: " + expectedStatus }), language + " 修复状态提示不正确");
                Assert(SentDiagnostics.SequenceEqual(new[] { "Error in Fix Rom Status " + statuses }), language + " 修复诊断原文发生变化");
            }
            Console.WriteLine("修复错误：中英文、回退、路径与原始状态诊断通过");
        }
        finally
        {
            external.SetValue(null, oldExternal);
            currentSettings.SetValue(null, oldSettings);
            uiCulture.SetValue(null, oldCulture);
            WorkerErrors.Clear();
            SentDiagnostics.Clear();
        }
    }

    private static string TestLanguage(string language, string expectedTitle, string expectedFirstOption, string expectedButton)
    {
        string workingDirectory = Path.Combine(_testDirectory, language);
        Directory.CreateDirectory(workingDirectory);
        Directory.SetCurrentDirectory(workingDirectory);
        CopyFixture(workingDirectory);
        CultureInfo oldCulture = Thread.CurrentThread.CurrentCulture;
        CultureInfo ui = CultureInfo.GetCultureInfo(language);
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        Thread.CurrentThread.CurrentUICulture = ui;
        Type coreText = _core.GetType("RomVaultCore.CoreText", true);
        coreText.GetProperty("UICulture").SetValue(null, ui);
        string samplePath = @"D:\样本\game {1}.zip";
        string formatted = (string)coreText.GetMethod("Format").Invoke(null, new object[] { "ScanDirectory", new object[] { samplePath } });
        string prefix = language == "zh-Hans" ? "正在扫描目录：" : "Scanning Dir : ";
        Assert(formatted == prefix + samplePath, language + " 进度中的路径发生变化");
        foreach ((string key, string englishPrefix) in new[] {
            ("FixAttributeBeforeCaseRename", "Error Setting File Attributes to Normal. Before Case correction Rename. "),
            ("FixCaseRenameError", "Error Renaming file to correct case. "),
            ("FixAttributeBeforeDelete", "Error Setting File Attributes to Normal. Before Delete. "),
            ("FixDeleteError", "Error Deleting File. "),
            ("FixAttributeBeforeRename", "Error Setting File Attributes to Normal. Before Rename. "),
            ("FixMoveTmpError", "Error Movingfile to .tmp location. "),
            ("FixAttributeOriginal", "Error Setting File Attributes to Normal. Deleting Original Fix File. Code "),
            ("FixAttributeBeforeCorrupt", "Error Setting File Attributes to Normal. Before Moving To Corrupt. Code ") })
        {
            string message = (string)coreText.GetMethod("Format").Invoke(null, new object[] { key, new object[] { samplePath } });
            Assert(message.EndsWith(samplePath, StringComparison.Ordinal), language + " 修复错误详情被改变：" + key);
            if (language != "zh-Hans") Assert(message == englishPrefix + samplePath, language + " 修复错误的英文输出被改变：" + key);
        }

        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object[] defaultsArgs = { null };
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, defaultsArgs);
        Assert(string.IsNullOrEmpty((string)defaultsArgs[0]), "默认配置产生意外错误");
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _core.GetType("RomVaultCore.RepairStatus", true).GetMethod("InitStatusCheck").Invoke(null, null);
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { null });

        Type datUpdate = _core.GetType("RomVaultCore.ReadDat.DatUpdate", true);
        RunWorker(datUpdate.GetMethod("UpdateDat"));
        string datCompleted = language == "zh-Hans" ? "DAT 更新完成" : "Dat Update Complete";
        Assert(ProgressMessages.Contains(datCompleted), language + " DAT 更新未正常完成：" + string.Join(", ", ProgressMessages));
        Assert(Counts() == "0|3|0", language + " DAT 导入计数错误：" + Counts());
        TestDatConflicts(language, workingDirectory, datUpdate.GetMethod("UpdateDat"));

        Type scanType = _core.GetType("RomVaultCore.Scanner.FileScanning", true);
        scanType.GetField("EScanLevel").SetValue(null, Enum.Parse(_core.GetType("RomVaultCore.EScanLevel", true), "Level2"));
        Delegate scan = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true), scanType.GetMethod("ScanFiles"));
        RunWorker(scanType.GetMethod("ScanFiles"));
        string completed = language == "zh-Hans" ? "文件扫描完成" : "File Scan Complete";
        Assert(ProgressMessages.Contains(completed), language + " 扫描完成提示错误");
        Assert(Counts() == "1|2|1", language + " 扫描计数错误：" + Counts());
        string scanned = TreeSnapshot();
        Assert(scanned.Contains("/present.zip/present.bin|InDatCollect|Got|Correct|35|1D848144"), language + " 完整文件状态错误");
        Assert(scanned.Contains("/missing.zip/missing.bin|InDatCollect|NotGot|Missing|39|250562E1"), language + " 缺失文件状态错误");
        Assert(scanned.Contains("/damaged.zip/damaged.bin|InDatCollect|NotGot|Missing|36|82FB83B7"), language + " 损坏文件的预期状态错误");
        Assert(scanned.Contains("/damaged.zip/damaged.bin|NotInDat|Got|Unknown|36|FA0545A1"), language + " 损坏文件的实际状态错误");
        Assert(scanned.Contains("/ToSort/alternate-name.bin|InToSort|Got|InToSort|39|250562E1"), language + " 待整理文件状态错误");
        AssertDatHashes();
        TestDatExport(language, workingDirectory);
        string presentPath = Path.Combine(workingDirectory, "RomRoot", "Synthetic", "present.zip");
        File.Delete(presentPath);
        TestCancelScan(scanType.GetMethod("ScanFiles"), language);
        Assert(TreeSnapshot() == scanned, language + " 立即取消扫描后不应更新已删除文件的状态");
        RunWorker(scanType.GetMethod("ScanFiles"));
        Assert(Counts() == "0|3|1", language + " 删除文件后扫描计数错误：" + Counts());
        File.Copy(Path.Combine(_fixtureDirectory, "RomRoot", "Synthetic", "present.zip"), presentPath);
        RunWorker(scanType.GetMethod("ScanFiles"));
        Assert(Counts() == "1|2|1" && TreeSnapshot() == scanned, language + " 恢复文件后扫描状态错误");
        object readWorker = Activator.CreateInstance(_core.GetType("RomVaultCore.ThreadWorker", true), new object[] { scan });
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { readWorker });
        Assert(TreeSnapshot() == scanned, language + " 重新读取缓存后文件状态或哈希发生变化");
        TestDatUpdate(language, workingDirectory, datUpdate.GetMethod("UpdateDat"));
        Assert(TreeSnapshot() == scanned, language + " DAT 恢复后状态发生变化");
        Type findFix = _core.GetType("RomVaultCore.FindFix.FindFixes", true);
        TestCancelFind(findFix.GetMethod("ScanFiles"), language);
        Assert(TreeSnapshot() == scanned, language + " 取消查找修复后状态发生变化");
        RunWorker(findFix.GetMethod("ScanFiles"));
        string findPrefix = language == "zh-Hans" ? "完成（不同文件数：" : "Complete (Unique Files ";
        Assert(ProgressMessages.Exists(message => message.StartsWith(findPrefix, StringComparison.Ordinal)),
            language + " 查找修复未正常完成：" + string.Join(", ", ProgressMessages));
        string found = TreeSnapshot();
        Assert(found.Contains("/missing.zip/missing.bin|InDatCollect|NotGot|CanBeFixed|39|250562E1"), language + " 没有找到缺失文件的修复来源");
        Assert(found.Contains("/ToSort/alternate-name.bin|InToSort|Got|NeededForFix|39|250562E1"), language + " 修复来源状态错误");
        Assert(found.Contains("/damaged.zip/damaged.bin|InDatCollect|NotGot|Missing|36|82FB83B7"), language + " 无来源的损坏文件被误判为可修复");
        string snapshot = scanned + "\n查找修复后：\n" + found;
        if (_referenceSnapshot == null)
        {
            _referenceSnapshot = snapshot;
        }
        else
            Assert(snapshot == _referenceSnapshot, language + " 样本扫描或修复候选状态与英文不一致");
        TestAuxiliaryForms(language, settings);
        TestSam(language, null);
        string repaired = TestRepair(language, workingDirectory, settings);
        if (_referenceRepairedSnapshot == null)
            _referenceRepairedSnapshot = repaired;
        else
            Assert(repaired == _referenceRepairedSnapshot, language + " 修复后的文件状态与英文不一致");

        using (Form parent = new Form())
        {
            Type progressType = _app.GetType("ROMVault.FrmProgressWindow", true);
            string title = language == "zh-Hans" ? "正在扫描目录" : "Scanning Dirs";
            using (Form progress = (Form)Activator.CreateInstance(progressType, new object[] { parent, title, scan, null }))
            {
                Button cancel = Find<Button>(progress, "cancelButton");
                Assert(cancel.Text == (language == "zh-Hans" ? "取消" : "Cancel"), language + " 取消按钮错误");
                MethodInfo showProgress = progressType.GetMethod("BgwProgressChanged", BindingFlags.Instance | BindingFlags.NonPublic);
                Type textType = _core.GetType("RomVaultCore.bgwText", true);
                object completeMessage = Activator.CreateInstance(textType, new object[] { completed });
                showProgress.Invoke(progress, new[] { completeMessage });
                Assert(Find<Label>(progress, "label").Text == completed, language + " 正常扫描完成提示错误");
                progressType.GetField("Cancelled").SetValue(progress, true);
                showProgress.Invoke(progress, new[] { completeMessage });
                Assert(Find<Label>(progress, "label").Text == (language == "zh-Hans" ? "已取消" : "Cancelled"), language + " 扫描取消后界面提示错误");
                object pathMessage = Activator.CreateInstance(textType, new object[] { samplePath });
                showProgress.Invoke(progress, new[] { pathMessage });
                Assert(Find<Label>(progress, "label").Text == samplePath, language + " 取消后普通进度被改变");
                progressType.GetMethod("UpdateStatusText", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(progress, null);
                Assert(progress.Text == (language == "zh-Hans" ? title + " - 已完成 0%" : title + " - 0% complete"), language + " 进度标题错误");
                progressType.GetMethod("HideCancelButton").Invoke(progress, null);
                Assert(cancel.Text == (language == "zh-Hans" ? "关闭" : "Close") && !cancel.Enabled, language + " 关闭按钮错误");
            }
        }

        Type sideType = _app.GetType("ROMVault.UIElements.UISideButtons", true);
        using (Control side = (Control)Activator.CreateInstance(sideType))
        {
            Button button = Find<Button>(side, "btnUpdateDats");
            Assert(button.AccessibleName == expectedButton, language + " 侧边按钮文字错误");
            Assert(button.BackgroundImage is Bitmap, language + " 侧边按钮缺少图像");
            sideType.GetMethod("Disable").Invoke(side, null);
            Assert(!button.Enabled && button.BackgroundImage is Bitmap, language + " 按钮禁用状态错误");
            ((Bitmap)button.BackgroundImage).GetPixel(0, 0);
            sideType.GetMethod("Enable").Invoke(side, null);
            Assert(button.Enabled && button.BackgroundImage is Bitmap, language + " 按钮恢复状态错误");
            ((Bitmap)button.BackgroundImage).GetPixel(0, 0);
        }

        Type formType = _app.GetType("ROMVault.FrmDirectorySettings", true);
        using (Form form = (Form)Activator.CreateInstance(formType))
        {
            formType.GetMethod("SetLocation").Invoke(form, new object[] { "RomVault" });
            Assert(form.Text == expectedTitle, language + " 规则窗口标题错误");
            ComboBox archive = Find<ComboBox>(form, "cboFileType");
            Assert((string)archive.Items[0] == expectedFirstOption, language + " 选项文字错误");
            archive.SelectedIndex = 2;
            Find<ComboBox>(form, "cboCompression").SelectedIndex = 3;
            Find<ComboBox>(form, "cboMergeType").SelectedIndex = 2;
            Find<ComboBox>(form, "cboFilterType").SelectedIndex = 1;
            Find<ComboBox>(form, "cboHeaderType").SelectedIndex = 2;
            formType.GetMethod("BtnApplyClick", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(form, new object[] { form, EventArgs.Empty });
        }

        Assert(Thread.CurrentThread.CurrentCulture.Equals(oldCulture), language + " 意外改变了数据格式文化");
        Assert(File.Exists(Path.Combine("config", "RomVault3cfg.xml")), language + " 未写入隔离配置");
        object reloaded = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        IList rules = (IList)_settingsType.GetField("DatRules").GetValue(reloaded);
        object rule = rules[0];
        string result = string.Join("|", ReadField(rule, "Compression"), ReadField(rule, "CompressionSub"),
            ReadField(rule, "Merge"), ReadField(rule, "Filter"), ReadField(rule, "HeaderType"));
        Assert(result == "SevenZip|SevenZipNZSTD|Merge|RomsOnly|Headerless", language + " 规则值错误：" + result);
        Console.WriteLine(language + "：" + result);
        return result;
    }

    private static string ReadField(object value, string field)
    {
        return value.GetType().GetField(field).GetValue(value).ToString();
    }

    private static void TestSam(string language, string source)
    {
        CultureInfo ui = CultureInfo.GetCultureInfo(language);
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        Thread.CurrentThread.CurrentUICulture = ui;
        bool chinese = language == "zh-Hans";
        string directory = Path.Combine(_testDirectory, "SAM-" + language + (source == null ? "" : "-real"));
        Directory.CreateDirectory(directory);
        string zipPath = Path.Combine(directory, "sample.zip");
        if (source != null)
            File.Copy(source, zipPath);
        else
        {
            // 刻意乱序，以便真实触发重新整理，文件均由测试生成。
            using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            foreach (string name in new[] { "z.bin", "a.bin" })
            {
                using StreamWriter writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("SAM localization " + name);
            }
        }
        byte[] originalBytes = SHA256.HashData(File.ReadAllBytes(zipPath));
        string originalContents = ZipContents(zipPath);
        if (source != null)
            Assert(originalContents.Split('\n').Length == 19, "SAM 真实样本并非 19 个文件");

        Assembly sam = Assembly.LoadFrom(Path.Combine(_appDirectory, "TrrntZipUICore.dll"));
        Assembly zipAssembly = Assembly.LoadFrom(Path.Combine(_appDirectory, "TrrntZip.dll"));
        Type settingsType = zipAssembly.GetType("TrrntZipUICore.TzipSettings", true);
        settingsType.GetField("outDir").SetValue(null, directory);
        object settings = Activator.CreateInstance(settingsType);
        settingsType.GetField("ProcCount").SetValue(settings, 1);
        settingsType.GetMethod("WriteConfig").Invoke(null, new[] { settings });
        Type formType = sam.GetType("TrrntZipUICore.FrmTrrntzip", true);
        Type statusType = zipAssembly.GetType("TrrntZip.TrrntZipStatus", true);
        Type structureType = Assembly.LoadFrom(Path.Combine(_appDirectory, "Compress.dll")).GetType("Compress.StructuredZip.ZipStructure", true);
        object structure = Enum.Parse(structureType, "ZipTrrnt");
        MethodInfo format = formType.GetMethod("FormatStatus", BindingFlags.Static | BindingFlags.NonPublic);
        foreach ((int status, string english, string translated) in new[] {
            (1, "Valid TrrntZip", "有效 TrrntZip"), (2, "Re Struc TrrntZip", "已重新整理 TrrntZip"),
            (4096, "Needs Repair TrrntZip", "需要修复 TrrntZip"), (4098, "Repaired TrrntZip", "已修复 TrrntZip"),
            (4, "CorruptZip", "压缩包损坏"), (36, "CorruptZip, Unsorted", "压缩包损坏, 未排序"),
            (256, "Cancel", "已取消"), (8192, "DryRun", "试运行"), (16384, "16384", "16384") })
        {
            string actual = (string)format.Invoke(null, new[] { Enum.ToObject(statusType, status), structure });
            Assert(actual == (chinese ? translated : english), language + " SAM 状态错误：" + actual);
        }
        MethodInfo formatError = formType.GetMethod("FormatErrorMessage", BindingFlags.Static | BindingFlags.NonPublic);
        string errorDetails = @"C:\中文\源 {1}.tmp to D:\目标 {0}.zip" + "\n异常详情 {2}";
        foreach ((string english, string translated) in new[] {
            ("Error In TorrentZipRebuid\nError Closing Temp zipfile With CRC match error ", "整理压缩包时 CRC 校验失败\n无法关闭临时归档："),
            ("Error In TorrentZipRebuid\nError Closing Source zipfile With CRC match error ", "整理压缩包时 CRC 校验失败\n无法关闭源归档："),
            ("Error In TorrentZipRebuid\nError Deleting temp zipfile ", "整理压缩包时出错\n无法删除临时归档："),
            ("Error In TorrentZipRebuid\nError Closing Temp zipfile ", "整理压缩包时出错\n无法关闭临时归档："),
            ("Error In TorrentZipRebuid\nError Closing Source zipfile ", "整理压缩包时出错\n无法关闭源归档："),
            ("Error In TorrentZipRebuid\nError Renameing temp file ", "整理压缩包时出错\n无法移动临时文件，源和目标："),
            ("Error In TorrentZipRebuid\nError Deleting Source zipfile ", "整理压缩包时出错\n无法删除源归档："),
            ("Error In TorrentZipRebuid - ", "整理压缩包时出错："),
            ("Error In TorrentZipMake\n Error Closing Temp zipfile ", "创建归档时出错\n无法关闭临时归档："),
            ("Error In TorrentZipMake\n Error Renameing temp file ", "创建归档时出错\n无法移动临时文件，源和目标："),
            ("Error In TorrentZipMake\n Error Deleting Source Directory ", "创建归档时出错\n无法删除源目录："),
            ("Error in TorrentZipMake - ", "创建归档时出错：") })
        {
            string actual = (string)formatError.Invoke(null, new object[] { english + errorDetails });
            Assert(actual == (chinese ? translated : english) + errorDetails, language + " SAM 错误详情或路径发生变化：" + actual);
        }
        Assert((string)formatError.Invoke(null, new object[] { "unknown {1} 错误" }) == "unknown {1} 错误", language + " SAM 未知错误应保留原文");
        Assert(formatError.Invoke(null, new object[] { null }) == null, language + " SAM 空错误应保持为空");
        using (Form errorLog = (Form)Activator.CreateInstance(sam.GetType("TrrntZipUICore.frmErrorLog", true)))
            Assert(errorLog.Text == (chinese ? "错误日志" : "ErrorLog"), language + " SAM 错误日志标题错误");

        Form form = (Form)Activator.CreateInstance(formType);
        try
        {
            form.Show();
            Application.DoEvents();
            string sampleError = "Error In TorrentZipRebuid\nError Renameing temp file " + errorDetails;
            formType.GetMethod("ErrorCallBack", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { 0, sampleError });
            Form errorWindow = (Form)formType.GetField("frmErrorLog", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            string expectedError = chinese ? "整理压缩包时出错\n无法移动临时文件，源和目标：" + errorDetails : sampleError;
            Assert(Find<TextBox>(errorWindow, "txtLog").Text.Replace("\r\n", "\n").Contains(expectedError), language + " SAM 错误日志未显示预期内容");
            Assert(Find<Label>(form, "label2").Text == (chinese ? "输入：" : "Input:"), language + " SAM 输入标签错误");
            Assert(Find<Label>(form, "label3").Text == (chinese ? "输出：" : "Output:"), language + " SAM 输出标签错误");
            Assert(Find<Label>(form, "label1").Text == (chinese ? "← 拖入文件或文件夹" : "<-- drop Files/Dirs here"), language + " SAM 拖放提示错误");
            ComboBox input = Find<ComboBox>(form, "cboInType");
            ComboBox output = Find<ComboBox>(form, "cboOutType");
            CheckBox dryRun = Find<CheckBox>(form, "chkDryRun");
            DataGridView grid = Find<DataGridView>(form, "dataGrid");
            Assert(dryRun.Text == (chinese ? "试运行" : "Dry Run"), language + " SAM 试运行标签错误");
            Assert((string)input.Items[3] == (chinese ? "文件" : "Files") && (string)input.Items[5] == (chinese ? "全部" : "All"), language + " SAM 输入选项错误");
            Assert((string)output.Items[6] == (chinese ? "修复并保留原格式" : "Repair keep original"), language + " SAM 修复选项错误");
            Assert(grid.Columns[0].HeaderText == (chinese ? "文件名" : "FileName") && grid.Columns[1].HeaderText == (chinese ? "状态" : "Status"), language + " SAM 列标题错误");
            input.SelectedIndex = 4;
            output.SelectedIndex = 6;
            Assert(input.SelectedIndex == 2 && output.SelectedIndex == 6, language + " SAM 选项联动改变了原有编号");
            object saved = settingsType.GetMethod("ReadConfig").Invoke(null, null);
            Assert((int)settingsType.GetField("InZip").GetValue(saved) == 2 && (int)settingsType.GetField("OutZip").GetValue(saved) == 6, language + " SAM 持久化的选项编号错误");
            output.SelectedIndex = 0;
            input.SelectedIndex = 0;
            dryRun.Checked = true;
            string dryStatus = RunSamDrop(form, formType, zipPath);
            Assert(SHA256.HashData(File.ReadAllBytes(zipPath)).SequenceEqual(originalBytes), language + " SAM 试运行改变了文件");
            Assert(!string.IsNullOrEmpty(dryStatus), language + " SAM 试运行没有结果");
            dryRun.Checked = false;
            string actualStatus = RunSamDrop(form, formType, zipPath);
            string restructured = chinese ? "已重新整理 TrrntZip" : "Re Struc TrrntZip";
            string repaired = chinese ? "已修复 TrrntZip" : "Repaired TrrntZip";
            string valid = chinese ? "有效 TrrntZip" : "Valid TrrntZip";
            Assert(actualStatus == restructured || actualStatus == repaired || (source != null && actualStatus == valid), language + " SAM 整理状态错误：" + actualStatus);
            Assert(ZipContents(zipPath) == originalContents, language + " SAM 整理改变了压缩包的文件内容");
            if (source == null)
                Assert(!SHA256.HashData(File.ReadAllBytes(zipPath)).SequenceEqual(originalBytes), language + " SAM 未执行预期的归档整理");
            Console.WriteLine(language + "：SAM 试运行和归档整理通过" + (source == null ? "（自制 ZIP）" : "（1941.zip 的隔离副本）"));
        }
        finally
        {
            if ((bool)formType.GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form))
            {
                formType.GetMethod("btnCancel_Click", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { form, EventArgs.Empty });
                Stopwatch timeout = Stopwatch.StartNew();
                while ((bool)formType.GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form) && timeout.Elapsed < TimeSpan.FromSeconds(10))
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
            }
            bool stillWorking = (bool)formType.GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            if (stillWorking)
            {
                // 失败时避免未完成的后台队列阻止隔离测试进程退出。
                object queue = zipAssembly.GetType("TrrntZip.MainQueue", true).GetField("bccFile").GetValue(null);
                queue.GetType().GetMethod("CompleteAdding").Invoke(queue, null);
                foreach (object worker in (IEnumerable)formType.GetField("_threads", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form))
                    ((Thread)worker.GetType().GetField("thread").GetValue(worker)).IsBackground = true;
            }
            else
                form.Close();
            form.Dispose();
            // SAM 通常作为独立进程运行；同一测试进程依次创建窗口时重置已释放的队列。
            zipAssembly.GetType("TrrntZip.MainQueue", true).GetField("bccFile").SetValue(null, null);
        }
    }

    private static string RunSamDrop(Form form, Type formType, string path)
    {
        DataObject data = new DataObject();
        data.SetData(DataFormats.FileDrop, new[] { path });
        DragEventArgs args = new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy);
        formType.GetMethod("PDragDrop", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { form, args });
        DataGridView grid = Find<DataGridView>(form, "dataGrid");
        FieldInfo working = formType.GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic);
        Stopwatch timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < TimeSpan.FromSeconds(30))
        {
            Application.DoEvents();
            if (!(bool)working.GetValue(form) && grid.Rows.Count == 1 && grid.Rows[0].Cells[1].Value is string result)
                return result;
            Thread.Sleep(20);
        }
        throw new TimeoutException($"SAM 未在 30 秒内完成：{path}，工作中={working.GetValue(form)}，" +
            $"已处理={formType.GetField("FileCountProcessed", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form)}，" +
            $"总数={formType.GetField("FileCount", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form)}，行数={grid.Rows.Count}");
    }

    private static string ZipContents(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        return string.Join("\n", archive.Entries.OrderBy(entry => entry.FullName, StringComparer.Ordinal).Select(entry =>
        {
            using Stream content = entry.Open();
            return entry.FullName + "|" + entry.Length + "|" + Convert.ToHexString(SHA256.HashData(content));
        }));
    }

    private static void InjectSamCollision(int threadId, int fileId, int percent)
    {
        if (percent == 100 && !_samCollisionInjected)
        {
            File.WriteAllText(_samCollisionTarget, "collision sentinel");
            _samCollisionInjected = true;
        }
    }

    private static void TestSamFailureSafety(string archiveFixture)
    {
        string directory = Path.Combine(_testDirectory, "SAM-failure");
        Directory.CreateDirectory(directory);
        string sourceDirectory = Path.Combine(directory, "source-dir");
        Directory.CreateDirectory(sourceDirectory);
        File.WriteAllText(Path.Combine(sourceDirectory, "a.txt"), "source content");
        string sourceArchive = Path.Combine(directory, "source.7z");
        if (!string.IsNullOrEmpty(archiveFixture))
            File.Copy(Path.Combine(archiveFixture, "valid.7z"), sourceArchive);

        Assembly sam = Assembly.LoadFrom(Path.Combine(_appDirectory, "TrrntZip.dll"));
        Assembly rvio = Assembly.LoadFrom(Path.Combine(_appDirectory, "RVIO.dll"));
        Assembly compress = Assembly.LoadFrom(Path.Combine(_appDirectory, "Compress.dll"));
        TestSamCloseFailures(directory, sam, compress);
        Type workerType = sam.GetType("TrrntZip.TorrentZip", true);
        Type settingsType = sam.GetType("TrrntZip.Settings", true);
        Type structureType = compress.GetType("Compress.StructuredZip.ZipStructure", true);
        object settings = Activator.CreateInstance(settingsType);
        settingsType.GetField("VerboseLogging").SetValue(settings, false);
        settingsType.GetField("OutZip").SetValue(settings, Enum.Parse(structureType, "ZipTrrnt"));
        bool archivePreserved = true;
        if (File.Exists(sourceArchive))
        {
            byte[] original = SHA256.HashData(File.ReadAllBytes(sourceArchive));
            string result = RunSamCollision(workerType, rvio.GetType("RVIO.FileInfo", true), settings, sourceArchive, Path.Combine(directory, "source.zip"));
            archivePreserved = File.Exists(sourceArchive) && SHA256.HashData(File.ReadAllBytes(sourceArchive)).SequenceEqual(original);
            Console.WriteLine("SAM 文件输出冲突：状态=" + result + "，源归档保留=" + archivePreserved);
        }
        string directoryResult = RunSamCollision(workerType, rvio.GetType("RVIO.DirectoryInfo", true), settings, sourceDirectory, Path.Combine(directory, "source-dir.zip"));
        bool directoryPreserved = File.Exists(Path.Combine(sourceDirectory, "a.txt")) && File.ReadAllText(Path.Combine(sourceDirectory, "a.txt")) == "source content";
        Console.WriteLine("SAM 目录输出冲突：状态=" + directoryResult + "，源目录保留=" + directoryPreserved);
        Assert(archivePreserved && directoryPreserved, "SAM 输出冲突时没有保全源数据");

        string successDirectory = Path.Combine(directory, "success-dir");
        Directory.CreateDirectory(successDirectory);
        File.WriteAllText(Path.Combine(successDirectory, "a.txt"), "directory content");
        object made = RunSamWorker(workerType, rvio.GetType("RVIO.DirectoryInfo", true), settings, successDirectory, null);
        string madeZip = successDirectory + ".zip";
        Assert((Convert.ToInt32(made) & 2) != 0 && !Directory.Exists(successDirectory) && File.Exists(madeZip), "SAM 目录正常归档失败：" + made);
        using (ZipArchive archive = ZipFile.OpenRead(madeZip))
        using (StreamReader reader = new StreamReader(archive.GetEntry("a.txt").Open()))
            Assert(reader.ReadToEnd() == "directory content", "SAM 目录归档内容错误");

        string lockedDirectory = Path.Combine(directory, "locked-dir");
        Directory.CreateDirectory(lockedDirectory);
        _samLockTarget = Path.Combine(lockedDirectory, "a.txt");
        File.WriteAllText(_samLockTarget, "locked directory content");
        _samLockHandle = null;
        try
        {
            object blockedDelete = RunSamWorker(workerType, rvio.GetType("RVIO.DirectoryInfo", true), settings, lockedDirectory, nameof(InjectSamLock));
            Assert(_samLockHandle != null && (Convert.ToInt32(blockedDelete) & 2048) != 0, "SAM 未能模拟源目录删除失败：" + blockedDelete);
        }
        finally
        {
            _samLockHandle?.Dispose();
            _samLockHandle = null;
        }
        using (ZipArchive archive = ZipFile.OpenRead(lockedDirectory + ".zip"))
        using (StreamReader reader = new StreamReader(archive.GetEntry("a.txt").Open()))
            Assert(reader.ReadToEnd() == "locked directory content", "SAM 删除源目录失败时未保留完整输出");

        if (!string.IsNullOrEmpty(archiveFixture))
        {
            string zip = Path.Combine(directory, "roundtrip.zip");
            string sevenZip = Path.Combine(directory, "roundtrip.7z");
            File.Copy(Path.Combine(archiveFixture, "valid.zip"), zip);
            string contents = ZipContents(zip);
            settingsType.GetField("OutZip").SetValue(settings, Enum.Parse(structureType, "SevenZipNLZMA"));
            object toSevenZip = RunSamWorker(workerType, rvio.GetType("RVIO.FileInfo", true), settings, zip, null);
            Assert((Convert.ToInt32(toSevenZip) & 2) != 0 && !File.Exists(zip) && File.Exists(sevenZip), "SAM ZIP 转 7Z 失败：" + toSevenZip);
            settingsType.GetField("OutZip").SetValue(settings, Enum.Parse(structureType, "ZipTrrnt"));
            object toZip = RunSamWorker(workerType, rvio.GetType("RVIO.FileInfo", true), settings, sevenZip, null);
            Assert((Convert.ToInt32(toZip) & 2) != 0 && !File.Exists(sevenZip) && File.Exists(zip), "SAM 7Z 转 ZIP 失败：" + toZip);
            Assert(ZipContents(zip) == contents, "SAM 格式往返改变了成员内容");

            string lockedZip = Path.Combine(directory, "locked.zip");
            File.Copy(Path.Combine(archiveFixture, "valid.zip"), lockedZip);
            byte[] original = SHA256.HashData(File.ReadAllBytes(lockedZip));
            _samLockTarget = lockedZip;
            _samLockHandle = null;
            object locked;
            try
            {
                locked = RunSamWorker(workerType, rvio.GetType("RVIO.FileInfo", true), settings, lockedZip, nameof(InjectSamLock));
                Assert(_samLockHandle != null && (Convert.ToInt32(locked) & 2048) != 0, "SAM 未能模拟原路径替换失败：" + locked);
            }
            finally
            {
                _samLockHandle?.Dispose();
                _samLockHandle = null;
            }
            Assert(File.Exists(lockedZip) && SHA256.HashData(File.ReadAllBytes(lockedZip)).SequenceEqual(original), "SAM 替换失败时改变了源归档");

            string lockedSource = Path.Combine(directory, "locked-source.7z");
            string completedOutput = Path.Combine(directory, "locked-source.zip");
            File.Copy(Path.Combine(archiveFixture, "valid.7z"), lockedSource);
            byte[] sourceBytes = SHA256.HashData(File.ReadAllBytes(lockedSource));
            _samLockTarget = lockedSource;
            try
            {
                object blockedDelete = RunSamWorker(workerType, rvio.GetType("RVIO.FileInfo", true), settings, lockedSource, nameof(InjectSamLock));
                Assert(_samLockHandle != null && (Convert.ToInt32(blockedDelete) & 2048) != 0, "SAM 未能模拟源归档删除失败：" + blockedDelete);
            }
            finally
            {
                _samLockHandle?.Dispose();
                _samLockHandle = null;
            }
            Assert(File.Exists(lockedSource) && SHA256.HashData(File.ReadAllBytes(lockedSource)).SequenceEqual(sourceBytes), "SAM 删除失败时改变了源归档");
            Assert(File.Exists(completedOutput) && ZipContents(completedOutput) == ZipContents(Path.Combine(archiveFixture, "valid.zip")), "SAM 删除源归档失败时未保留完整输出");
            Console.WriteLine("SAM 格式往返、替换或删除失败后的源归档和完整输出保全通过");
        }
    }

    private static void TestSamCloseFailures(string directory, Assembly sam, Assembly compress)
    {
        Type archiveInterface = compress.GetType("Compress.ICompress", true);
        MethodInfo rebuild = sam.GetType("TrrntZip.TorrentZipRebuild", true).GetMethod("CompleteRebuild", BindingFlags.Static | BindingFlags.NonPublic);
        for (int failure = 0; failure < 2; failure++)
        {
            string source = Path.Combine(directory, "close-source-" + failure + ".zip");
            string temporary = Path.Combine(directory, "close-temp-" + failure);
            string destination = Path.Combine(directory, "close-output-" + failure + ".zip");
            File.WriteAllText(source, "original");
            File.WriteAllText(temporary, "temporary");
            SamCloseProxy output = (SamCloseProxy)DispatchProxy.Create(archiveInterface, typeof(SamCloseProxy));
            SamCloseProxy input = (SamCloseProxy)DispatchProxy.Create(archiveInterface, typeof(SamCloseProxy));
            output.FailClose = failure == 0;
            input.FailClose = failure == 1;
            object status = rebuild.Invoke(null, new object[] { output, input, temporary, source, destination, false, null, 0 });
            Assert((Convert.ToInt32(status) & 2048) != 0 && output.CloseCalls == 1 && input.CloseCalls == 1, "SAM 归档关闭失败没有正确报告");
            Assert(output.CleanupCalls == (failure == 0 ? 1 : 0) && input.CleanupCalls == (failure == 1 ? 1 : 0), "SAM 归档关闭失败后未尝试释放资源");
            Assert(File.ReadAllText(source) == "original" && File.ReadAllText(temporary) == "temporary" && !File.Exists(destination), "SAM 归档关闭失败时移动或删除了源文件");
        }

        string sourceDir = Path.Combine(directory, "close-directory");
        Directory.CreateDirectory(sourceDir);
        File.WriteAllText(Path.Combine(sourceDir, "a.txt"), "original");
        string temporaryDirArchive = Path.Combine(directory, "close-directory-temp");
        string destinationDirArchive = Path.Combine(directory, "close-directory.zip");
        File.WriteAllText(temporaryDirArchive, "temporary");
        SamCloseProxy failingOutput = (SamCloseProxy)DispatchProxy.Create(archiveInterface, typeof(SamCloseProxy));
        failingOutput.FailClose = true;
        MethodInfo make = sam.GetType("TrrntZip.TorrentZipMake", true).GetMethod("CompleteMake", BindingFlags.Static | BindingFlags.NonPublic);
        object made = make.Invoke(null, new object[] { failingOutput, temporaryDirArchive, sourceDir, destinationDirArchive, null, 0 });
        Assert((Convert.ToInt32(made) & 2048) != 0 && failingOutput.CloseCalls == 1 && failingOutput.CleanupCalls == 1, "SAM 目录归档关闭失败没有正确报告或释放资源");
        Assert(File.ReadAllText(Path.Combine(sourceDir, "a.txt")) == "original" && File.Exists(temporaryDirArchive) && !File.Exists(destinationDirArchive), "SAM 目录归档关闭失败时移动或删除了源目录");
        Console.WriteLine("SAM 模拟归档关闭失败：源文件和源目录均保留");
    }

    private static string RunSamCollision(Type workerType, Type inputType, object settings, string source, string target)
    {
        _samCollisionTarget = target;
        _samCollisionInjected = false;
        object status = RunSamWorker(workerType, inputType, settings, source, nameof(InjectSamCollision));
        Assert(_samCollisionInjected, "未能在隔离样本中注入 SAM 输出路径冲突：" + source);
        Assert(File.Exists(target) && File.ReadAllText(target) == "collision sentinel", "SAM 覆盖了冲突的目标文件：" + target);
        Assert((Convert.ToInt32(status) & 2048) != 0, "SAM 输出冲突没有返回处理错误：" + status);
        return status.ToString();
    }

    private static void InjectSamLock(int threadId, int fileId, int percent)
    {
        if (percent == 100 && _samLockHandle == null)
            _samLockHandle = new FileStream(_samLockTarget, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    private static object RunSamWorker(Type workerType, Type inputType, object settings, string source, string callbackName)
    {
        object worker = Activator.CreateInstance(workerType);
        workerType.GetField("workerCount").SetValue(worker, 1);
        if (callbackName != null)
        {
            FieldInfo callback = workerType.GetField("StatusCallBack");
            callback.SetValue(worker, Delegate.CreateDelegate(callback.FieldType, typeof(Program).GetMethod(callbackName, BindingFlags.Static | BindingFlags.NonPublic)));
        }
        MethodInfo process = workerType.GetMethods().Single(method => method.Name == "Process" && method.GetParameters()[0].ParameterType == inputType);
        object[] arguments = { Activator.CreateInstance(inputType, new object[] { source }), 0, null, settings, null };
        return process.Invoke(worker, arguments);
    }

    private delegate bool EnumWindowCallback(IntPtr window, IntPtr state);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr state);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumWindowCallback callback, IntPtr state);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int maximum);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static string WindowText(IntPtr window)
    {
        StringBuilder text = new StringBuilder(1024);
        GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    private static void TestSamProcess(string language)
    {
        string directory = Path.Combine(_testDirectory, "SAM-process-" + language);
        Directory.CreateDirectory(directory);
        Directory.SetCurrentDirectory(directory);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        _settingsType.GetField("UILanguage").SetValue(settings, language);
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _settingsType.GetMethod("WriteConfig").Invoke(null, null);

        Type samSettings = Assembly.LoadFrom(Path.Combine(_appDirectory, "TrrntZip.dll")).GetType("TrrntZipUICore.TzipSettings", true);
        samSettings.GetField("outDir").SetValue(null, Path.Combine(directory, "config"));
        object samConfig = Activator.CreateInstance(samSettings);
        samSettings.GetField("ProcCount").SetValue(samConfig, 1);
        samSettings.GetMethod("WriteConfig").Invoke(null, new[] { samConfig });

        ProcessStartInfo start = new ProcessStartInfo(Path.Combine(_appDirectory, "ROMVault38.exe"), "sam")
        {
            WorkingDirectory = directory,
            UseShellExecute = false
        };
        using Process process = Process.Start(start);
        IntPtr samWindow = IntPtr.Zero;
        try
        {
            Stopwatch timeout = Stopwatch.StartNew();
            while (samWindow == IntPtr.Zero && timeout.Elapsed < TimeSpan.FromSeconds(30) && !process.HasExited)
            {
                EnumWindows((window, _) =>
                {
                    GetWindowThreadProcessId(window, out uint pid);
                    if (pid == process.Id && WindowText(window).StartsWith("SAM-UI", StringComparison.Ordinal))
                        samWindow = window;
                    return true;
                }, IntPtr.Zero);
                Application.DoEvents();
                Thread.Sleep(50);
            }
            Assert(samWindow != IntPtr.Zero, language + " 独立 SAM 进程未显示窗口");
            List<string> labels = new List<string>();
            EnumChildWindows(samWindow, (window, _) => { labels.Add(WindowText(window)); return true; }, IntPtr.Zero);
            string expected = language == "zh-Hans" ? "输入：" : "Input:";
            Assert(labels.Contains(expected), language + " 独立 SAM 进程未读取保存的语言设置，标签：" + string.Join("|", labels.Where(value => !string.IsNullOrEmpty(value))));
            Assert(PostMessage(samWindow, 0x0010, IntPtr.Zero, IntPtr.Zero), language + " 无法关闭独立 SAM 窗口");
            Assert(process.WaitForExit(10000), language + " 独立 SAM 进程关闭超时");
            Assert(process.ExitCode == 0, language + " 独立 SAM 进程异常退出：" + process.ExitCode);
            Console.WriteLine(language + "：独立 SAM 进程读取语言设置并正常退出");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit();
            }
        }
    }

    private static void CopyFixture(string destination)
    {
        string[] files = { @"DatRoot\synthetic.dat", @"RomRoot\Synthetic\present.zip",
            @"RomRoot\Synthetic\damaged.zip", @"ToSort\alternate-name.bin", "synthetic-manifest.json" };
        foreach (string relative in files)
        {
            string target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(_fixtureDirectory, relative), target);
        }
    }

    private static void TestAuxiliaryForms(string language, object settings)
    {
        bool chinese = language == "zh-Hans";
        Type fixProgressType = _app.GetType("ROMVault.FrmProgressWindowFix", true);
        MethodInfo operationText = fixProgressType.GetMethod("OperationText", BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo fixErrorText = fixProgressType.GetMethod("FixErrorText", BindingFlags.Static | BindingFlags.NonPublic);
        foreach ((string original, string translation) in new[] {
            ("Delete", "删除"), ("Rename", "重命名"), ("<--Move", "<--移动"), ("<--Copy", "<--复制"),
            ("<--ZipMove", "<--移动 ZIP"), ("<--7ZMove", "<--移动 7Z"), ("ZipMove-->", "移动 ZIP-->"),
            ("7ZMove-->", "移动 7Z-->"), ("Raw-->", "原样复制-->"), ("<--Raw", "<--原样复制"),
            ("<<--Raw", "<<--原样复制"), ("<--Compress", "<--压缩"), ("<<--Compress", "<<--压缩") })
            Assert((string)operationText.Invoke(null, new object[] { original }) == (chinese ? translation : original), language + " 修复操作文字错误：" + original);
        foreach ((string original, string translation) in new[] {
            ("CRC Error", "CRC 校验错误"), ("Fix file CRC was not as expected", "修复来源的校验和与预期不符"),
            ("Destination file CRC was not as expected", "目标文件的校验和与预期不符"), ("Cancelled", "已取消"), ("Failed", "失败") })
            Assert((string)fixErrorText.Invoke(null, new object[] { original }) == (chinese ? translation : original), language + " 修复错误文字错误：" + original);
        string unknown = @"D:\路径\source {1}.zip";
        Assert((string)operationText.Invoke(null, new object[] { unknown }) == unknown &&
            (string)fixErrorText.Invoke(null, new object[] { unknown }) == unknown, language + " 未识别的修复详情被改变");
        using (Form parent = new Form())
        using (Form fixProgress = (Form)Activator.CreateInstance(fixProgressType, new object[] { parent, false, null }))
        {
            MethodInfo show = fixProgressType.GetMethod("BgwProgressChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            object standaloneError = Activator.CreateInstance(_core.GetType("RomVaultCore.bgwShowFixError", true), new object[] { "Failed" });
            show.Invoke(fixProgress, new[] { standaloneError });
            IList pages = (IList)fixProgressType.GetField("_reportPages", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fixProgress);
            string[][] page = (string[][])pages[0];
            Assert(page[0][4] == (chinese ? "失败" : "Failed") && page[0][8] == "error", language + " 无操作行时丢失修复错误");
            object fix = Activator.CreateInstance(_core.GetType("RomVaultCore.bgwShowFix", true),
                new object[] { unknown, "target.zip", "target.bin", (ulong)40, "Delete", unknown, "source.zip", "source.bin" });
            show.Invoke(fixProgress, new[] { fix });
            string[] row = page[1];
            Assert(row[0] == unknown && row[5] == unknown && row[4] == (chinese ? "删除" : "Delete"), language + " 修复事件的路径或操作显示错误");
            object error = Activator.CreateInstance(_core.GetType("RomVaultCore.bgwShowFixError", true), new object[] { "CRC Error" });
            show.Invoke(fixProgress, new[] { error });
            Assert(row[0] == unknown && row[5] == unknown && row[7] == "source.bin" && row[8] == "error" &&
                row[4] == (chinese ? "CRC 校验错误" : "CRC Error"), language + " 修复错误事件显示错误");
            object fileError = Activator.CreateInstance(_core.GetType("RomVaultCore.bgwShowError", true), new object[] { unknown, "disk error {1}" });
            show.Invoke(fixProgress, new[] { fileError });
            Assert(page[2][0] == unknown && page[2][4] == "disk error {1}" && page[2][8] == "error", language + " 文件错误事件被丢弃或内容被改变");
        }
        Type reportType = _app.GetType("ROMVault.Report", true);
        MethodInfo createReportDialog = reportType.GetMethod("CreateReportDialog", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (bool fixing in new[] { false, true })
        {
            using SaveFileDialog dialog = (SaveFileDialog)createReportDialog.Invoke(null, new object[] { fixing });
            string title = chinese ? (fixing ? "生成修复报告" : "生成完整报告") :
                (fixing ? "Generate Fix Report" : "Generate Full Report");
            string filter = chinese ? (fixing ? "RomVault 修复报告 (*.txt)|*.txt|所有文件 (*.*)|*.*" : "RomVault 报告 (*.txt)|*.txt|所有文件 (*.*)|*.*") :
                (fixing ? "Rom Vault Fixing Report (*.txt)|*.txt|All Files (*.*)|*.*" : "Rom Vault Report (*.txt)|*.txt|All Files (*.*)|*.*");
            Assert(dialog.Title == title && dialog.Filter == filter && dialog.FilterIndex == 1, language + " 报告保存对话框错误");
            Assert(dialog.FileName.StartsWith(fixing ? "RVFixReport (" : "RVFullReport (", StringComparison.Ordinal) &&
                dialog.FileName.EndsWith(").txt", StringComparison.Ordinal), language + " 报告默认文件名发生变化");
        }
        Type keyType = _app.GetType("ROMVault.FrmKey", true);
        using (Form key = (Form)Activator.CreateInstance(keyType))
        {
            Assert(key.Text == (chinese ? "ROM 状态图例" : "Icon Key to ROM Status"), language + " 图例标题错误");
            keyType.GetMethod("FrmKey_Load", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(key, new object[] { key, EventArgs.Empty });
            Assert(Find<Label>(key, "label0").Text == (chinese ? "此 ROM 正确。" : "This ROM is Correct."), language + " 图例状态错误");
            for (int i = 0; i < 19; i++)
                Assert(!string.IsNullOrWhiteSpace(Find<Label>(key, "label" + i).Text), language + " 图例状态为空：" + i);
            Assert(Find<Label>(key, "label9").Bottom <= Find<Label>(key, "LabelFix").Top &&
                Find<Label>(key, "LabelFix").Bottom <= Find<Label>(key, "label10").Top, language + " 基本状态分组错误");
            Assert(Find<Label>(key, "label16").Bottom <= Find<Label>(key, "LabelProblem").Top &&
                Find<Label>(key, "LabelProblem").Bottom <= Find<Label>(key, "label17").Top, language + " 修复状态分组错误");
        }
        Type infoType = _app.GetType("ROMVault.FrmRomInfo", true);
        using (Form info = (Form)Activator.CreateInstance(infoType))
        {
            object missing = FindDatFile(Root(), "missing.bin");
            Assert((bool)infoType.GetMethod("SetRom").Invoke(info, new[] { missing }), language + " 无法显示 ROM 来源");
            string text = Find<TextBox>(info, "textBox1").Text;
            Assert(info.Text == (chinese ? "ROM 出现位置" : "Rom Occurrence list"), language + " ROM 信息标题错误");
            Assert(text.Contains((chinese ? "缺失" : "NotGot") + " | "), language + " ROM 信息状态错误");
            Assert(text.Contains((string)missing.GetType().GetProperty("FullName").GetValue(missing)), language + " ROM 信息路径发生变化");
        }
        Type aboutType = _app.GetType("ROMVault.FrmHelpAbout", true);
        using (Form about = (Form)Activator.CreateInstance(aboutType))
        {
            Assert(about.Text.StartsWith(chinese ? "版本 " : "Version ", StringComparison.Ordinal), language + " 关于窗口标题错误");
            Assert(about.Text.Contains(Application.StartupPath), language + " 关于窗口路径发生变化");
        }
        Type errorType = _app.GetType("ROMVault.FrmShowError", true);
        foreach (bool disabled in new[] { false, true })
        {
            _settingsType.GetField("DoNotReportFeedback").SetValue(settings, disabled);
            using Form error = (Form)Activator.CreateInstance(errorType);
            Assert(Find<Button>(error, "button1").Text == (chinese ? "退出" : "Exit"), language + " 错误窗口按钮错误");
            string expected = disabled
                ? (chinese ? "已选择不发送此崩溃报告" : "You have opted out of sending this Crash Report")
                : (chinese ? "正在向 RomVault.Com 发送错误报告" : "Sending Error Message to RomVault.Com");
            Assert(Find<Label>(error, "label1").Text == expected, language + " 错误报告隐私提示错误");
        }
        _settingsType.GetField("DoNotReportFeedback").SetValue(settings, false);
        if (chinese)
        {
            Type dark = Assembly.LoadFrom(Path.Combine(_appDirectory, "Dark.dll")).GetType("Dark.dark", true);
            _settingsType.GetField("Darkness").SetValue(settings, true);
            dark.GetField("darkEnabled").SetValue(null, true);
            try
            {
                Type settingsForm = _app.GetType("ROMVault.FrmSettings", true);
                using Form form = (Form)Activator.CreateInstance(settingsForm);
                settingsForm.GetMethod("FrmConfigLoad", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(form, new object[] { form, EventArgs.Empty });
                Assert(form.BackColor == (Color)dark.GetField("bg").GetValue(null), "深色设置窗口背景错误");
                Assert(Find<Label>(form, "lblLanguage").Text == "界面语言（重启生效）", "深色设置窗口中文文字错误");
                Assert(Find<CheckBox>(form, "chkDarkMode").Checked, "深色模式选项未加载");
            }
            finally
            {
                _settingsType.GetField("Darkness").SetValue(settings, false);
                dark.GetField("darkEnabled").SetValue(null, false);
            }
        }
    }

    private static void TestDatConflicts(string language, string directory, MethodInfo update)
    {
        bool chinese = language == "zh-Hans";
        string original = Path.Combine(directory, "DatRoot", "synthetic.dat");
        string duplicate = Path.Combine(directory, "DatRoot", "冲突 {1}.dat");
        string snapshot = TreeSnapshot();
        File.Copy(original, duplicate);
        RunWorker(update, allowErrors: true);
        string mergePrefix = chinese ? "RomVault: DAT 合并冲突：缓存中的 " : "RomVault: Dat Merge conflict occured Cache contains ";
        Assert(WorkerErrors.Count == 1 && WorkerErrors[0].StartsWith(mergePrefix, StringComparison.Ordinal) &&
            WorkerErrors[0].Contains("synthetic.dat") && WorkerErrors[0].Contains("冲突 {1}.dat") &&
            WorkerErrors[0].Contains("Found Status:") && WorkerErrors[0].Contains("datName:"),
            language + " DAT 合并冲突提示或原始详情错误：" + string.Join("; ", WorkerErrors));
        Assert(TreeSnapshot() == snapshot, language + " 冲突 DAT 不应改变原有目录树");
        File.Delete(duplicate);
        RunWorker(update);
        Assert(TreeSnapshot() == snapshot, language + " 删除冲突 DAT 后原有目录树发生变化");

        string conflictDirectory = Path.Combine(directory, "DatRoot", "Synthetic");
        Directory.CreateDirectory(conflictDirectory);
        File.Copy(original, Path.Combine(conflictDirectory, "nested.dat"));
        RunWorker(update, allowErrors: true);
        string directoryPrefix = chinese ? "RomVault: DAT 目录冲突：" : "RomVault: DAT directory conflict:";
        Assert(WorkerErrors.Count == 1 && WorkerErrors[0].StartsWith(directoryPrefix, StringComparison.Ordinal) &&
            WorkerErrors[0].EndsWith(@"DatRoot\Synthetic", StringComparison.Ordinal),
            language + " DAT 目录冲突提示或路径错误：" + string.Join("; ", WorkerErrors));
        Assert(TreeSnapshot() == snapshot, language + " 同名目录冲突不应改变原有目录树");
        Directory.Delete(conflictDirectory, true);
        RunWorker(update);
        Assert(TreeSnapshot() == snapshot, language + " 删除同名目录后原有目录树发生变化");
        Console.WriteLine(language + "：DAT 合并冲突和同名目录冲突提示及恢复通过");
    }

    private static void TestDatUpdate(string language, string directory, MethodInfo update)
    {
        string path = Path.Combine(directory, "DatRoot", "synthetic.dat");
        string original = File.ReadAllText(path);
        DateTime originalTime = File.GetLastWriteTimeUtc(path);
        const string extra = "  <game name=\"added\"><rom name=\"added.bin\" size=\"8\" crc=\"abcdef01\" /></game>\n";
        File.WriteAllText(path, original.Replace("</datafile>", extra + "</datafile>"), new UTF8Encoding(false));
        File.SetLastWriteTimeUtc(path, originalTime.AddSeconds(10));
        RunWorker(update);
        object added = FindDatFile(Root(), "added.bin");
        Assert(added != null && added.GetType().GetProperty("RepStatus").GetValue(added).ToString() == "Missing", language + " 修改 DAT 后未导入新增缺失项");
        File.WriteAllText(path, original, new UTF8Encoding(false));
        File.SetLastWriteTimeUtc(path, originalTime.AddSeconds(20));
        RunWorker(update);
        Assert(FindDatFile(Root(), "added.bin") == null && Counts() == "1|2|1", language + " 恢复 DAT 后新增项仍在或统计错误");
    }

    private static void TestCacheFailures()
    {
        foreach (string language in new[] { "en", "zh-Hans" })
        {
            string directory = Path.Combine(_testDirectory, "corrupt-cache-" + language);
            Directory.CreateDirectory(directory);
            ProcessStartInfo start = new ProcessStartInfo
            {
                FileName = Environment.ProcessPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = directory
            };
            foreach (string argument in new[] { "--cache-corrupt-child", _appDirectory, directory, language })
                start.ArgumentList.Add(argument);
            using Process child = Process.Start(start);
            if (!child.WaitForExit(30000))
            {
                child.Kill();
                throw new InvalidOperationException(language + " 损坏缓存子进程超时");
            }
            string output = child.StandardOutput.ReadToEnd();
            string error = child.StandardError.ReadToEnd();
            Assert(child.ExitCode == 0 && output.Contains("CACHE_CORRUPT_REPORTED") && !output.Contains("CACHE_READ_RETURNED"),
                language + " 损坏缓存提示或退出行为错误：" + output + " " + error);
            string cache = Path.Combine(directory, "RomVault3_3.Cache");
            Assert(File.Exists(cache) && File.ReadAllBytes(cache).Length == 1, language + " 测试损坏缓存时原副本发生变化");
        }
        Console.WriteLine("损坏缓存：中英文均报告错误并终止隔离子进程，损坏副本保持不变");
    }

    private static int TestCorruptCacheChild(string[] args)
    {
        _appDirectory = Path.GetFullPath(args[1]);
        Directory.SetCurrentDirectory(Path.GetFullPath(args[2]));
        AssemblyLoadContext.Default.Resolving += ResolveAssembly;
        _core = Assembly.LoadFrom(Path.Combine(_appDirectory, "RomVaultCore.dll"));
        _settingsType = _core.GetType("RomVaultCore.Settings", true);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _settingsType.GetField("DoNotReportFeedback").SetValue(settings, true);
        string cache = (string)_settingsType.GetField("CacheFile").GetValue(settings);
        File.WriteAllBytes(cache, new byte[] { 0 });
        _core.GetType("RomVaultCore.CoreText", true).GetProperty("UICulture").SetValue(null, CultureInfo.GetCultureInfo(args[3]));
        Type reportError = _core.GetType("RomVaultCore.ReportError", true);
        reportError.GetField("ErrorForm").SetValue(null, Delegate.CreateDelegate(reportError.GetNestedType("ShowError"),
            typeof(Program).GetMethod(args[3] == "zh-Hans" ? nameof(RecordChineseCorruptCache) : nameof(RecordEnglishCorruptCache), BindingFlags.Static | BindingFlags.NonPublic)));
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { null });
        Console.WriteLine("CACHE_READ_RETURNED");
        return 1;
    }

    private static void RecordChineseCorruptCache(string message)
    {
        if (message.Contains("缓存已损坏，请恢复备份。")) Console.WriteLine("CACHE_CORRUPT_REPORTED");
    }

    private static void RecordEnglishCorruptCache(string message)
    {
        if (message.Contains("Cache is Corrupt, revert to Backup.")) Console.WriteLine("CACHE_CORRUPT_REPORTED");
    }

    private static void TestHashBoundary()
    {
        string source = Path.Combine(_fixtureDirectory, "hash-boundary");
        string directory = Path.Combine(_testDirectory, "hash-boundary");
        foreach (string relative in new[] { @"DatRoot\hash-boundary.dat", @"ToSort\collision.zip", "hash-manifest.json" })
        {
            string target = Path.Combine(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(source, relative), target);
        }
        Directory.SetCurrentDirectory(directory);
        CultureInfo ui = CultureInfo.GetCultureInfo("zh-Hans");
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        Thread.CurrentThread.CurrentUICulture = ui;
        _core.GetType("RomVaultCore.CoreText", true).GetProperty("UICulture").SetValue(null, ui);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _core.GetType("RomVaultCore.RepairStatus", true).GetMethod("InitStatusCheck").Invoke(null, null);
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { null });
        RunWorker(_core.GetType("RomVaultCore.ReadDat.DatUpdate", true).GetMethod("UpdateDat"));
        Type scanner = _core.GetType("RomVaultCore.Scanner.FileScanning", true);
        Type level = _core.GetType("RomVaultCore.EScanLevel", true);
        MethodInfo scan = scanner.GetMethod("ScanFiles");
        MethodInfo find = _core.GetType("RomVaultCore.FindFix.FindFixes", true).GetMethod("ScanFiles");

        scanner.GetField("EScanLevel").SetValue(null, Enum.Parse(level, "Level1"));
        RunWorker(scan);
        RunWorker(find);
        object wanted = FindDatFile(Root(), "wanted.bin");
        Assert(wanted != null, "碰撞样本缺少 DAT 条目");
        string shallow = wanted.GetType().GetProperty("RepStatus").GetValue(wanted).ToString();
        Assert(shallow == "CanBeFixed", "浅扫碰撞样本候选状态与预期不同：" + shallow + "\n" + TreeSnapshot());

        scanner.GetField("EScanLevel").SetValue(null, Enum.Parse(level, "Level2"));
        RunWorker(scan);
        RunWorker(find);
        wanted = FindDatFile(Root(), "wanted.bin");
        object wrong = FindNamedNode(Root(), "wrong.bin");
        Assert(wrong != null, "碰撞样本缺少实际文件");
        string deep = wanted.GetType().GetProperty("RepStatus").GetValue(wanted).ToString();
        Assert(deep == "Missing", "深扫后强哈希不同的文件被标记为可修复：" + TreeSnapshot());
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText("hash-manifest.json"));
        Assert(Hash(wanted, "CRC") == Hash(wrong, "CRC"), "碰撞样本 CRC 不相同");
        Assert(Hash(wanted, "SHA1") != Hash(wrong, "SHA1") && Hash(wanted, "MD5") != Hash(wrong, "MD5"), "碰撞样本强哈希未区分");
        Assert(Hash(wrong, "SHA1").Equals(manifest.RootElement.GetProperty("collision").GetProperty("sha1").GetString(), StringComparison.OrdinalIgnoreCase), "碰撞文件扫描哈希错误");

        MethodInfo compare = _core.GetType("RomVaultCore.RvDB.DBHelper", true).GetMethod("CheckIfMissingFileCanBeFixedByGotFile");
        bool direct = (bool)compare.Invoke(null, new[] { wanted, wrong });
        object group = Activator.CreateInstance(_core.GetType("RomVaultCore.FindFix.FileGroup", true), new[] { wrong });
        bool grouped = (bool)group.GetType().GetMethod("FindExactMatch", new[] { wanted.GetType() }).Invoke(group, new[] { wanted });
        Assert(!grouped, "强哈希不同的碰撞文件被错误地分入同一组");
        Console.WriteLine("CRC 碰撞：浅扫 " + shallow + "，深扫 " + deep + "，直接辅助比较=" + direct + "，分组匹配=" + grouped);

        File.Copy(Path.Combine(source, "good.zip"), Path.Combine(directory, "ToSort", "good.zip"));
        RunWorker(scan);
        RunWorker(find);
        wanted = FindDatFile(Root(), "wanted.bin");
        wrong = FindNamedNode(Root(), "wrong.bin");
        Assert(wanted.GetType().GetProperty("RepStatus").GetValue(wanted).ToString() == "CanBeFixed", "加入正确重复候选后未找到修复来源：" + TreeSnapshot());
        object good = FindNamedNode(Root(), "good.bin");
        Assert(good != null && Hash(good, "SHA1") == Hash(wanted, "SHA1"), "正确候选的 SHA1 不匹配");
        Assert(good.GetType().GetProperty("RepStatus").GetValue(good).ToString() == "NeededForFix", "正确候选未标记为修复来源");
        Assert(wrong.GetType().GetProperty("RepStatus").GetValue(wrong).ToString() != "NeededForFix", "碰撞候选被错误选为修复来源");
        Console.WriteLine("CRC 碰撞：加入正确候选后，只将强哈希匹配的文件标记为修复来源");
    }

    private static void TestCollisionRepairFailure()
    {
        string source = Path.Combine(_fixtureDirectory, "hash-boundary");
        string directory = Path.Combine(_testDirectory, "collision-repair");
        foreach (string relative in new[] { @"DatRoot\hash-boundary.dat", @"ToSort\collision.zip", "hash-manifest.json" })
        {
            string target = Path.Combine(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(source, relative), target);
        }
        Directory.SetCurrentDirectory(directory);
        CultureInfo ui = CultureInfo.GetCultureInfo("zh-Hans");
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        Thread.CurrentThread.CurrentUICulture = ui;
        _core.GetType("RomVaultCore.CoreText", true).GetProperty("UICulture").SetValue(null, ui);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, new object[] { null });
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _settingsType.GetField("DoNotReportFeedback").SetValue(settings, true);
        _core.GetType("RomVaultCore.RepairStatus", true).GetMethod("InitStatusCheck").Invoke(null, null);
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { null });
        RunWorker(_core.GetType("RomVaultCore.ReadDat.DatUpdate", true).GetMethod("UpdateDat"));
        Type scanner = _core.GetType("RomVaultCore.Scanner.FileScanning", true);
        scanner.GetField("EScanLevel").SetValue(null, Enum.Parse(_core.GetType("RomVaultCore.EScanLevel", true), "Level1"));
        RunWorker(scanner.GetMethod("ScanFiles"));
        RunWorker(_core.GetType("RomVaultCore.FindFix.FindFixes", true).GetMethod("ScanFiles"));
        object wanted = FindDatFile(Root(), "wanted.bin");
        Assert(wanted != null && wanted.GetType().GetProperty("RepStatus").GetValue(wanted).ToString() == "CanBeFixed", "碰撞修复实验未建立浅扫候选");
        string isolatedRoot = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Assert(isolatedRoot.StartsWith(_testDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "碰撞修复目录不在隔离区内");
        AssertTreePaths(Root(), isolatedRoot, true);
        foreach (string field in new[] { "DatRoot", "CacheFile" })
            Assert(Path.GetFullPath((string)_settingsType.GetField(field).GetValue(settings)).StartsWith(isolatedRoot, StringComparison.OrdinalIgnoreCase), "碰撞修复配置路径不在隔离区内：" + field);
        string candidate = Path.Combine(directory, "ToSort", "collision.zip");
        byte[] before = SHA256.HashData(File.ReadAllBytes(candidate));
        RunWorker(_core.GetType("RomVaultCore.FixFile.Fix", true).GetMethod("PerformFixes"), false, true);
        string destination = Path.Combine(directory, "RomRoot", "HashBoundary", "wanted.zip");
        Console.WriteLine("浅扫碰撞修复：错误=" + string.Join("; ", WorkerErrors) + "，目标存在=" + File.Exists(destination));
        Assert(WorkerErrors.Exists(message => message == "Destination file CRC was not as expected") &&
            WorkerErrors.Exists(message => message.Contains("SHA1 校验失败。请对文件执行 2 级扫描。")), "浅扫碰撞修复没有报告 SHA1 校验不符");
        Assert(File.Exists(candidate) && SHA256.HashData(File.ReadAllBytes(candidate)).SequenceEqual(before), "碰撞来源在修复失败后丢失或改变");
        if (File.Exists(destination))
        {
            using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText("hash-manifest.json"));
            AssertZipSha(destination, "wanted.bin", manifest.RootElement.GetProperty("expected").GetProperty("sha1").GetString());
        }
    }

    private static void TestDatInputs()
    {
        Assembly datAssembly = Assembly.LoadFrom(Path.Combine(_appDirectory, "DATReader.dll"));
        Type parser = datAssembly.GetType("DATReader.DatRead", true);
        Type callbackType = datAssembly.GetType("DATReader.ReportError", true);
        Type headerType = datAssembly.GetType("DATReader.DatStore.DatHeader", true);
        MethodInfo readBytes = parser.GetMethod("ReadDat", new[] { typeof(byte[]), typeof(string), callbackType, headerType.MakeByRefType() });
        Delegate callback = Delegate.CreateDelegate(callbackType, typeof(Program).GetMethod(nameof(RecordDatError), BindingFlags.Static | BindingFlags.NonPublic));
        string sampleName = @"D:\测试\broken {1}.dat";
        foreach ((string input, string prefix, bool success) in new[] {
            ("", "", false),
            ("not a recognized DAT", "Invalid DAT File", false),
            ("<?xml version=\"1.0\"?><datafile><header>", "Error Occured Reading Dat:\r\n", false),
            (File.ReadAllText(Path.Combine(_fixtureDirectory, "DatRoot", "synthetic.dat")), "", true) })
        {
            DatErrors.Clear();
            DatErrorFiles.Clear();
            object[] args = { Encoding.UTF8.GetBytes(input), sampleName, callback, null };
            bool actual = (bool)readBytes.Invoke(null, args);
            Assert(actual == success && (args[3] != null) == success, "DAT 解析结果错误：" + prefix);
            if (prefix.Length == 0)
            {
                Assert(DatErrors.Count == 0, "空文件或有效 DAT 意外报错");
                continue;
            }
            Assert(DatErrors.Count == 1 && DatErrorFiles[0] == sampleName && DatErrors[0].StartsWith(prefix, StringComparison.Ordinal), "DAT 错误或路径不正确");
            string original = DatErrors[0];
            Type text = _core.GetType("RomVaultCore.CoreText", true);
            MethodInfo translate = text.GetMethod("DatError");
            foreach (string language in new[] { "en", "zh-Hans", "fr-FR" })
            {
                text.GetProperty("UICulture").SetValue(null, CultureInfo.GetCultureInfo(language));
                string translated = (string)translate.Invoke(null, new object[] { original });
                string expectedPrefix = language == "zh-Hans"
                    ? (prefix == "Invalid DAT File" ? "DAT 文件格式无效。" : "读取 DAT 文件时出错：\r\n") : prefix;
                Assert(translated.StartsWith(expectedPrefix, StringComparison.Ordinal), language + " DAT 错误文本错误");
                if (prefix.EndsWith("\r\n", StringComparison.Ordinal))
                    Assert(translated.Substring(expectedPrefix.Length) == original.Substring(prefix.Length), language + " DAT 解析详情被改变");
                else if (language != "zh-Hans")
                    Assert(translated == original, language + " DAT 默认错误被改变");

                Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
                Delegate start = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true),
                    _core.GetType("RomVaultCore.Scanner.FileScanning", true).GetMethod("ScanFiles"));
                object worker = Activator.CreateInstance(workerType, new object[] { start });
                workerType.GetField("wReport").SetValue(worker, Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerReport", true),
                    typeof(Program).GetMethod(nameof(RecordProgress), BindingFlags.Static | BindingFlags.NonPublic)));
                Type adapter = _core.GetType("RomVaultCore.ReadDat.DatReader", true);
                adapter.GetField("_thWrk", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, worker);
                WorkerErrors.Clear();
                WorkerErrorFiles.Clear();
                adapter.GetMethod("ReadError", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { sampleName, original });
                Assert(WorkerErrors.Count == 1 && WorkerErrors[0] == translated && WorkerErrorFiles[0] == sampleName,
                    language + " DAT 错误事件的文本或路径不正确");
            }
        }
        DatErrors.Clear();
        DatErrorFiles.Clear();
        string absentPath = Path.Combine(_testDirectory, "absent {1}.dat");
        object[] absentArgs = { absentPath, callback, null };
        MethodInfo readPath = parser.GetMethod("ReadDat", new[] { typeof(string), callbackType, headerType.MakeByRefType() });
        Assert(!(bool)readPath.Invoke(null, absentArgs) && DatErrors.Count == 1 && DatErrorFiles[0] == absentPath &&
            DatErrors[0].StartsWith("Error Occured Opening Dat:\r\n", StringComparison.Ordinal), "缺失 DAT 的打开错误不正确");
        Type coreText = _core.GetType("RomVaultCore.CoreText", true);
        coreText.GetProperty("UICulture").SetValue(null, CultureInfo.GetCultureInfo("zh-Hans"));
        Assert((string)coreText.GetMethod("DatError").Invoke(null, new object[] { "unknown {0}" }) == "unknown {0}", "未知 DAT 错误被改变");
        Assert(((string)coreText.GetMethod("DatError").Invoke(null, new object[] { DatErrors[0] })).StartsWith("打开 DAT 文件时出错：\r\n", StringComparison.Ordinal), "打开 DAT 错误未汉化");
        coreText.GetProperty("UICulture").SetValue(null, CultureInfo.GetCultureInfo("en"));
        Console.WriteLine("DAT 输入：有效、空文件、无效类型及损坏 XML 的结果和错误回退通过");
    }

    private static void TestDatExport(string language, string directory)
    {
        object selected = FindNamedNode(Root(), "Synthetic");
        Assert(selected != null, language + " 导出时找不到 Synthetic 目录");
        Type converterType = _core.GetType("RomVaultCore.ReadDat.ExternalDatConverterTo", true);
        Assembly datAssembly = Assembly.LoadFrom(Path.Combine(_appDirectory, "DATReader.dll"));
        Type headerType = datAssembly.GetType("DATReader.DatStore.DatHeader", true);
        MethodInfo write = datAssembly.GetType("DATReader.DatWriter.DatXMLWriter", true)
            .GetMethod("WriteDat", new[] { typeof(string), headerType, typeof(bool) });
        string[] outputs = new string[2];
        for (int i = 0; i < outputs.Length; i++)
        {
            object converter = Activator.CreateInstance(converterType);
            converterType.GetField("filterZIPs").SetValue(converter, i == 0);
            converterType.GetField("filterFiles").SetValue(converter, i == 1);
            object header = converterType.GetMethod("ConvertToExternalDat").Invoke(converter, new[] { selected });
            string path = Path.Combine(directory, "export", i == 0 ? "archives.dat" : "files.dat");
            write.Invoke(null, new object[] { path, header, false });
            XDocument xml = XDocument.Load(path);
            Assert(xml.Root.Name.LocalName == "datafile", language + " 导出 DAT 格式错误");
            foreach (string filename in new[] { "present.bin", "missing.bin", "damaged.bin" })
                Assert(xml.Descendants("rom").Any(element => (string)element.Attribute("name") == filename), language + " 导出 DAT 缺少 " + filename);
            outputs[i] = File.ReadAllText(path);
        }
        if (_referenceDatExport == null)
            _referenceDatExport = outputs[0];
        else
            Assert(outputs[0] == _referenceDatExport, language + " 导出 DAT 随界面语言发生变化");
        Console.WriteLine(language + "：DAT 导出包含三个预期条目；ZIP/文件选项输出相同=" + (outputs[0] == outputs[1]));
    }

    private static void RecordDatError(string filename, string error)
    {
        DatErrorFiles.Add(filename);
        DatErrors.Add(error);
    }

    private static string TestRealFixture(string language, string fixture)
    {
        string directory = Path.Combine(_testDirectory, "FBNeo-" + language);
        Directory.CreateDirectory(directory);
        foreach (string relative in new[] { @"DatRoot\1941.dat", @"RomRoot\Real1941\1941.zip", "real-manifest.json" })
        {
            string target = Path.Combine(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(fixture, relative), target);
        }
        Directory.CreateDirectory(Path.Combine(directory, "ToSort"));
        Directory.SetCurrentDirectory(directory);
        CultureInfo ui = CultureInfo.GetCultureInfo(language);
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        Thread.CurrentThread.CurrentUICulture = ui;
        _core.GetType("RomVaultCore.CoreText", true).GetProperty("UICulture").SetValue(null, ui);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object[] defaultsArgs = { null };
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, defaultsArgs);
        Assert(string.IsNullOrEmpty((string)defaultsArgs[0]), "真实样本默认配置产生意外错误");
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _core.GetType("RomVaultCore.RepairStatus", true).GetMethod("InitStatusCheck").Invoke(null, null);
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { null });
        RunWorker(_core.GetType("RomVaultCore.ReadDat.DatUpdate", true).GetMethod("UpdateDat"));
        Assert(Counts() == "0|19|0", language + " FBNeo DAT 导入计数错误：" + Counts());
        Type scanner = _core.GetType("RomVaultCore.Scanner.FileScanning", true);
        scanner.GetField("EScanLevel").SetValue(null, Enum.Parse(_core.GetType("RomVaultCore.EScanLevel", true), "Level2"));
        RunWorker(scanner.GetMethod("ScanFiles"));
        Assert(Counts() == "19|0|0", language + " FBNeo 扫描计数错误：" + Counts());
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText("real-manifest.json"));
        int checkedCount = 0;
        foreach (JsonProperty entry in manifest.RootElement.GetProperty("members").EnumerateObject())
        {
            object node = FindDatFile(Root(), entry.Name);
            Assert(node != null, language + " FBNeo 缺少 " + entry.Name);
            Type type = node.GetType();
            Assert(type.GetProperty("RepStatus").GetValue(node).ToString() == "Correct", language + " FBNeo 状态错误：" + entry.Name);
            Assert(Convert.ToUInt64(type.GetField("Size").GetValue(node)) == entry.Value.GetProperty("size").GetUInt64(), language + " FBNeo 大小错误：" + entry.Name);
            Assert(Hash(node, "CRC").Equals(entry.Value.GetProperty("crc").GetString(), StringComparison.OrdinalIgnoreCase), language + " FBNeo CRC 错误：" + entry.Name);
            checkedCount++;
        }
        Assert(checkedCount == 19, language + " FBNeo 条目数错误");
        Console.WriteLine(language + "：FBNeo 1941 的 19 个文件均匹配 DAT 大小和 CRC");
        return TreeSnapshot();
    }

    private static void TestArchiveFormats(string directory)
    {
        Assembly assembly = Assembly.LoadFrom(Path.Combine(_appDirectory, "FileScanner.dll"));
        Type scannerType = assembly.GetType("FileScanner.FileScan", true);
        MethodInfo scan = scannerType.GetMethod("ScanArchiveFile");
        Type fileType = scan.GetParameters()[0].ParameterType;
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "archive-manifest.json")));
        foreach (string format in new[] { "zip", "7z" })
        {
            string name = "valid." + format;
            object[] args = { Enum.Parse(fileType, format == "zip" ? "Zip" : "SevenZip"), Path.Combine(directory, name),
                -1L, true, null, false, false, false, null };
            object result = scan.Invoke(Activator.CreateInstance(scannerType), args);
            Assert(result.ToString() == "ZipGood" && args[4] != null, name + " 打开失败：" + result);
            object archive = args[4];
            Type scannedType = archive.GetType();
            Assert((int)scannedType.GetProperty("Count").GetValue(archive) == 1, name + " 成员数错误");
            object member = scannedType.GetProperty("Item").GetValue(archive, new object[] { 0 });
            Assert(scannedType.GetField("Name").GetValue(member).ToString() == manifest.RootElement.GetProperty("filename").GetString(), name + " 成员名称错误");
            Assert(scannedType.GetField("GotStatus").GetValue(member).ToString() == "Got", name + " 成员状态错误");
            Assert(Convert.ToUInt64(scannedType.GetField("Size").GetValue(member)) == manifest.RootElement.GetProperty("size").GetUInt64(), name + " 大小错误");
            foreach (string hash in new[] { "CRC", "SHA1", "MD5" })
                Assert(Hash(member, hash).Equals(manifest.RootElement.GetProperty(hash.ToLowerInvariant()).GetString(), StringComparison.OrdinalIgnoreCase), name + " " + hash + " 错误");
        }
        foreach ((string name, string kind, bool deep) in new[] {
            ("corrupt.zip", "Zip", false), ("corrupt.zip", "Zip", true),
            ("unsupported.zip", "Zip", true), ("corrupt.7z", "SevenZip", true) })
        {
            object[] args = { Enum.Parse(fileType, kind), Path.Combine(directory, name), -1L, deep, null, false, false, false, null };
            object result = scan.Invoke(Activator.CreateInstance(scannerType), args);
            string memberStatus = "";
            if (args[4] != null && (int)args[4].GetType().GetProperty("Count").GetValue(args[4]) > 0)
            {
                object member = args[4].GetType().GetProperty("Item").GetValue(args[4], new object[] { 0 });
                memberStatus = member.GetType().GetField("GotStatus").GetValue(member).ToString();
            }
            string expected = name == "corrupt.zip" ? "ZipGood" : name == "unsupported.zip" ? "ZipUnsupportedCompression" : "ZipSignatureError";
            string expectedStatus = name == "corrupt.zip" ? (deep ? "Corrupt" : "Got") : "";
            Assert(result.ToString() == expected && memberStatus == expectedStatus, name + " 检查结果错误：" + result + " " + memberStatus);
            Console.WriteLine(name + (deep ? " 深扫：" : " 浅扫：") + result + " " + memberStatus);
        }

        foreach (string language in new[] { "en", "zh-Hans", "fr-FR" })
        {
            _core.GetType("RomVaultCore.CoreText", true).GetProperty("UICulture").SetValue(null, CultureInfo.GetCultureInfo(language));
            Type rvFile = _core.GetType("RomVaultCore.RvDB.RvFile", true);
            object file = Activator.CreateInstance(rvFile, new[] { Enum.Parse(fileType, "Zip") });
            string path = Path.Combine(directory, "unsupported.zip");
            rvFile.GetField("Name").SetValue(file, path);
            rvFile.GetField("FileModTimeStamp").SetValue(file, -1L);
            Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
            Delegate start = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true),
                _core.GetType("RomVaultCore.Scanner.FileScanning", true).GetMethod("ScanFiles"));
            object worker = Activator.CreateInstance(workerType, new object[] { start });
            workerType.GetField("wReport").SetValue(worker, Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerReport", true),
                typeof(Program).GetMethod(nameof(RecordProgress), BindingFlags.Static | BindingFlags.NonPublic)));
            WorkerErrors.Clear();
            WorkerErrorFiles.Clear();
            object[] args = { file, Enum.Parse(_core.GetType("RomVaultCore.EScanLevel", true), "Level2"), worker };
            object scanned = _core.GetType("RomVaultCore.Scanner.Populate", true).GetMethod("FromAZipFileArchive").Invoke(null, args);
            string expected = language == "zh-Hans" ? "压缩包使用了不支持的压缩方法；重新压缩后可能可以使用。" :
                "An unsupported Compression method was found in the Zip, if you re-compress this zip it will be usable";
            Assert(scanned == null && WorkerErrors.Count == 1 && WorkerErrors[0] == expected, language + " 归档错误消息不正确：" + string.Join("; ", WorkerErrors));
            Assert(WorkerErrorFiles.Count == 1 && WorkerErrorFiles[0] == path, language + " 归档错误的路径发生变化");
        }

        string chdDirectory = Path.Combine(directory, "chd");
        if (Directory.Exists(chdDirectory))
        {
            Type chd = Assembly.LoadFrom(Path.Combine(_appDirectory, "CHDSharpLib.dll")).GetType("CHDSharpLib.CHD", true);
            chd.GetField("taskCount").SetValue(null, 0);
            foreach (string name in new[] { "2048.chd", "4096.chd", "CD-ROM.chd", "GD-ROM.chd", "invalid-header.chd", "parent-required.chd" })
            {
                string path = Path.Combine(chdDirectory, name);
                foreach (bool deep in new[] { false, true })
                {
                    using FileStream stream = File.OpenRead(path);
                    object[] args = { stream, path, deep, null, null, null };
                    object result = chd.GetMethod("CheckFile").Invoke(null, args);
                    string expected = name == "invalid-header.chd" ? "CHDERR_INVALID_FILE" :
                        name == "parent-required.chd" ? "CHDERR_REQUIRES_PARENT" : "CHDERR_NONE";
                    Assert(result.ToString() == expected, name + " CHD 检查结果错误：" + result);
                    if (name != "invalid-header.chd")
                        Assert(Convert.ToUInt32(args[3]) == 5 && args[4] is byte[] bytes && bytes.Length == 20, name + " CHD 版本或 SHA1 错误");
                    Console.WriteLine(Path.GetFileName(path) + (deep ? " 深检：" : " 头部：") + result + " 版本 " + args[3]);
                }
            }
            string ikaruga = Path.Combine(chdDirectory, "ikaruga.chd");
            if (File.Exists(ikaruga))
            {
                bool runDeep = Environment.GetEnvironmentVariable("RV_CHD_IKARUGA_DEEP") == "1";
                foreach (bool deep in runDeep ? new[] { false, true } : new[] { false })
                {
                    using FileStream stream = File.OpenRead(ikaruga);
                    object[] args = { stream, ikaruga, deep, null, null, null };
                    object result = chd.GetMethod("CheckFile").Invoke(null, args);
                    string sha1 = args[4] is byte[] bytes ? BitConverter.ToString(bytes).Replace("-", "") : "";
                    Assert(result.ToString() == "CHDERR_NONE" && Convert.ToUInt32(args[3]) == 5 &&
                        sha1.Equals("58a592ba217847808940608548a1bfdf0ae9e713", StringComparison.OrdinalIgnoreCase), "Ikaruga CHD 版本、状态或头部 SHA1 不正确");
                    Console.WriteLine("Ikaruga CHD " + (deep ? "深检" : "头部") + "：" + result + "，版本 5，SHA1 " + sha1);
                }
            }
            foreach (string name in new[] { "2048.chd", "parent-required.chd" })
            {
                Type scannedType = assembly.GetType("FileScanner.ScannedFile", true);
                object file = Activator.CreateInstance(scannedType, new[] { Enum.Parse(fileType, "File") });
                scannedType.GetField("Name").SetValue(file, name);
                scannedType.GetField("FileModTimeStamp").SetValue(file, -1L);
                Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
                Delegate workerStart = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true),
                    _core.GetType("RomVaultCore.Scanner.FileScanning", true).GetMethod("ScanFiles"));
                object worker = Activator.CreateInstance(workerType, new object[] { workerStart });
                workerType.GetField("wReport").SetValue(worker, Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerReport", true),
                    typeof(Program).GetMethod(nameof(RecordProgress), BindingFlags.Static | BindingFlags.NonPublic)));
                WorkerErrors.Clear();
                object[] args = { file, chdDirectory, Enum.Parse(_core.GetType("RomVaultCore.EScanLevel", true), "Level2"), worker, false };
                _core.GetType("RomVaultCore.Scanner.Populate", true).GetMethod("FromAFile").Invoke(null, args);
                Assert(WorkerErrors.Count == 0 && !(bool)args[4], name + " 扫描时报错：" + string.Join("; ", WorkerErrors));
                long flags = Convert.ToInt64(scannedType.GetField("StatusFlags").GetValue(file));
                bool headerSha1 = (flags & (1L << 16)) != 0;
                bool verifiedSha1 = (flags & (1L << 24)) != 0;
                Assert(headerSha1 && verifiedSha1 == (name == "2048.chd"), name + " CHD 头部或深度校验标志错误");
                Console.WriteLine(name + " 扫描：头部 SHA1=" + headerSha1 + "，已验证=" + verifiedSha1);
            }
        }
    }

    private static void TestFullDat(string fixture)
    {
        string directory = Path.Combine(_testDirectory, "FBNeo-full");
        Directory.CreateDirectory(directory);
        foreach (string relative in new[] { @"DatRoot\fbneo-full.dat", @"RomRoot\1941.zip", "real-manifest.json" })
        {
            string target = Path.Combine(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(fixture, relative), target);
        }
        Directory.CreateDirectory(Path.Combine(directory, "ToSort"));
        Directory.SetCurrentDirectory(directory);
        CultureInfo ui = CultureInfo.GetCultureInfo("zh-Hans");
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        Thread.CurrentThread.CurrentUICulture = ui;
        _core.GetType("RomVaultCore.CoreText", true).GetProperty("UICulture").SetValue(null, ui);
        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object[] defaultsArgs = { null };
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, defaultsArgs);
        Assert(string.IsNullOrEmpty((string)defaultsArgs[0]), "完整 DAT 默认配置产生意外错误");
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _core.GetType("RomVaultCore.RepairStatus", true).GetMethod("InitStatusCheck").Invoke(null, null);
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { null });
        var timer = System.Diagnostics.Stopwatch.StartNew();
        RunWorker(_core.GetType("RomVaultCore.ReadDat.DatUpdate", true).GetMethod("UpdateDat"));
        string imported = Counts();
        string[] importedCounts = imported.Split('|');
        Assert(importedCounts[0] == "0" && int.Parse(importedCounts[1], CultureInfo.InvariantCulture) > 19 && importedCounts[2] == "0",
            "完整 DAT 导入统计错误：" + imported);
        Type scanner = _core.GetType("RomVaultCore.Scanner.FileScanning", true);
        scanner.GetField("EScanLevel").SetValue(null, Enum.Parse(_core.GetType("RomVaultCore.EScanLevel", true), "Level2"));
        RunWorker(scanner.GetMethod("ScanFiles"));
        timer.Stop();
        string scanned = Counts();
        string[] scannedCounts = scanned.Split('|');
        Assert(scannedCounts[0] == "19" && int.Parse(scannedCounts[1], CultureInfo.InvariantCulture) == int.Parse(importedCounts[1], CultureInfo.InvariantCulture) - 19 && scannedCounts[2] == "0",
            "完整 DAT 扫描统计错误：" + scanned);
        object archive = FindNamedNode(Root(), "1941.zip");
        Assert(archive != null, "完整 DAT 中找不到 1941.zip；统计：" + Counts());
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText("real-manifest.json"));
        int count = 0;
        foreach (JsonProperty entry in manifest.RootElement.GetProperty("members").EnumerateObject())
        {
            object node = FindDatFile(archive, entry.Name);
            Assert(node != null, "完整 DAT 中找不到 1941 成员：" + entry.Name);
            Type type = node.GetType();
            Assert(type.GetProperty("RepStatus").GetValue(node).ToString() == "Correct", "完整 DAT 中的成员状态错误：" + entry.Name);
            Assert(Convert.ToUInt64(type.GetField("Size").GetValue(node)) == entry.Value.GetProperty("size").GetUInt64(), "完整 DAT 中的成员大小错误：" + entry.Name);
            Assert(Hash(node, "CRC").Equals(entry.Value.GetProperty("crc").GetString(), StringComparison.OrdinalIgnoreCase), "完整 DAT 中的成员 CRC 错误：" + entry.Name);
            count++;
        }
        Assert(count == 19, "完整 DAT 的 1941 成员数错误");
        Console.WriteLine("完整 FBNeo DAT：导入 " + imported + "，扫描 " + scanned + "，1941 的 19 个成员正确；用时 " + timer.ElapsedMilliseconds + " 毫秒");
    }

    private static object FindNamedNode(object node, string name)
    {
        Type type = node.GetType();
        if (string.Equals((string)type.GetField("Name").GetValue(node), name, StringComparison.OrdinalIgnoreCase))
            return node;
        int count = (int)type.GetProperty("ChildCount").GetValue(node);
        for (int i = 0; i < count; i++)
        {
            object result = FindNamedNode(type.GetMethod("Child").Invoke(node, new object[] { i }), name);
            if (result != null) return result;
        }
        return null;
    }

    private static void RunWorker(MethodInfo method, bool expectFinished = true, bool allowErrors = false)
    {
        Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
        Delegate start = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true), method);
        object worker = Activator.CreateInstance(workerType, new object[] { start });
        Delegate report = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerReport", true),
            typeof(Program).GetMethod(nameof(RecordProgress), BindingFlags.Static | BindingFlags.NonPublic));
        workerType.GetField("wReport").SetValue(worker, report);
        ProgressMessages.Clear();
        WorkerErrors.Clear();
        WorkerErrorFiles.Clear();
        workerType.GetMethod("Start").Invoke(worker, null);
        if (expectFinished)
            Assert((bool)workerType.GetField("Finished").GetValue(worker), method.Name + " 未完成");
        if (!allowErrors)
            Assert(WorkerErrors.Count == 0, method.Name + " 报错：" + string.Join("; ", WorkerErrors));
    }

    private static void TestCancelFind(MethodInfo method, string language)
    {
        Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
        Delegate start = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true), method);
        _cancelWorker = Activator.CreateInstance(workerType, new object[] { start });
        Delegate report = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerReport", true),
            typeof(Program).GetMethod(nameof(RecordAndCancel), BindingFlags.Static | BindingFlags.NonPublic));
        workerType.GetField("wReport").SetValue(_cancelWorker, report);
        ProgressMessages.Clear();
        WorkerErrors.Clear();
        try
        {
            workerType.GetMethod("Start").Invoke(_cancelWorker, null);
            Assert((bool)workerType.GetField("Finished").GetValue(_cancelWorker), language + " 取消后未结束");
            Assert(ProgressMessages.Contains(language == "zh-Hans" ? "已取消" : "Cancelled"), language + " 缺少取消提示");
            Assert(WorkerErrors.Count == 0, language + " 取消时产生错误：" + string.Join("; ", WorkerErrors));
        }
        finally
        {
            _cancelWorker = null;
        }
    }

    private static void TestCancelScan(MethodInfo method, string language)
    {
        Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
        Delegate start = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true), method);
        _cancelWorker = Activator.CreateInstance(workerType, new object[] { start });
        Delegate report = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerReport", true),
            typeof(Program).GetMethod(nameof(RecordAndCancel), BindingFlags.Static | BindingFlags.NonPublic));
        workerType.GetField("wReport").SetValue(_cancelWorker, report);
        ProgressMessages.Clear();
        WorkerErrors.Clear();
        try
        {
            workerType.GetMethod("Start").Invoke(_cancelWorker, null);
            Assert((bool)workerType.GetField("Finished").GetValue(_cancelWorker) &&
                (bool)workerType.GetField("CancellationPending").GetValue(_cancelWorker), language + " 取消扫描后工作线程状态错误");
            Assert(WorkerErrors.Count == 0, language + " 取消扫描时产生错误：" + string.Join("; ", WorkerErrors));
            Console.WriteLine(language + "：扫描取消后最后提示为 " + ProgressMessages[ProgressMessages.Count - 1]);
        }
        finally
        {
            _cancelWorker = null;
        }
    }

    private static void RecordAndCancel(object value)
    {
        RecordProgress(value);
        if (value != null && value.GetType().FullName == "RomVaultCore.bgwText" && _cancelWorker != null)
            _cancelWorker.GetType().GetMethod("Cancel").Invoke(_cancelWorker, null);
    }

    private static string TestRepair(string language, string directory, object settings)
    {
        string isolatedRoot = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Assert(isolatedRoot.StartsWith(_testDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "修复测试目录不在隔离区内");
        AssertTreePaths(Root(), isolatedRoot, true);
        foreach (string field in new[] { "DatRoot", "CacheFile" })
            Assert(Path.GetFullPath((string)_settingsType.GetField(field).GetValue(settings)).StartsWith(isolatedRoot, StringComparison.OrdinalIgnoreCase), "配置路径不在隔离区内：" + field);
        _settingsType.GetField("DoNotReportFeedback").SetValue(settings, true);
        RunWorker(_core.GetType("RomVaultCore.FixFile.Fix", true).GetMethod("PerformFixes"), false);
        string completed = language == "zh-Hans" ? "完成" : "Complete";
        Assert(ProgressMessages.Contains(completed), language + " 修复未正常完成：" + string.Join(", ", ProgressMessages));
        Assert(Counts() == "2|1|1", language + " 修复后计数错误：" + Counts());
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "synthetic-manifest.json")));
        JsonElement expected = manifest.RootElement.GetProperty("expected");
        AssertZipSha(Path.Combine(directory, "RomRoot", "Synthetic", "missing.zip"), "missing.bin",
            expected.GetProperty("missing").GetProperty("sha1").GetString());
        AssertZipSha(Path.Combine(directory, "RomRoot", "Synthetic", "present.zip"), "present.bin",
            expected.GetProperty("present").GetProperty("sha1").GetString());
        AssertZipSha(Path.Combine(directory, "ToSort", "Synthetic", "damaged.zip"), "damaged.bin",
            manifest.RootElement.GetProperty("damaged_actual").GetProperty("sha1").GetString());
        Assert(!File.Exists(Path.Combine(directory, "RomRoot", "Synthetic", "damaged.zip")), language + " 错误内容未从原目录移走");
        Assert(!File.Exists(Path.Combine(directory, "ToSort", "alternate-name.bin")), language + " 修复来源未按预期移动");
        Type scanner = _core.GetType("RomVaultCore.Scanner.FileScanning", true);
        RunWorker(scanner.GetMethod("ScanFiles"));
        Assert(Counts() == "2|1|1", language + " 修复后重扫计数错误：" + Counts());
        Console.WriteLine(language + "：修复后 2 项正确、1 项缺失，修复内容与移出的错误内容均已校验");
        return TreeSnapshot();
    }

    private static void AssertZipSha(string archivePath, string filename, string expected)
    {
        Assert(File.Exists(archivePath), "找不到 ZIP：" + archivePath);
        using ZipArchive archive = ZipFile.OpenRead(archivePath);
        ZipArchiveEntry entry = archive.GetEntry(filename);
        Assert(entry != null && archive.Entries.Count == 1, "ZIP 成员错误：" + archivePath);
        using Stream content = entry.Open();
        using SHA1 sha1 = SHA1.Create();
        string actual = BitConverter.ToString(sha1.ComputeHash(content)).Replace("-", "");
        Assert(actual.Equals(expected, StringComparison.OrdinalIgnoreCase), "ZIP 内文件内容不匹配：" + archivePath);
    }

    private static void AssertTreePaths(object node, string isolatedRoot, bool isRoot)
    {
        Type type = node.GetType();
        if (!isRoot)
        {
            string fullName = (string)type.GetProperty("FullName").GetValue(node);
            Assert(Path.GetFullPath(fullName).StartsWith(isolatedRoot, StringComparison.OrdinalIgnoreCase), "文件树路径不在隔离区内：" + fullName);
        }
        int count = (int)type.GetProperty("ChildCount").GetValue(node);
        for (int i = 0; i < count; i++)
            AssertTreePaths(type.GetMethod("Child").Invoke(node, new object[] { i }), isolatedRoot, false);
    }

    private static object Root()
    {
        return _core.GetType("RomVaultCore.RvDB.DB", true).GetField("DirRoot").GetValue(null);
    }

    private static string Counts()
    {
        object root = Root();
        object status = root.GetType().GetField("DirStatus").GetValue(root);
        Type type = status.GetType();
        return string.Join("|", type.GetMethod("CountCorrect").Invoke(status, null),
            type.GetMethod("CountMissing").Invoke(status, new object[] { false }),
            type.GetMethod("CountInToSort").Invoke(status, null));
    }

    private static string TreeSnapshot()
    {
        List<string> entries = new List<string>();
        AppendNode(entries, Root(), "");
        return string.Join("\n", entries);
    }

    private static void AppendNode(List<string> entries, object node, string parent)
    {
        Type type = node.GetType();
        string path = parent + "/" + type.GetField("Name").GetValue(node);
        entries.Add(string.Join("|", path, type.GetProperty("DatStatus").GetValue(node),
            type.GetProperty("GotStatus").GetValue(node), type.GetProperty("RepStatus").GetValue(node),
            type.GetField("Size").GetValue(node), Hash(node, "CRC"), Hash(node, "SHA1"), Hash(node, "MD5")));
        int count = (int)type.GetProperty("ChildCount").GetValue(node);
        for (int i = 0; i < count; i++)
            AppendNode(entries, type.GetMethod("Child").Invoke(node, new object[] { i }), path);
    }

    private static string Hash(object node, string field)
    {
        return node.GetType().GetField(field).GetValue(node) is byte[] bytes
            ? BitConverter.ToString(bytes).Replace("-", "") : "";
    }

    private static void AssertDatHashes()
    {
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText("synthetic-manifest.json"));
        foreach (string name in new[] { "present", "missing", "damaged" })
        {
            object node = FindDatFile(Root(), name + ".bin");
            Assert(node != null, "找不到 DAT 文件 " + name);
            JsonElement expected = manifest.RootElement.GetProperty("expected").GetProperty(name);
            Assert(Convert.ToUInt64(node.GetType().GetField("Size").GetValue(node)) == expected.GetProperty("size").GetUInt64(), name + " 文件大小错误");
            foreach (string hash in new[] { "CRC", "SHA1", "MD5" })
                Assert(Hash(node, hash).Equals(expected.GetProperty(hash.ToLowerInvariant()).GetString(), StringComparison.OrdinalIgnoreCase), name + " " + hash + " 不一致");
        }
    }

    private static object FindDatFile(object node, string name)
    {
        Type type = node.GetType();
        if ((string)type.GetField("Name").GetValue(node) == name && type.GetProperty("DatStatus").GetValue(node).ToString() == "InDatCollect")
            return node;
        int count = (int)type.GetProperty("ChildCount").GetValue(node);
        for (int i = 0; i < count; i++)
        {
            object result = FindDatFile(type.GetMethod("Child").Invoke(node, new object[] { i }), name);
            if (result != null) return result;
        }
        return null;
    }

    private static void RecordProgress(object value)
    {
        if (value != null && value.GetType().FullName == "RomVaultCore.bgwText")
            ProgressMessages.Add((string)value.GetType().GetProperty("Text").GetValue(value));
        if (value != null && value.GetType().FullName == "RomVaultCore.bgwShowError")
        {
            WorkerErrors.Add((string)value.GetType().GetProperty("error").GetValue(value));
            WorkerErrorFiles.Add((string)value.GetType().GetProperty("filename").GetValue(value));
        }
        if (value != null && value.GetType().FullName == "RomVaultCore.bgwShowFixError")
            WorkerErrors.Add((string)value.GetType().GetProperty("FixError").GetValue(value));
    }

    private static void RecordError(string message) => WorkerErrors.Add(message);
    private static void RecordDialog(string text, string caption) => WorkerErrors.Add(caption + ": " + text);
    private static void RecordDiagnostic(string message, int major, int minor, int build) => SentDiagnostics.Add(message);

    private static T Find<T>(Control parent, string name) where T : Control
    {
        Control[] found = parent.Controls.Find(name, true);
        Assert(found.Length == 1 && found[0] is T, "找不到控件 " + name);
        return (T)found[0];
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}

public class SamCloseProxy : DispatchProxy
{
    public bool FailClose;
    public int CloseCalls;
    public int CleanupCalls;

    protected override object Invoke(MethodInfo targetMethod, object[] args)
    {
        if (targetMethod.Name == "ZipFileClose")
        {
            CloseCalls++;
            if (FailClose)
                throw new IOException("模拟归档关闭失败");
            return null;
        }
        if (targetMethod.Name == "ZipFileCloseFailed")
        {
            CleanupCalls++;
            return null;
        }
        throw new InvalidOperationException("未预期的归档调用：" + targetMethod.Name);
    }
}
