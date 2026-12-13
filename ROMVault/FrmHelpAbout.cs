/******************************************************
 *     ROMVault3 is written by Gordon J.              *
 *     Contact gordon@romvault.com                    *
 *     Copyright 2026                                 *
 ******************************************************/

using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace ROMVault
{
    public partial class FrmHelpAbout : Form
    {
        private static readonly System.ComponentModel.ComponentResourceManager UiStrings = new System.ComponentModel.ComponentResourceManager(typeof(FrmHelpAbout));

        public FrmHelpAbout()
        {
            InitializeComponent();
            Text = string.Format(UiStrings.GetString("WindowTitle"), Program.strVersion, Application.StartupPath);
            lblVersion.Text = string.Format(UiStrings.GetString("VersionLabel"), Program.strVersion);
        }

        private void label1_Click(object sender, EventArgs e)
        {
            try { Process.Start("http://www.romvault.com/"); } catch { }
        }

        private void pictureBox2_Click(object sender, EventArgs e)
        {
            try { Process.Start("http://paypal.me/romvault"); } catch { }
        }

    }
}
