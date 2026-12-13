/******************************************************
 *     ROMVault3 is written by Gordon J.              *
 *     Contact gordon@romvault.com                    *
 *     Copyright 2026                                 *
 ******************************************************/

using Extensions;
using RomVaultCore;
using RomVaultCore.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Forms;

namespace ROMVault
{
    public partial class FrmSettings : Form
    {
        private static readonly ComponentResourceManager UiStrings = new ComponentResourceManager(typeof(FrmSettings));
        private readonly Func<string, bool> _validateDatVaultKey;

        public FrmSettings() : this(ExtHelper.ValidateKey)
        {
        }

        internal FrmSettings(Func<string, bool> validateDatVaultKey)
        {
            _validateDatVaultKey = validateDatVaultKey ?? throw new ArgumentNullException(nameof(validateDatVaultKey));
            InitializeComponent();
            cboLanguage.Items.AddRange(new object[] { "English", "简体中文" });

            cboFixLevel.Items.Clear();
            cboFixLevel.Items.Add(UiStrings.GetString("Fix1"));
            cboFixLevel.Items.Add(UiStrings.GetString("Fix2"));
            cboFixLevel.Items.Add(UiStrings.GetString("Fix3"));

            cboCores.Items.Add(UiStrings.GetString("Auto"));
            for (int i = 1; i <= 64; i++)
                cboCores.Items.Add(i.ToString());

            cbo7zStruct.Items.Add(UiStrings.GetString("LzmaSolid"));
            cbo7zStruct.Items.Add(UiStrings.GetString("LzmaSeparate"));
            cbo7zStruct.Items.Add(UiStrings.GetString("ZstdSolid"));
            cbo7zStruct.Items.Add(UiStrings.GetString("ZstdSeparate"));

            if (Settings.rvSettings.Darkness)
                Dark.dark.SetColors(this);

            txtDATVaultKey.BorderStyle = BorderStyle.FixedSingle;
        }

        int previousMIADays = 0;
        public bool MIADaysChanged = false;
        public bool previousShowNewMIA = false;
        public bool previousEnableNewMIA = false;

        private void FrmConfigLoad(object sender, EventArgs e)
        {
            lblDATRoot.Text = Settings.rvSettings.DatRoot;
            cboFixLevel.SelectedIndex = (int)Settings.rvSettings.FixLevel;

            textBox1.Text = "";
            foreach (string file in Settings.rvSettings.IgnoreFiles)
            {
                textBox1.Text += file + Environment.NewLine;
            }
            chkSendFoundMIA.Checked = Settings.rvSettings.MIACallback;
            chkSendFoundMIAAnon.Checked = Settings.rvSettings.MIAAnon;

            chkDetailedReporting.Checked = Settings.rvSettings.DetailedFixReporting;
            chkDoubleCheckDelete.Checked = Settings.rvSettings.DoubleCheckDelete;
            chkCacheSaveTimer.Checked = Settings.rvSettings.CacheSaveTimerEnabled;
            upTime.Value = Settings.rvSettings.CacheSaveTimePeriod;
            chkDebugLogs.Checked = Settings.rvSettings.DebugLogsEnabled;
            chkDeleteOldCueFiles.Checked = Settings.rvSettings.DeleteOldCueFiles;
            cboCores.SelectedIndex = Settings.rvSettings.zstdCompCount >= cboCores.Items.Count ? 0 : Settings.rvSettings.zstdCompCount;
            cbo7zStruct.SelectedIndex = Settings.rvSettings.sevenZDefaultStruct;
            chkDarkMode.Checked = Settings.rvSettings.Darkness;
            cboLanguage.SelectedIndex = Settings.rvSettings.UILanguage == "zh-Hans" ? 1 : 0;
            chkDoNotReportFeedback.Checked = Settings.rvSettings.DoNotReportFeedback;

            upMIADays.Value = Settings.rvSettings.MIADays;
            chkShowNewMIA.Checked = Settings.rvSettings.ShowNewMIA;

            previousMIADays = Settings.rvSettings.MIADays;
            previousShowNewMIA = Settings.rvSettings.ShowNewMIA;

            txtDATVaultKey.Text = Settings.rvSettings.DATUpdateKey;

        }

