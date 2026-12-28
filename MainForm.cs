using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ArcaneCrashOlvaso
{
    internal sealed class MainForm : Form
    {
        private string folder;

        private readonly Label pathLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 6) };
        private readonly ListView list = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
        };
        private readonly TextBox reportBox = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BackColor = SystemColors.Window, Font = new Font("Consolas", 10.5f),
        };
        private readonly Button copyButton = MakeButton("Másolás");
        private readonly Button exportButton = MakeButton("Összes mentése...");
        private readonly Button openButton = MakeButton("Mappa megnyitása");

        public MainForm(string folder)
        {
            this.folder = folder;

            Text = "ArcaneMP Crash Olvasó";
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1100, 640);
            MinimumSize = new Size(880, 420);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            list.Columns.Add("Időpont", 150);
            list.Columns.Add("Probléma", 225);

            var refreshButton = MakeButton("Frissítés (F5)");
            var browseButton = MakeButton("Másik mappa...");

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            buttons.Controls.AddRange(new Control[] { copyButton, exportButton, openButton, refreshButton, browseButton });

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.Controls.Add(reportBox, 0, 0);
            right.Controls.Add(buttons, 0, 1);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 405));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(pathLabel, 0, 0);
            layout.SetColumnSpan(pathLabel, 2);
            layout.Controls.Add(list, 0, 1);
            layout.Controls.Add(right, 1, 1);
            Controls.Add(layout);

            list.SelectedIndexChanged += (s, e) => ShowSelected();
            refreshButton.Click += (s, e) => Reload();
            browseButton.Click += (s, e) => Browse();
            copyButton.Click += (s, e) => CopySelected();
            exportButton.Click += (s, e) => ExportAll();
            openButton.Click += (s, e) => Process.Start("explorer.exe", "\"" + Selected.Folder + "\"");
            KeyDown += (s, e) => { if (e.KeyCode == Keys.F5) Reload(); };
            Shown += (s, e) => Reload();
        }

        private CrashReport Selected => list.SelectedItems.Count > 0 ? (CrashReport)list.SelectedItems[0].Tag : null;

        private static Button MakeButton(string text) =>
            new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 3, 8, 3) };

        private void Reload()
        {
            pathLabel.Text = folder;
            list.Items.Clear();
            string problem = null;
            try
            {
                List<CrashReport> reports = Directory.Exists(folder) ? CrashReport.LoadAll(folder) : null;
                if (reports == null)
                    problem = "Ez a mappa nem létezik ezen a gépen:\r\n" + folder +
                              "\r\n\r\nHa még nem volt crash, ez rendben van. Ha máshol van, a \"Másik mappa...\" gombbal megadhatod.";
                else if (reports.Count == 0)
                    problem = "Nincs crash ebben a mappában.";
                else
                    list.Items.AddRange(reports.Select(r =>
                        new ListViewItem(new[] { r.Time.ToString("yyyy.MM.dd HH:mm:ss"), r.Problem }) { Tag = r }).ToArray());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                problem = "A mappát nem sikerült beolvasni: " + e.Message;
            }

            if (list.Items.Count > 0)
            {
                list.Items[0].Selected = true;
                list.Items[0].Focused = true;
                list.Focus();
            }
            ShowSelected();
            exportButton.Enabled = list.Items.Count > 0;
            if (problem != null) reportBox.Text = problem;
        }

        private void ShowSelected()
        {
            CrashReport report = Selected;
            reportBox.Text = report?.ToText() ?? "";
            copyButton.Enabled = openButton.Enabled = report != null;
        }

        private void CopySelected()
        {
            try
            {
                Clipboard.SetText(Selected.ToText());
            }
            catch (ExternalException)
            {
                MessageBox.Show(this, "A vágólapot épp egy másik program használja, próbáld újra.", Text);
            }
        }

        private void ExportAll()
        {
            var reports = list.Items.Cast<ListViewItem>().Select(item => (CrashReport)item.Tag).ToList();
            using (var dialog = new SaveFileDialog { FileName = "arcane-crashek.txt", Filter = "Szövegfájl (*.txt)|*.txt" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dialog.FileName, CrashReport.ToText(reports), Encoding.UTF8);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, "Nem sikerült menteni: " + e.Message, Text);
                }
            }
        }

        private void Browse()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Válaszd ki a Crashes mappát, vagy egyetlen crash mappáját." })
            {
                if (Directory.Exists(folder)) dialog.SelectedPath = folder;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                folder = dialog.SelectedPath;
                Reload();
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string folder = args.Length > 0
                ? args[0]
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Hogwarts Legacy\ArcaneMP\Saved\Crashes");
            Application.Run(new MainForm(folder));
        }
    }
}
