using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using TidyPC.Core;

namespace TidyPC.UI
{
    /// <summary>"Clean up storage" tab: scan, tick, clean.</summary>
    internal sealed class CleanTab : UserControl
    {
        private readonly Label _banner;
        private readonly ListView _list;
        private readonly Button _scanButton;
        private readonly Button _recommendButton;
        private readonly Button _cleanButton;
        private readonly ProgressBar _spinner;
        private readonly Label _status;

        private readonly Dictionary<string, ScanResult> _scans = new Dictionary<string, ScanResult>();
        private bool _busy;
        private bool _populating;

        public CleanTab()
        {
            _banner = MakeBanner();

            var intro = new Label
            {
                AutoSize = true,
                Text = "Tick what you want to remove, then click Clean selected. " +
                       "Your own files (Documents, Desktop, Downloads, Pictures) are never touched.",
                Margin = new Padding(0, 0, 0, Dpi.S(10)),
            };

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = true,
                ShowItemToolTips = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
            };
            _list.Columns.Add("What", Dpi.S(250));
            _list.Columns.Add("Size", Dpi.S(90), HorizontalAlignment.Right);
            _list.Columns.Add("Tip", Dpi.S(130));
            _list.Columns.Add("Details", Dpi.S(400));
            _list.ItemChecked += (s, e) => { if (!_populating && !_busy) ShowTotal(); };

            _scanButton = MakeButton("Scan again");
            _scanButton.Click += async (s, e) => await RunSafely(ScanAsync);

            _recommendButton = MakeButton("Select recommended");
            _recommendButton.Click += (s, e) => SelectRecommended();

            _cleanButton = MakeButton("Clean selected");
            _cleanButton.Click += async (s, e) => await RunSafely(CleanAsync);

            _spinner = new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 30,
                Width = Dpi.S(110),
                Height = Dpi.S(16),
                Visible = false,
                Margin = new Padding(Dpi.S(12), Dpi.S(9), 0, 0),
            };

            _status = new Label
            {
                AutoSize = true,
                Margin = new Padding(Dpi.S(10), Dpi.S(9), 0, 0),
            };

