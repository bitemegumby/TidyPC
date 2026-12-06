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
    /// <summary>"Memory" tab: see what's using memory and close what you don't need.</summary>
    internal sealed class MemoryTab : UserControl
    {
        private readonly Label _summary;
        private readonly Label _banner;
        private readonly Button _recommendButton;
        private readonly ListView _list;
        private readonly Button _refreshButton;
        private readonly Button _closeButton;
        private readonly ProgressBar _spinner;
        private readonly Label _status;
        private bool _busy;

        public MemoryTab()
        {
            _summary = new Label
            {
                AutoSize = true,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, SystemFonts.MessageBoxFont.Size + 2, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, Dpi.S(4)),
            };

            _banner = CleanTab.MakeBanner();

            var hint = new Label
            {
                AutoSize = true,
                Text = "Tick apps you don't need, then click Close selected. Grey items are part of Windows and can't be closed.",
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
            _list.Columns.Add("App", Dpi.S(270));
            _list.Columns.Add("Memory", Dpi.S(90), HorizontalAlignment.Right);
            _list.Columns.Add("Tip", Dpi.S(150));
            _list.Columns.Add("Type", Dpi.S(120));
            _list.Columns.Add("Processes", Dpi.S(75), HorizontalAlignment.Right);
            _list.Columns.Add("Program", Dpi.S(170));
            _list.ItemCheck += OnItemCheck;

            _refreshButton = CleanTab.MakeButton("Refresh");
            _refreshButton.Click += async (s, e) => await RunSafely(RefreshAsync);

            _recommendButton = CleanTab.MakeButton("Select recommended");
            _recommendButton.Click += (s, e) => SelectRecommended();

            _closeButton = CleanTab.MakeButton("Close selected");
            _closeButton.Click += async (s, e) => await RunSafely(CloseSelectedAsync);

            _spinner = new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 30,
                Width = Dpi.S(110),
                Height = Dpi.S(16),
                Visible = false,
                Margin = new Padding(Dpi.S(12), Dpi.S(9), 0, 0),
            };

            _status = new Label { AutoSize = true, Margin = new Padding(Dpi.S(10), Dpi.S(9), 0, 0) };

            var bar = new FlowLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = new Padding(0, Dpi.S(10), 0, 0),
            };
            bar.Controls.AddRange(new Control[] { _refreshButton, _recommendButton, _closeButton, _spinner, _status });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(_summary, 0, 0);
            layout.Controls.Add(_banner, 0, 1);
            layout.Controls.Add(hint, 0, 2);
            layout.Controls.Add(_list, 0, 3);
            layout.Controls.Add(bar, 0, 4);
            Controls.Add(layout);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Runs the first time the Memory tab is opened.
            BeginInvoke((MethodInvoker)(async () => await RunSafely(RefreshAsync)));
        }

        private void OnItemCheck(object sender, ItemCheckEventArgs e)
        {
            var group = _list.Items[e.Index].Tag as AppGroup;
            if (group != null && group.IsProtected && e.NewValue == CheckState.Checked)
                e.NewValue = CheckState.Unchecked;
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

        private async Task RefreshAsync()
        {
            SetBusy(true, "Checking running apps...");

            var ticked = new HashSet<string>(
                _list.CheckedItems.Cast<ListViewItem>().Select(i => ((AppGroup)i.Tag).Name),
                StringComparer.OrdinalIgnoreCase);

            List<AppGroup> groups = await Task.Run(() => AppGrouper.Group(
                ProcessProvider.Snapshot(), ProcessProvider.CurrentSessionId(), ProcessProvider.CurrentProcessId()));

            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                foreach (AppGroup g in groups)
                {
                    var item = new ListViewItem(g.DisplayName) { Tag = g };
                    item.SubItems.Add(ByteFormat.Format(g.MemoryBytes));
                    item.SubItems.Add(Recommender.IsRecommendedToClose(g) ? "\u2605 Close to free memory" : "");
                    item.SubItems.Add(g.IsProtected ? "Part of Windows" : g.HasWindow ? "Open app" : "Background");
                    item.SubItems.Add(g.ProcessCount.ToString());
                    item.SubItems.Add(g.Name + ".exe");
                    if (g.IsProtected)
                    {
                        item.ForeColor = SystemColors.GrayText;
                        item.ToolTipText = "Part of Windows. TidyPC won't close this.";
                    }
                    else
                    {
                        item.ToolTipText = g.HasWindow
                            ? "An app with a window. It will be asked to close normally."
                            : "Runs in the background with no window. It can only be force closed.";
                        item.Checked = ticked.Contains(g.Name);
                    }
                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            ShowMemorySummary(groups);
            SetBusy(false, groups.Count(g => !g.IsProtected) + " apps you can close are running.");
        }

        private void ShowMemorySummary(List<AppGroup> groups)
        {
            List<AppGroup> recommended = groups.Where(Recommender.IsRecommendedToClose).ToList();
            _recommendButton.Visible = recommended.Count > 0;

            long total, used;
            if (SystemMemory.TryGet(out total, out used) && total > 0)
            {
                _summary.Text = "Memory in use: " + ByteFormat.Format(used) + " of " +
                                ByteFormat.Format(total) + " (" + Recommender.Percent(used, total) + "%)";
                _banner.Text = Recommender.MemoryBanner(total, used, recommended);
            }
            else
            {
                _summary.Text = "Memory in use";
                _banner.Text = "";
            }
        }

        /// <summary>Ticks exactly the apps recommended to close.</summary>
        private void SelectRecommended()
        {
            foreach (ListViewItem item in _list.Items)
            {
                var g = (AppGroup)item.Tag;
                item.Checked = Recommender.IsRecommendedToClose(g);
            }
        }

        private async Task CloseSelectedAsync()
        {
            List<AppGroup> chosen = _list.CheckedItems.Cast<ListViewItem>()
                .Select(i => (AppGroup)i.Tag)
                .Where(g => !g.IsProtected)
                .ToList();
            if (chosen.Count == 0)
            {
                MessageBox.Show(this, "Tick at least one app to close.", "TidyPC",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult answer = MessageBox.Show(this,
                "Close these apps?\n\n" + Bullets(chosen) +
                "\nApps with a window are asked to close normally, so you can save your work if they ask. " +
                "If any are still running after a few seconds, TidyPC will ask before forcing them closed.",
                "Close apps", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            SetBusy(true, "Asking apps to close...");
            List<int> ids = chosen.SelectMany(g => g.ProcessIds).ToList();
            await Task.Run(() => AppCloser.RequestClose(ids));

            List<int> still = ids;
            for (int i = 0; i < 10 && still.Count > 0; i++)
            {
                await Task.Delay(500);
                still = await Task.Run(() => AppCloser.StillRunning(ids));
            }

            if (still.Count > 0)
            {
                var stillSet = new HashSet<int>(still);
                List<AppGroup> stuck = chosen.Where(g => g.ProcessIds.Any(stillSet.Contains)).ToList();
                SetBusy(false, "");

                DialogResult force = MessageBox.Show(this,
                    "These apps are still running:\n\n" + Bullets(stuck) +
                    "\nSome may be waiting for you to save your work. Check your taskbar first.\n\n" +
                    "Force close them now? Anything unsaved in them will be lost.",
                    "Force close?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);

                if (force == DialogResult.Yes)
                {
                    SetBusy(true, "Force closing...");
                    await Task.Run(() => AppCloser.ForceClose(still));
                    await Task.Delay(500);
                }
            }

            SetBusy(false, "");
            await RefreshAsync();
        }

        private static string Bullets(IEnumerable<AppGroup> groups)
        {
            var sb = new StringBuilder();
            foreach (AppGroup g in groups)
                sb.AppendLine("   •  " + g.DisplayName + " (" + ByteFormat.Format(g.MemoryBytes) + ")");
            return sb.ToString();
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _refreshButton.Enabled = !busy;
            _recommendButton.Enabled = !busy;
            _closeButton.Enabled = !busy;
            _list.Enabled = !busy;
            _spinner.Visible = busy;
            UseWaitCursor = busy;
            _status.Text = message;
        }
    }
}
