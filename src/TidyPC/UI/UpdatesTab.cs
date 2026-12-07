using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using TidyPC.Core;

namespace TidyPC.UI
{
    /// <summary>"Updates" tab: checks Windows Update and opens it to install.</summary>
    internal sealed class UpdatesTab : UserControl
    {
        private readonly Label _banner;
        private readonly ListView _list;
        private readonly Button _checkButton;
        private readonly Button _openButton;
        private readonly Button _optionalButton;
        private readonly ProgressBar _spinner;
        private readonly Label _status;
        private bool _busy;

        public UpdatesTab()
        {
            _banner = CleanTab.MakeBanner();

            var hint = new Label
            {
                AutoSize = true,
                Text = "TidyPC only checks. Installing is done by Windows Update itself, which handles restarts safely.",
                Margin = new Padding(0, 0, 0, Dpi.S(10)),
            };

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                ShowItemToolTips = true,
            };
            _list.Columns.Add("Waiting update", Dpi.S(560));
            _list.Columns.Add("Type", Dpi.S(130));
            _list.Columns.Add("Restart", Dpi.S(90));

            _checkButton = CleanTab.MakeButton("Check again");
            _checkButton.Click += async (s, e) => await CheckAsync();

            _openButton = CleanTab.MakeButton("Open updater");
            _openButton.Click += (s, e) => OpenUpdater(optional: false);
            _optionalButton = CleanTab.MakeButton("Open optional updates");
            _optionalButton.Click += (s, e) => OpenUpdater(optional: true);
            _optionalButton.Visible = false;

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
            bar.Controls.AddRange(new Control[] { _checkButton, _openButton, _optionalButton, _spinner, _status });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(_banner, 0, 0);
            layout.Controls.Add(hint, 0, 1);
            layout.Controls.Add(_list, 0, 2);
            layout.Controls.Add(bar, 0, 3);
            Controls.Add(layout);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Runs the first time the Updates tab is opened.
            BeginInvoke((MethodInvoker)(async () => await CheckAsync()));
        }

        private async Task CheckAsync()
        {
            if (_busy) return;
            SetBusy(true, "Checking for updates. This can take a minute...");
            _banner.Text = "Checking...";
            _list.Items.Clear();

            UpdateCheckResult result;
            try
            {
                result = await Task.Run(() => WindowsUpdates.Check());
            }
            catch (Exception ex)
            {
                result = new UpdateCheckResult { Succeeded = false, Error = ex.Message };
            }

            _banner.Text = UpdateSummary.Headline(result, "Windows");
            _list.BeginUpdate();
            try
            {
                foreach (UpdateItem u in result.Updates)
                {
                    string title = (u.Title ?? "(unnamed update)") + (u.Count > 1 ? "  \u00d7" + u.Count : "");
                    var item = new ListViewItem(title);
                    item.SubItems.Add(u.IsOptional ? (u.IsDriver ? "Optional driver" : "Optional") : u.IsSecurity ? "Security" : "Update");
                    item.SubItems.Add(u.NeedsRestart ? "Yes" : "");
                    if (u.IsOptional)
                    {
                        item.ForeColor = SystemColors.GrayText;
                        item.ToolTipText = "Optional: Windows lists this under Advanced options \u2192 Optional updates. " +
                                           "Only install it if a device isn't working right.";
                    }
                    else if (u.Count > 1)
                    {
                        item.ToolTipText = "Listed " + u.Count + " times by Windows, once for each matching device.";
                    }
                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            _optionalButton.Visible = result.Updates.Any(u => u.IsOptional);
            SetBusy(false, result.Succeeded ? "Last checked " + DateTime.Now.ToShortTimeString() + "." : "");
        }

        private void OpenUpdater(bool optional)
        {
            try
            {
                if (optional) WindowsUpdates.OpenOptionalUpdates();
                else WindowsUpdates.OpenSettings();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't open Windows Update:\n\n" + ex.Message +
                                      "\n\nOpen Settings and choose Windows Update.", "TidyPC",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _checkButton.Enabled = !busy;
            _spinner.Visible = busy;
            _status.Text = message;
        }
    }
}
