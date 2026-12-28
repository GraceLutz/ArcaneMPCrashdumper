using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ArcaneCrashOlvaso
{
    internal sealed class MainForm : Form
    {
        private string[] sources;
        private bool loading;

        private readonly Label pathLabel = new Label { AutoSize = true, Margin = new Padding(3, 3, 3, 6) };
        private readonly Label dropLabel = new Label
        {
            Text = "Be is húzhatod az ablakba.", AutoSize = true, Anchor = AnchorStyles.Left,
            ForeColor = SystemColors.GrayText, Margin = new Padding(8, 3, 3, 3),
        };
        private readonly LinkLabel updateLink = new LinkLabel { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 3, 3, 3), Visible = false };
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

        public MainForm(string[] sources)
        {
            this.sources = sources;

            Text = "ArcaneMP Crash Olvasó " + Application.ProductVersion;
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

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            buttons.Controls.AddRange(new Control[] { copyButton, exportButton, openButton, refreshButton });

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.Controls.Add(reportBox, 0, 0);
            right.Controls.Add(buttons, 0, 1);

            var archiveButton = MakeButton("ZIP vagy RAR megnyitása...");
            var folderButton = MakeButton("Másik mappa...");
            var ownButton = MakeButton("Saját crashek");
            var header = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            header.Controls.AddRange(new Control[] { archiveButton, folderButton, ownButton, dropLabel, updateLink });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 405));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(header, 0, 0);
            layout.SetColumnSpan(header, 2);
            layout.Controls.Add(pathLabel, 0, 1);
            layout.SetColumnSpan(pathLabel, 2);
            layout.Controls.Add(list, 0, 2);
            layout.Controls.Add(right, 1, 2);
            Controls.Add(layout);

            list.SelectedIndexChanged += (s, e) => ShowSelected();
            refreshButton.Click += (s, e) => Reload();
            archiveButton.Click += (s, e) => BrowseArchives();
            folderButton.Click += (s, e) => BrowseFolder();
            copyButton.Click += (s, e) => CopySelected();
            exportButton.Click += (s, e) => ExportAll();
            ownButton.Click += (s, e) => Open(Program.OwnCrashes);
            openButton.Click += (s, e) => Process.Start("explorer.exe",
                (File.Exists(Selected.Location) ? "/select," : "") + "\"" + Selected.Location + "\"");
            KeyDown += (s, e) => { if (e.KeyCode == Keys.F5) Reload(); };
            Shown += (s, e) => Reload();
            Shown += (s, e) => UpdateProgram();
            FileDrop.Enable(this, Open);
        }

        private CrashReport Selected => list.SelectedItems.Count > 0 ? (CrashReport)list.SelectedItems[0].Tag : null;

        private static Button MakeButton(string text) =>
            new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 3, 8, 3) };

        private void Open(params string[] paths)
        {
            if (loading) return;
            sources = paths;
            Reload();
        }

        private async void Reload()
        {
            if (loading) return;
            loading = UseWaitCursor = true;
            pathLabel.Text = string.Join("; ", sources);
            list.Items.Clear();
            ShowSelected();
            exportButton.Enabled = false;
            reportBox.Text = "Beolvasás...";

            List<string> problems = null;
            string[] paths = sources;
            List<CrashReport> reports;
            try
            {
                reports = await Task.Run(() => CrashLoader.Load(paths, out problems)); // a big archive takes seconds
            }
            finally
            {
                loading = UseWaitCursor = false;
            }

            list.Items.AddRange(reports.Select(r =>
                new ListViewItem(new[] { r.Time.ToString("yyyy.MM.dd HH:mm:ss"), r.Problem }) { Tag = r }).ToArray());
            if (list.Items.Count > 0)
            {
                list.Items[0].Selected = true;
                list.Items[0].Focused = true;
                list.Focus();
            }
            ShowSelected();
            exportButton.Enabled = list.Items.Count > 0;

            string problem = string.Join("\r\n\r\n", problems);
            if (list.Items.Count == 0)
                reportBox.Text = problem + "\r\n\r\nHa máshol van a crash, nyisd meg a fenti gombokkal, vagy húzd be ide a mappáját, ZIP vagy RAR fájlját.";
            else if (problems.Count > 0)
                MessageBox.Show(this, problem, Text);
        }

        private async void UpdateProgram()
        {
            Updater update = await Task.Run(Updater.Run);
            if (update == null) return;

            string version = update.Version.ToString();
            if (update.Installed)
            {
                updateLink.Text = $"Frissítve: {version}. Újraindítás";
                updateLink.LinkClicked += (s, e) =>
                {
                    Process.Start(Application.ExecutablePath);
                    Close();
                };
            }
            else
            {
                updateLink.Text = $"Új verzió: {version}. Letöltés";
                updateLink.LinkClicked += (s, e) => Process.Start(Updater.DownloadPage);
            }
            int action = updateLink.Text.LastIndexOf(' ') + 1;
            updateLink.LinkArea = new LinkArea(action, updateLink.Text.Length - action);
            updateLink.Visible = true;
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

        private void BrowseArchives()
        {
            using (var dialog = new OpenFileDialog { Filter = "ZIP vagy RAR (*.zip;*.rar)|*.zip;*.rar", Multiselect = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) Open(dialog.FileNames);
        }

        private void BrowseFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Válaszd ki a Crashes mappát, vagy egyetlen crash mappáját." })
            {
                if (Directory.Exists(sources[0])) dialog.SelectedPath = sources[0];
                if (dialog.ShowDialog(this) == DialogResult.OK) Open(dialog.SelectedPath);
            }
        }
    }
}
