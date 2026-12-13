/******************************************************
 *     ROMVault3 is written by Gordon J.              *
 *     Contact gordon@romvault.com                    *
 *     Copyright 2026                                 *
 ******************************************************/

using RomVaultCore;
using System;
using System.Windows.Forms;

namespace ROMVault
{
    public partial class FrmShowError : Form
    {
        private static readonly System.ComponentModel.ComponentResourceManager UiStrings = new System.ComponentModel.ComponentResourceManager(typeof(FrmShowError));

        public FrmShowError()
        {
            InitializeComponent();
            Text = UiStrings.GetString("WindowTitle");
            button1.Text = UiStrings.GetString("ExitButton");
            label1.Text = UiStrings.GetString("SendingReport");
            if (Settings.rvSettings.DoNotReportFeedback)
                label1.Text = UiStrings.GetString("ReportDisabled");
        }

        public void settype(string s)
        {
            textBox1.Text = s;
        }

        private void button1_Click(object sender, EventArgs e)
        {
            Environment.Exit(0);
        }
    }
}
