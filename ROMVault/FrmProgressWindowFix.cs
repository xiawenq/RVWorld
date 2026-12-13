/******************************************************
 *     ROMVault3 is written by Gordon J.              *
 *     Contact gordon@romvault.com                    *
 *     Copyright 2026                                 *
 ******************************************************/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using RomVaultCore;
using RomVaultCore.FixFile;
using MethodInvoker = System.Windows.Forms.MethodInvoker;

namespace ROMVault
{
    public partial class FrmProgressWindowFix : Form
    {
        private static readonly System.ComponentModel.ComponentResourceManager UiStrings = new System.ComponentModel.ComponentResourceManager(typeof(FrmProgressWindowFix));

        private readonly Form _parentForm;
        private int _rowCount;
        private readonly List<string[][]> _reportPages;
        string[][] pageNow;

        private int _rowDisplay;
        private string[][] _pageDisplay;
        private int _pageDisplayIndex;

        private bool _bDone;

        private bool _closeOnExit;


        private ThreadWorker _thWrk;
        private readonly Finished _funcFinished;

        public FrmProgressWindowFix(Form parentForm, bool closeOnExit, Finished funcFinished)
        {
            _closeOnExit = closeOnExit;
            _rowCount = 0;
            _rowDisplay = -1;
            _pageDisplayIndex = -1;
            _pageDisplay = null;

            _reportPages = new List<string[][]>();
            _parentForm = parentForm;
            _funcFinished = funcFinished;
            InitializeComponent();
            dataGridView1.Columns["FileSize"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;


            Type dgvType = dataGridView1.GetType();
            PropertyInfo pi = dgvType.GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
            pi.SetValue(dataGridView1, true, null);

            if (Settings.rvSettings.Darkness)
                Dark.dark.SetColors(this);

            timer1.Interval = 250;
            timer1.Enabled = true;
        }



        protected override CreateParams CreateParams
        {
            get
            {
                const int CP_NOCLOSE_BUTTON = 0x200;
                CreateParams mdiCp = base.CreateParams;
                mdiCp.ClassStyle = mdiCp.ClassStyle | CP_NOCLOSE_BUTTON;
                return mdiCp;
            }
        }


        private void Timer1Tick(object sender, EventArgs e)
        {
            int tmpRowCount = _rowCount;

            if (_rowDisplay == tmpRowCount || tmpRowCount == 0)
                return;
            dataGridView1.RowCount = tmpRowCount;
            _rowDisplay = tmpRowCount;
            dataGridView1.FirstDisplayedScrollingRowIndex = tmpRowCount - 1;
        }

        private void dataGridView1_CellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
        {
            int pageIndex = e.RowIndex / 1000;
            int rowIndex = e.RowIndex % 1000;

            if (pageIndex != _pageDisplayIndex)
            {
                _pageDisplayIndex = pageIndex;
                _pageDisplay = _reportPages[pageIndex];
            }

            e.Value = _pageDisplay[rowIndex][e.ColumnIndex];
        }
        private void dataGridView1_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            int pageIndex = e.RowIndex / 1000;
            int rowIndex = e.RowIndex % 1000;

            if (pageIndex != _pageDisplayIndex)
            {
                _pageDisplayIndex = pageIndex;
                _pageDisplay = _reportPages[pageIndex];
            }

            if (_pageDisplay[rowIndex][8] == null)
                return;

            e.CellStyle.BackColor = Color.Red;
            e.CellStyle.ForeColor = Color.Black;
        }

        private void FrmProgressWindowFixShown(object sender, EventArgs e)
        {
            SetDataGridSize();
            _thWrk = new ThreadWorker(Fix.PerformFixes) { wReport = BgwProgressChanged, wFinal = BgwRunWorkerCompleted };
            _thWrk.StartAsync();
        }

        private static string OperationText(string value)
        {
            switch (value)
            {
                case "Delete": return UiStrings.GetString("ActionDelete");
                case "Rename": return UiStrings.GetString("ActionRename");
                case "<--Move": return UiStrings.GetString("ActionMoveIn");
                case "<--Copy": return UiStrings.GetString("ActionCopyIn");
                case "<--ZipMove": return UiStrings.GetString("ActionZipMoveIn");
                case "<--7ZMove": return UiStrings.GetString("Action7zMoveIn");
                case "ZipMove-->": return UiStrings.GetString("ActionZipMoveOut");
                case "7ZMove-->": return UiStrings.GetString("Action7zMoveOut");
                case "Raw-->": return UiStrings.GetString("ActionRawOut");
                case "<--Raw": return UiStrings.GetString("ActionRawIn");
                case "<<--Raw": return UiStrings.GetString("ActionRawOriginal");
                case "<--Compress": return UiStrings.GetString("ActionCompressIn");
                case "<<--Compress": return UiStrings.GetString("ActionCompressOriginal");
                default: return value;
            }
        }

