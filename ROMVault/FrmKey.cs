/******************************************************
 *     ROMVault3 is written by Gordon J.              *
 *     Contact gordon@romvault.com                    *
 *     Copyright 2026                                 *
 ******************************************************/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using RomVaultCore;

namespace ROMVault
{
    public partial class FrmKey : Form
    {
        private static readonly System.ComponentModel.ComponentResourceManager UiStrings = new System.ComponentModel.ComponentResourceManager(typeof(FrmKey));

        public FrmKey()
        {
            InitializeComponent();
            Text = UiStrings.GetString("WindowTitle");
        }

        private void AddLabel(Point location, Size size, string name, string text)
        {
            Label label = new Label
            {
                Font = new Font("Microsoft Sans Serif", 12F, FontStyle.Bold, GraphicsUnit.Point),
                Location = location,
                TextAlign = ContentAlignment.MiddleLeft,
                Name = name,
                Size = size,
                TabIndex = 0,
                Text = text
            };
            Controls.Add(label);
        }

        private void FrmKey_Load(object sender, EventArgs e)
        {
            List<RepStatus> displayList = new List<RepStatus>
            {
                RepStatus.Correct,
                RepStatus.CorrectMIA,
                RepStatus.Missing,
                RepStatus.MissingNew,
                RepStatus.MissingMIA,
                RepStatus.Unknown,
                RepStatus.UnNeeded,
                RepStatus.NotCollected,
                RepStatus.InToSort,
                RepStatus.Ignore,

                RepStatus.CanBeFixed,
                RepStatus.CanBeFixedMIA,
                RepStatus.NeededForFix,
                RepStatus.Rename,
                RepStatus.MoveToSort,
                RepStatus.Incomplete,
                RepStatus.Delete,


                RepStatus.Corrupt,
                RepStatus.UnScanned,
            };
            Height = displayList.Count * 46 + 110;
            AddLabel(new Point(6,6),new Size(538,20),"LabelBasic", UiStrings.GetString("BasicStatuses"));
            int eOffset = 28;

            for (int i = 0; i < displayList.Count; i++)
            {
                if (i == 10)
                {
                    AddLabel(new Point(6, i * 46 + eOffset), new Size(538, 20), "LabelFix", UiStrings.GetString("FixStatuses"));
                    eOffset += 20;
                }

                if (i == 17)
                {
                    AddLabel(new Point(6, i * 46 + eOffset), new Size(538, 20), "LabelProblem", UiStrings.GetString("ProblemStatuses"));
                    eOffset += 20;
                }
                PictureBox pictureBox = new PictureBox
                {
                    BorderStyle = BorderStyle.FixedSingle,
                    Location = new Point(6, i * 46 + eOffset),
                    Name = "pictureBox" + i,
                    Size = new Size(48, 42),
                    TabIndex = 0,
                    TabStop = false,
                    BackColor = Color.White
                };

                Controls.Add(pictureBox);

                pictureBox.Image = rvImages.GetBitmap("G_" + displayList[i]);

                Label label = new Label
                {
                    BackColor = SystemColors.Control,
                    BorderStyle = BorderStyle.FixedSingle,
                    Location = new Point(56, i * 46 + eOffset),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Name = "label" + i,
                    Size = new Size(538, 42),
                    TabIndex = 0
                };

                label.Text = UiStrings.GetString(displayList[i].ToString()) ?? "";
                Controls.Add(label);
            }



            if (Settings.rvSettings.Darkness)
                Dark.dark.SetColors(this);
        }
    }
}