            var bar = new FlowLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = new Padding(0, Dpi.S(10), 0, 0),
            };
            bar.Controls.AddRange(new Control[] { _scanButton, _recommendButton, _cleanButton, _spinner, _status });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(_banner, 0, 0);
            layout.Controls.Add(intro, 0, 1);
            layout.Controls.Add(_list, 0, 2);
            layout.Controls.Add(bar, 0, 3);
            Controls.Add(layout);
        }

        /// <summary>The bold line at the top of each tab with TidyPC's recommendation.</summary>
        internal static Label MakeBanner()
        {
            return new Label
            {
                AutoSize = true,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, SystemFonts.MessageBoxFont.Size + 1.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 90, 170),
                Margin = new Padding(0, 0, 0, Dpi.S(6)),
            };
        }

        internal static Button MakeButton(string text)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Dpi.S(10), Dpi.S(3), Dpi.S(10), Dpi.S(3)),
                Margin = new Padding(0, 0, Dpi.S(8), 0),
                UseVisualStyleBackColor = true,
            };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Scan as soon as the window appears.
            BeginInvoke((MethodInvoker)(async () => await RunSafely(ScanAsync)));
        }

        private async Task RunSafely(Func<Task> work)
        {
            if (_busy) return;
            try
            {
                await work();
            }
            catch (Exception ex)
            {
                SetBusy(false, "");
                MessageBox.Show(this, "Something went wrong:\n\n" + ex.Message, "TidyPC",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async Task ScanAsync()
        {
            SetBusy(true, "Looking for junk files...");
            _banner.Text = "Scanning...";

            // Remember what the user ticked so a re-scan keeps it.
            var ticked = new Dictionary<string, bool>();
            foreach (ListViewItem item in _list.Items)
                ticked[((CleanupCategory)item.Tag).Id] = item.Checked;

            List<CleanupCategory> categories = await Task.Run(() => CleanupCatalog.Build(KnownPaths.Current()));
            _scans.Clear();
            Populate(categories, ticked);

            foreach (ListViewItem item in _list.Items)
            {
                var cat = (CleanupCategory)item.Tag;
                SetBusy(true, "Checking " + cat.Name + "...");
                ScanResult r = await Task.Run(() => SafeScan(cat));
                _scans[cat.Id] = r;
                item.SubItems[1].Text = ByteFormat.Format(r.Bytes);
                item.SubItems[2].Text = Recommender.IsRecommendedCleanup(cat, r) ? "\u2605 Recommended" : "";
                item.SubItems[3].Text = r.Note == null ? cat.Description : r.Note;
            }

            ShowRecommendation();
            SetBusy(false, "");
        }

        private void Populate(List<CleanupCategory> categories, Dictionary<string, bool> ticked)
        {
            _populating = true;
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                foreach (CleanupCategory cat in categories)
                {
                    var item = new ListViewItem(cat.Name) { Tag = cat, ToolTipText = cat.Description };
                    item.SubItems.Add("...");
                    item.SubItems.Add("");
                    item.SubItems.Add(cat.Description);
                    bool wasTicked;
                    item.Checked = ticked.TryGetValue(cat.Id, out wasTicked) ? wasTicked : cat.CheckedByDefault;
                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
                _populating = false;
            }
        }

        private async Task CleanAsync()
        {
            List<ListViewItem> chosen = _list.CheckedItems.Cast<ListViewItem>().ToList();
            if (chosen.Count == 0)
            {
                MessageBox.Show(this, "Tick at least one item to clean.", "TidyPC",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var names = new StringBuilder();
            foreach (ListViewItem item in chosen) names.AppendLine("   •  " + ((CleanupCategory)item.Tag).Name);

            DialogResult answer = MessageBox.Show(this,
                "TidyPC will permanently delete about " + ByteFormat.Format(SelectedBytes()) + " from:\n\n" +
                names + "\nYour own files (Documents, Desktop, Downloads, Pictures) are never touched.\n\nContinue?",
                "Clean up", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            var total = new CleanResult();
            foreach (ListViewItem item in chosen)
            {
                var cat = (CleanupCategory)item.Tag;
                SetBusy(true, "Cleaning " + cat.Name + "...");
                CleanResult r = await Task.Run(() => SafeClean(cat));
                total.Add(r);
            }
            SetBusy(false, "");

            var summary = new StringBuilder();
            summary.Append("Done! Freed " + ByteFormat.Format(total.BytesFreed) + ".");
            if (total.FilesSkipped > 0)
                summary.Append("\n\n" + total.FilesSkipped + " files were in use and were left alone. That's normal.");
            List<string> notes = total.Notes.Distinct().ToList();
            if (notes.Count > 0)
                summary.Append("\n\n" + string.Join("\n", notes));
            MessageBox.Show(this, summary.ToString(), "Clean up", MessageBoxButtons.OK, MessageBoxIcon.Information);

            await ScanAsync();
        }

        private static ScanResult SafeScan(CleanupCategory cat)
        {
            try { return cat.Scan(); }
            catch (Exception ex) { return new ScanResult { Bytes = 0, Note = "Couldn't check this: " + ex.Message }; }
        }

        private static CleanResult SafeClean(CleanupCategory cat)
        {
            try { return cat.Clean(); }
            catch (Exception ex)
            {
                var r = new CleanResult();
                r.Notes.Add(cat.Name + ": couldn't clean (" + ex.Message + ")");
                return r;
            }
        }

        private bool IsRecommended(ListViewItem item)
        {
            var cat = (CleanupCategory)item.Tag;
            ScanResult r;
            return _scans.TryGetValue(cat.Id, out r) && Recommender.IsRecommendedCleanup(cat, r);
        }

        private void ShowRecommendation()
        {
            long bytes = 0;
            int count = 0;
            foreach (ListViewItem item in _list.Items)
            {
                if (!IsRecommended(item)) continue;
                count++;
                bytes += _scans[((CleanupCategory)item.Tag).Id].Bytes;
            }

            string drive;
            long total, free;
            if (!Recommender.TryGetSystemDrive(KnownPaths.Current(), out drive, out total, out free))
            {
                total = 0;
                free = 0;
            }
            _banner.Text = Recommender.CleanBanner(bytes, count, total, free, drive);
            _recommendButton.Visible = count > 0;
        }

        /// <summary>Ticks exactly the recommended items.</summary>
        private void SelectRecommended()
        {
            _populating = true;
            try
            {
                foreach (ListViewItem item in _list.Items) item.Checked = IsRecommended(item);
            }
            finally
            {
                _populating = false;
            }
            ShowTotal();
        }

        private long SelectedBytes()
        {
            long total = 0;
            foreach (ListViewItem item in _list.CheckedItems)
            {
                ScanResult r;
                if (_scans.TryGetValue(((CleanupCategory)item.Tag).Id, out r)) total += r.Bytes;
            }
            return total;
        }

        private void ShowTotal()
        {
            _status.Text = "Ticked items: about " + ByteFormat.Format(SelectedBytes()) + " can be freed.";
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _scanButton.Enabled = !busy;
            _recommendButton.Enabled = !busy;
            _cleanButton.Enabled = !busy;
            _list.Enabled = !busy;
            _spinner.Visible = busy;
            UseWaitCursor = busy;
            if (busy) _status.Text = message;
            else ShowTotal();
        }
    }
}
