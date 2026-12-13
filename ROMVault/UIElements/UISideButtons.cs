using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ROMVault.UIElements
{
    public partial class UISideButtons : UserControl
    {
        private static readonly System.ComponentModel.ComponentResourceManager UiStrings = new System.ComponentModel.ComponentResourceManager(typeof(UISideButtons));
        private readonly Dictionary<Button, Bitmap> _localizedImages = new Dictionary<Button, Bitmap>();

        public event MouseEventHandler BtnUpdateDats_MouseUp;
        public event MouseEventHandler BtnScanRoms_MouseUp;
        public event MouseEventHandler BtnFindFixes_MouseUp;
        public event MouseEventHandler BtnFixFiles_MouseUp;
        public event MouseEventHandler BtnReport_MouseUp;

        public event MouseEventHandler BtnDefault1_MouseUp;
        public event MouseEventHandler BtnDefault2_MouseUp;
        public event MouseEventHandler BtnDefault3_MouseUp;
        public event MouseEventHandler BtnDefault4_MouseUp;

        public UISideButtons()
        {
            InitializeComponent();

            SetButtonsPos();

            SetActionImages(true);

            btnDefault1.BackgroundImage = rvImages.GetBitmap("default1");
            btnDefault2.BackgroundImage = rvImages.GetBitmap("default2");
            btnDefault3.BackgroundImage = rvImages.GetBitmap("default3");
            btnDefault4.BackgroundImage = rvImages.GetBitmap("default4");


            tooltip.SetToolTip(btnDefault1, UiStrings.GetString("TreePresetTip"));
            tooltip.SetToolTip(btnDefault2, UiStrings.GetString("TreePresetTip"));
            tooltip.SetToolTip(btnDefault3, UiStrings.GetString("TreePresetTip"));
            tooltip.SetToolTip(btnDefault4, UiStrings.GetString("TreePresetTip"));

            tooltip.SetToolTip(btnUpdateDats, UiStrings.GetString("UpdateTip"));
            tooltip.SetToolTip(btnFixFiles, UiStrings.GetString("FixTip"));
        }

        public void Enable()
        {
            SetActionImages(true);

            btnDefault1.Enabled = true;
            btnDefault2.Enabled = true;
            btnDefault3.Enabled = true;
            btnDefault4.Enabled = true;

            btnUpdateDats.Enabled = true;
            btnScanRoms.Enabled = true;
            btnFindFixes.Enabled = true;
            btnFixFiles.Enabled = true;
            btnReport.Enabled = true;
        }
        public void Disable()
        {
            btnUpdateDats.Enabled = false;
            btnScanRoms.Enabled = false;
            btnFindFixes.Enabled = false;
            btnFixFiles.Enabled = false;
            btnReport.Enabled = false;

            btnDefault1.Enabled = false;
            btnDefault2.Enabled = false;
            btnDefault3.Enabled = false;
            btnDefault4.Enabled = false;

            SetActionImages(false);
        }

        private void SetActionImages(bool enabled)
        {
            string suffix = enabled ? "_Enabled" : "_Disabled";
            SetActionImage(btnUpdateDats, "btnUpdateDats" + suffix, "UpdateButton", enabled);
            SetActionImage(btnScanRoms, "btnScanRoms" + suffix, "ScanButton", enabled);
            SetActionImage(btnFindFixes, "btnFindFixes" + suffix, "FindButton", enabled);
            SetActionImage(btnFixFiles, "btnFixFiles" + suffix, "FixButton", enabled);
            SetActionImage(btnReport, "btnReport" + suffix, "ReportButton", enabled);
        }

        private void SetActionImage(Button button, string imageName, string textKey, bool enabled)
        {
            string caption = UiStrings.GetString(textKey);
            string english = UiStrings.GetString(textKey, CultureInfo.GetCultureInfo("en"));
            Bitmap original = rvImages.GetBitmap(imageName, false);
            Image image = original;

            // 上游图标的文字绘制在 80x80 图片底部；保留图标并用当前语言重新绘制文字。
            if (original != null && original.Width == 80 && original.Height == 80 && caption != english)
            {
                Bitmap translated = new Bitmap(original);
                using (Graphics graphics = Graphics.FromImage(translated))
                using (Brush background = new SolidBrush(translated.GetPixel(0, 79)))
                {
                    Rectangle textArea = new Rectangle(0, 55, 80, 25);
                    graphics.FillRectangle(background, textArea);
                    TextRenderer.DrawText(graphics, caption, button.Font, textArea,
                        enabled ? Color.Black : SystemColors.GrayText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
                image = translated;
            }

            button.BackgroundImage = image;
            button.AccessibleName = caption;
            if (_localizedImages.TryGetValue(button, out Bitmap previous))
                previous.Dispose();
            if (image != original)
                _localizedImages[button] = (Bitmap)image;
            else
                _localizedImages.Remove(button);
        }

        private void DisposeLocalizedImages()
        {
            foreach (Bitmap image in _localizedImages.Values)
                image.Dispose();
            _localizedImages.Clear();
        }

        private void btnUpdateDats_MouseUp(object sender, MouseEventArgs e)
        {
            BtnUpdateDats_MouseUp?.Invoke(sender, e);
        }

        private void btnScanRoms_MouseUp(object sender, MouseEventArgs e)
        {
            BtnScanRoms_MouseUp?.Invoke(sender, e);
        }

        private void btnFindFixes_MouseUp(object sender, MouseEventArgs e)
        {
            BtnFindFixes_MouseUp?.Invoke(sender, e);
        }

        private void btnFixFiles_MouseUp(object sender, MouseEventArgs e)
        {
            BtnFixFiles_MouseUp?.Invoke(sender, e);
        }

        private void btnReport_MouseUp(object sender, MouseEventArgs e)
        {
            BtnReport_MouseUp?.Invoke(sender, e);
        }


        private void btnDefault1_MouseUp(object sender, MouseEventArgs e)
        {
            BtnDefault1_MouseUp?.Invoke(sender, e);
        }

        private void btnDefault2_MouseUp(object sender, MouseEventArgs e)
        {
            BtnDefault2_MouseUp?.Invoke(sender, e);
        }

        private void btnDefault3_MouseUp(object sender, MouseEventArgs e)
        {
            BtnDefault3_MouseUp?.Invoke(sender, e);
        }

        private void btnDefault4_MouseUp(object sender, MouseEventArgs e)
        {
            BtnDefault4_MouseUp?.Invoke(sender, e);
        }

        private void UISideButtons_Resize(object sender, System.EventArgs e)
        {
            SetButtonsPos();
        }

        private void SetButtonsPos()
        {
            int pH = Height;
            if (pH < 550)
                pH = 550;

            lblTreePreSets.Top = pH - 98;
            btnDefault1.Top = pH - 82;
            btnDefault2.Top = pH - 82;
            btnDefault3.Top = pH - 42;
            btnDefault4.Top = pH - 42;
        }
    }
}