        private static string FixErrorText(string value)
        {
            switch (value)
            {
                case "CRC Error": return UiStrings.GetString("FixCrcError");
                case "Fix file CRC was not as expected": return UiStrings.GetString("FixSourceCrcError");
                case "Destination file CRC was not as expected": return UiStrings.GetString("FixDestinationCrcError");
                case "Cancelled": return UiStrings.GetString("FixCancelled");
                case "Failed": return UiStrings.GetString("FixFailed");
                default: return value;
            }
        }

        private void AddReportLine(string[] values)
        {
            int reportLineIndex = _rowCount % 1000;
            if (reportLineIndex == 0)
            {
                pageNow = new string[1000][];
                _reportPages.Add(pageNow);
            }
            pageNow[reportLineIndex] = values;
            _rowCount += 1;
        }


        private void BgwProgressChanged(object e)
        {
            if (e is bgwShowFix bgwSf)
            {
                AddReportLine(
                    new[]
                    {
                        bgwSf.FixDir, bgwSf.FixZip, bgwSf.FixFile, bgwSf.Size, OperationText(bgwSf.Dir),
                        bgwSf.SourceDir, bgwSf.SourceZip, bgwSf.SourceFile,null
                    });
                return;
            }
            if (e is bgwShowError bgwError)
            {
                AddReportLine(new[] { bgwError.filename, "", "", "", bgwError.error, "", "", "", "error" });
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(() => BgwProgressChanged(e)));
                return;
            }

            if (e is bgwShowFixError bgwSFE)
            {
                if (_rowCount == 0)
                {
                    AddReportLine(new[] { "", "", "", "", FixErrorText(bgwSFE.FixError), "", "", "", "error" });
                    return;
                }
                int errorRowCount = _rowCount - 1;
                int pageIndex = errorRowCount / 1000;
                int rowIndex = errorRowCount % 1000;

                string[] errorRow = _reportPages[pageIndex][rowIndex];
                errorRow[4] = FixErrorText(bgwSFE.FixError);
                errorRow[8] = "error";

                dataGridView1.Refresh();
                return;
            }

            if (e is bgwProgress bgwProg)
            {
                if (bgwProg.Progress >= progressBar.Minimum && bgwProg.Progress <= progressBar.Maximum)
                {
                    progressBar.Value = bgwProg.Progress;
                }
                UpdateStatusText();
                return;
            }

            if (e is bgwText bgwT)
            {
                label.Text = bgwT.Text;
                return;
            }

            if (e is bgwSetRange bgwSR)
            {
                progressBar.Minimum = 0;
                progressBar.Maximum = bgwSR.MaxVal >= 0 ? bgwSR.MaxVal : 0;
                progressBar.Value = 0;
                UpdateStatusText();
            }
        }

        private void BgwRunWorkerCompleted()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(BgwRunWorkerCompleted));
                return;
            }

            RVPlayer.PlaySound("audio\\complete.wav");

            if (!_closeOnExit)
            {
                cancelButton.Text = UiStrings.GetString("Close");
                cancelButton.Enabled = true;
                _bDone = true;
            }
            else
            {
                _funcFinished?.Invoke();
                _parentForm.Show();
                Close();
            }
        }

        private void UpdateStatusText()
        {
            int range = progressBar.Maximum - progressBar.Minimum;
            int percent = range > 0 ? progressBar.Value * 100 / range : 0;

            Text = string.Format(UiStrings.GetString("ProgressTitle"), percent);
        }

        private void CancelButtonClick(object sender, EventArgs e)
        {
            if (_bDone)
            {
                if (!_parentForm.Visible)
                {
                    _parentForm.Show();
                }
                _funcFinished?.Invoke();
                Close();
            }
            else
            {
                cancelButton.Enabled = false;
                cancelButton.Text = UiStrings.GetString("Cancelling");
                _thWrk.Cancel();
            }
        }

        private void DataGridView1SelectionChanged(object sender, EventArgs e)
        {
            dataGridView1.ClearSelection();
        }

        private void FrmProgressWindowFixResize(object sender, EventArgs e)
        {
            switch (WindowState)
            {
                case FormWindowState.Minimized:
                    if (_parentForm.Visible)
                    {
                        _parentForm.Hide();
                    }
                    return;
                case FormWindowState.Maximized:
                    if (!_parentForm.Visible)
                    {
                        _parentForm.Show();
                    }
                    return;
                case FormWindowState.Normal:
                    if (!_parentForm.Visible)
                    {
                        _parentForm.Show();
                    }
                    return;
            }
        }

        private void splitContainer1_Panel2_Resize(object sender, EventArgs e)
        {
            SetDataGridSize();
        }
        private void SetDataGridSize()
        {
            dataGridView1.Top = 0;
            dataGridView1.Left = 0;
            dataGridView1.Width = Math.Max(splitContainer1.Panel2.Width, 80);
            dataGridView1.Height = Math.Max(splitContainer1.Panel2.Height, 80);
        }
    }
}
