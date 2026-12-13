using RomVaultCore.RvDB;
using System.Text;
using System.Windows.Forms;

namespace ROMVault
{
    public partial class FrmRomInfo : Form
    {
        private static readonly System.ComponentModel.ComponentResourceManager UiStrings = new System.ComponentModel.ComponentResourceManager(typeof(FrmRomInfo));

        public FrmRomInfo()
        {
            InitializeComponent();
            Text = UiStrings.GetString("WindowTitle");
        }

        public bool SetRom(RvFile tFile)
        {
            if (tFile.FileGroup == null)
                return false;

            StringBuilder sb = new StringBuilder();

            foreach(var v in tFile.FileGroup.Files)
            {
                string status = v.GotStatus.ToString();
                sb.AppendLine((UiStrings.GetString(status) ?? status) + " | " + v.FullName);
            }
            textBox1.Text = sb.ToString();
            return true;
        }
    }
}
