using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Serialization;

internal static class Program
{
    private static Assembly _app;
    private static Assembly _core;
    private static Type _settingsType;
    private static string _appDirectory;
    private static string _testDirectory;
    private static readonly List<string> ProgressMessages = new List<string>();

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length != 2)
                throw new ArgumentException("参数：RomVault 构建目录、独立测试输出目录");

            _appDirectory = Path.GetFullPath(args[0]);
            _testDirectory = Path.Combine(Path.GetFullPath(args[1]), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_testDirectory);
            AssemblyLoadContext.Default.Resolving += ResolveAssembly;
            _core = Assembly.LoadFrom(Path.Combine(_appDirectory, "RomVaultCore.dll"));
            _app = Assembly.LoadFrom(Path.Combine(_appDirectory, "ROMVault38.dll"));
            _settingsType = _core.GetType("RomVaultCore.Settings", true);
            Application.SetCompatibleTextRenderingDefault(false);

            TestOldConfig();
            TestCoreDefaultLanguage();
            string english = TestLanguage("en", "Set DAT Rules", "Uncompressed", "Update DATs");
            string chinese = TestLanguage("zh-Hans", "设置 DAT 规则", "不压缩", "更新 DAT");
            string fallback = TestLanguage("fr-FR", "Set DAT Rules", "Uncompressed", "Update DATs");
            Assert(english == chinese && english == fallback, "不同语言保存的规则值不一致");
            Console.WriteLine("通过：旧配置、资源回退、扫描进度、界面选项、按钮状态和规则持久化");
            Console.WriteLine("独立测试数据：" + _testDirectory);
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

    private static void TestCoreDefaultLanguage()
    {
        CultureInfo previous = Thread.CurrentThread.CurrentUICulture;
        Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hans");
        Type coreText = _core.GetType("RomVaultCore.CoreText", true);
        string value = (string)coreText.GetMethod("Get").Invoke(null, new object[] { "ScanDats" });
        Assert(value == "Scanning Dats", "核心默认语言应保持英文");
        Thread.CurrentThread.CurrentUICulture = previous;
    }

    private static string TestLanguage(string language, string expectedTitle, string expectedFirstOption, string expectedButton)
    {
        string workingDirectory = Path.Combine(_testDirectory, language);
        Directory.CreateDirectory(workingDirectory);
        Directory.SetCurrentDirectory(workingDirectory);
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

        _settingsType.GetMethod("checkdirs").Invoke(null, null);
        object[] defaultsArgs = { null };
        object settings = _settingsType.GetMethod("SetDefaults").Invoke(null, defaultsArgs);
        Assert(string.IsNullOrEmpty((string)defaultsArgs[0]), "默认配置产生意外错误");
        _settingsType.GetField("rvSettings").SetValue(null, settings);
        _core.GetType("RomVaultCore.RepairStatus", true).GetMethod("InitStatusCheck").Invoke(null, null);
        _core.GetType("RomVaultCore.RvDB.DB", true).GetMethod("Read").Invoke(null, new object[] { null });

        Directory.CreateDirectory("RomRoot");
        Directory.CreateDirectory("ToSort");
        Type scanType = _core.GetType("RomVaultCore.Scanner.FileScanning", true);
        Type workerType = _core.GetType("RomVaultCore.ThreadWorker", true);
        Delegate scan = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerStart", true), scanType.GetMethod("ScanFiles"));
        object worker = Activator.CreateInstance(workerType, new object[] { scan });
        Delegate report = Delegate.CreateDelegate(_core.GetType("RomVaultCore.WorkerReport", true),
            typeof(Program).GetMethod(nameof(RecordProgress), BindingFlags.Static | BindingFlags.NonPublic));
        workerType.GetField("wReport").SetValue(worker, report);
        ProgressMessages.Clear();
        workerType.GetMethod("Start").Invoke(worker, null);
        string completed = language == "zh-Hans" ? "文件扫描完成" : "File Scan Complete";
        Assert(ProgressMessages.Contains(completed), language + " 扫描完成提示错误");

        using (Form parent = new Form())
        {
            Type progressType = _app.GetType("ROMVault.FrmProgressWindow", true);
            string title = language == "zh-Hans" ? "正在扫描目录" : "Scanning Dirs";
            using (Form progress = (Form)Activator.CreateInstance(progressType, new object[] { parent, title, scan, null }))
            {
                Button cancel = Find<Button>(progress, "cancelButton");
                Assert(cancel.Text == (language == "zh-Hans" ? "取消" : "Cancel"), language + " 取消按钮错误");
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

    private static void RecordProgress(object value)
    {
        if (value != null && value.GetType().FullName == "RomVaultCore.bgwText")
            ProgressMessages.Add((string)value.GetType().GetProperty("Text").GetValue(value));
    }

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
