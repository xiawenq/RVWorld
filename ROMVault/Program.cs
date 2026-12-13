using Extensions;
using RomVaultCore;
using RomVaultCore.FixFile.FixAZipCore;
using RomVaultCore.RvDB;
using RomVaultCore.Utils;
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using TrrntZipUICore;

namespace ROMVault
{
    internal static class Program
    {
        private static readonly System.ComponentModel.ComponentResourceManager UiStrings = new System.ComponentModel.ComponentResourceManager(typeof(Program));
        private static readonly Version Version = Assembly.GetEntryAssembly().GetName().Version;
        public static string strVersion;

        public static FrmMain frmMain;

        private static Mutex mutex = null;

        [STAThread]
        private static void Main(string[] args)
        {
            strVersion = $"{Version.Major}.{Version.Minor}.{Version.Build}";
            if (Version.Revision > 0)
                strVersion += $" WIP{Version.Revision}";

            Application.SetCompatibleTextRenderingDefault(false);
#if NET10_0 || NET11_0
            Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
            Application.SetDefaultFont(new Font(new FontFamily("Microsoft Sans Serif"), 8.25f));
#endif

            Settings.readSettings += ExtHelper.readSettings;
            Settings.writeSettings += ExtHelper.writeSettings;

            Settings.checkdirs();
            Settings.rvSettings = new Settings();
            Settings.rvSettings = Settings.SetDefaultsWithDiagnostics(out SettingsDiagnostics diagnostics);

            // 旧配置和不支持的语言回退到英文，保留系统的数字、日期和排序规则。
            CultureInfo ui = GetUiCulture(Settings.rvSettings.UILanguage);
            CultureInfo.DefaultThreadCurrentUICulture = ui;
            Thread.CurrentThread.CurrentUICulture = ui;
            CoreText.UICulture = ui;

            if (diagnostics.HasDuplicates)
                MessageBox.Show(FormatSettingsDiagnostics(diagnostics), UiStrings.GetString("SettingsErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);


            if (args.Length == 1 && args[0] == "sam")
            {
                TzipSettings.outDir = "config";
                FrmTrrntzip frmTrrntzip = new FrmTrrntzip();
                frmTrrntzip.Text = $"SAM-UI ({strVersion})";
                if (Settings.rvSettings.Darkness)
                    Dark.dark.SetColors(frmTrrntzip);
                Application.Run(frmTrrntzip);
                return;
            }

            ReportError.ErrorForm += ShowErrorForm;
            ReportError.Dialog += ShowDialog;
            ReportError.SendErrorMessageExternalLink += ExtHelper.SendErrorMessage;
            RvFile.sendMIA += MIA.SendMIAFound;
            RomVaultCore.ReadDat.DatUpdate.UpdateMIAExternal += MIA.UpdateMIA;
#if NET10_0 || NET11_0
            string appName = Environment.ProcessPath;
#else
            string appName = Assembly.GetEntryAssembly().Location;
#endif
            appName = Path.GetDirectoryName(appName);
            appName = appName.Replace("\\", "_");
            appName = appName.Replace("/", "_");
            appName = appName.Replace(":", "_");
            appName = appName.Replace(".", "_");

            mutex = new Mutex(true, appName, out bool createdNew);
            if (!createdNew)
            {
                MessageBox.Show(UiStrings.GetString("AlreadyRunning"), UiStrings.GetString("AlreadyRunningTitle"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            ExtHelper.StartUpChecks(Version);


            Dark.dark.darkEnabled = Settings.rvSettings.Darkness;

            if (!Settings.rvSettings.Darkness)
            {
                Application.EnableVisualStyles();
            }
#if !DEBUG
            Application.ThreadException += ReportError.UnhandledExceptionHandler;
#endif

            FrmSplashScreen progress = new FrmSplashScreen();
            progress.ShowDialog();
            progress.Dispose();


            FindSourceFile.SetFixOrderSettings();

            RootDirsCreate.CheckDatRoot();
            RootDirsCreate.CheckRomRoot();
            RootDirsCreate.CheckToSort();

            frmMain = new FrmMain();
            Application.Run(frmMain);

            RomVaultCore.ReportError.Close();
        }

        internal static CultureInfo GetUiCulture(string language)
        {
            return CultureInfo.GetCultureInfo(language == "zh-Hans" ? "zh-Hans" : "en");
        }

        internal static string FormatSettingsDiagnostics(SettingsDiagnostics diagnostics)
        {
            if (!diagnostics.HasDuplicates)
                return "";
            string message = UiStrings.GetString("DuplicateIntro") + "\n\n";
            if (diagnostics.HasDatDuplicates)
                message += UiStrings.GetString("DuplicateDatRules") + "\n" + string.Join("\n", diagnostics.DuplicateDatRules) + "\n\n\n";
            if (diagnostics.HasDirDuplicates)
                message += UiStrings.GetString("DuplicateDirMappings") + "\n" + string.Join("\n", diagnostics.DuplicateDirMappings) + "\n\n\n";
            return message + UiStrings.GetString("DuplicateHelp");
        }

        public static void ShowErrorForm(string message)
        {
            FrmShowError fshow = new FrmShowError();
            fshow.settype(message);
            fshow.ShowDialog();
        }

        public static void ShowDialog(string text, string caption)
        {
            MessageBox.Show(text, caption, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
        }
    }
}