        private void BtnCancelClick(object sender, EventArgs e)
        {
            Close();
        }

        private void BtnOkClick(object sender, EventArgs e)
        {
            Settings.rvSettings.DatRoot = lblDATRoot.Text;
            Settings.rvSettings.FixLevel = (EFixLevel)cboFixLevel.SelectedIndex;
            string strtxt = textBox1.Text;
            strtxt = strtxt.Replace("\r", "");
            string[] strsplit = strtxt.Split('\n');

            Settings.rvSettings.IgnoreFiles = new List<string>(strsplit);
            for (int i = 0; i < Settings.rvSettings.IgnoreFiles.Count; i++)
            {
                Settings.rvSettings.IgnoreFiles[i] = Settings.rvSettings.IgnoreFiles[i].Trim();
                if (string.IsNullOrEmpty(Settings.rvSettings.IgnoreFiles[i]))
                {
                    Settings.rvSettings.IgnoreFiles.RemoveAt(i);
                    i--;
                }
            }
            Settings.rvSettings.SetRegExRules();

            Settings.rvSettings.DetailedFixReporting = chkDetailedReporting.Checked;
            Settings.rvSettings.DoubleCheckDelete = chkDoubleCheckDelete.Checked;
            Settings.rvSettings.DebugLogsEnabled = chkDebugLogs.Checked;
            Settings.rvSettings.CacheSaveTimerEnabled = chkCacheSaveTimer.Checked;
            Settings.rvSettings.CacheSaveTimePeriod = (int)upTime.Value;

            Settings.rvSettings.MIACallback = chkSendFoundMIA.Checked;
            Settings.rvSettings.MIAAnon = chkSendFoundMIAAnon.Checked;
            Settings.rvSettings.DeleteOldCueFiles = chkDeleteOldCueFiles.Checked;

            Settings.rvSettings.zstdCompCount = cboCores.SelectedIndex;

            Settings.rvSettings.sevenZDefaultStruct = cbo7zStruct.SelectedIndex;
            Settings.rvSettings.Darkness = chkDarkMode.Checked;
            Settings.rvSettings.UILanguage = cboLanguage.SelectedIndex == 1 ? "zh-Hans" : "en";

            Settings.rvSettings.DoNotReportFeedback = chkDoNotReportFeedback.Checked;

            Settings.rvSettings.MIADays = (int)upMIADays.Value;
            Settings.rvSettings.ShowNewMIA = chkShowNewMIA.Checked;

            Settings.rvSettings.DATUpdateKey = txtDATVaultKey.Text;

            Settings.WriteConfig();

            MIADaysChanged = Settings.rvSettings.MIADays != previousMIADays;

            Close();
        }

        private void BtnDatClick(object sender, EventArgs e)
        {
            FolderBrowserDialog browse = new FolderBrowserDialog
            {
                ShowNewFolderButton = true,
                Description = UiStrings.GetString("SelectDatRoot"),
                RootFolder = Environment.SpecialFolder.MyComputer,
                SelectedPath = Settings.rvSettings.DatRoot
            };

            if (browse.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            lblDATRoot.Text = RelativePath.MakeRelative(AppDomain.CurrentDomain.BaseDirectory, browse.SelectedPath);
        }

        private void chkSendFoundMIA_CheckedChanged(object sender, EventArgs e)
        {
            chkSendFoundMIAAnon.Enabled = chkSendFoundMIA.Checked;
        }

        private void picEye_Click(object sender, EventArgs e)
        {
            txtDATVaultKey.PasswordChar = txtDATVaultKey.PasswordChar > 0 ? (char)0 : '*';
        }

        private void btnValidate_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtDATVaultKey.Text))
            {
                MessageBox.Show(UiStrings.GetString("MissingKey"), UiStrings.GetString("KeyTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool res;
            try
            {
                res = _validateDatVaultKey(txtDATVaultKey.Text);
            }
            catch (NotSupportedException)
            {
                MessageBox.Show(UiStrings.GetString("KeyValidationUnavailable"), UiStrings.GetString("KeyTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            MessageBox.Show(UiStrings.GetString(res ? "KeyValid" : "KeyInvalid"), UiStrings.GetString("KeyTitle"), MessageBoxButtons.OK, res ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        }


    }
}
