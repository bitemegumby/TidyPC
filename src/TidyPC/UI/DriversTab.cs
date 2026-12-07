using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using TidyPC.Core.Drivers;

namespace TidyPC.UI
{
    /// <summary>"Drivers and BIOS" tab: compares with HP, NVIDIA and ASUS, and installs with their official installers.</summary>
    internal sealed class DriversTab : UserControl
    {
        private readonly Label _banner;
        private readonly Label _pcLabel;
        private readonly ListView _list;
        private readonly TextBox _notes;
        private readonly Button _checkButton;
        private readonly Button _installButton;
        private readonly Button _supportButton;
        private readonly ProgressBar _spinner;
        private readonly Label _status;
        private PcInfo _pc;
        private bool _busy;

        public DriversTab()
        {
            _banner = CleanTab.MakeBanner();
            _banner.Text = "Reading this PC's details...";

            _pcLabel = new Label
            {
                AutoSize = true,
                Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, Dpi.S(4)),
            };

            var hint = new Label
            {
                AutoSize = true,
                Text = "TidyPC compares your drivers and BIOS with the manufacturer's latest and asks before installing anything. " +
                       "Installs use HP's or NVIDIA's own installers.",
                Margin = new Padding(0, 0, 0, Dpi.S(8)),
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
            _list.Columns.Add("Update", Dpi.S(380));
            _list.Columns.Add("Type", Dpi.S(80));
            _list.Columns.Add("You have", Dpi.S(130));
            _list.Columns.Add("Latest", Dpi.S(130));
            _list.Columns.Add("From", Dpi.S(70));
            _list.ItemCheck += OnItemCheck;
            _list.ItemActivate += (s, e) => OpenInfoForSelected();

            _notes = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = SystemColors.Window,
                ScrollBars = ScrollBars.Vertical,
                Height = Dpi.S(70),
                Margin = new Padding(0, Dpi.S(8), 0, 0),
            };

            _checkButton = CleanTab.MakeButton("Check for updates");
            _checkButton.Click += async (s, e) => await RunSafely(CheckAsync);
            _installButton = CleanTab.MakeButton("Install selected");
            _installButton.Click += async (s, e) => await RunSafely(InstallAsync);
            _installButton.Enabled = false;
            _supportButton = CleanTab.MakeButton("Open support page");
            _supportButton.Click += (s, e) => OpenSupportPage();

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
            bar.Controls.AddRange(new Control[] { _checkButton, _installButton, _supportButton, _spinner, _status });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(80)));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(_banner, 0, 0);
            layout.Controls.Add(_pcLabel, 0, 1);
            layout.Controls.Add(hint, 0, 2);
            layout.Controls.Add(_list, 0, 3);
            layout.Controls.Add(_notes, 0, 4);
            layout.Controls.Add(bar, 0, 5);
            Controls.Add(layout);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            BeginInvoke((MethodInvoker)(async () => await RunSafely(ReadPcAsync)));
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

        private async Task ReadPcAsync()
        {
            SetBusy(true, "Reading this PC's details...");
            _pc = await Task.Run(() => PcInfo.Read());
            DateTime now = DateTime.Now;

            var lines = new StringBuilder(_pc.Summary(now));
            GpuInfo nvidia = _pc.Nvidia;
            if (nvidia != null)
                lines.Append("\n" + nvidia.Name + "  ·  driver " + nvidia.NvidiaVersion + " " + VersionText.Age(nvidia.DriverDate, now));
            _pcLabel.Text = lines.ToString();

            string with = _pc.IsHp ? "HP" : _pc.IsAsusBoard && nvidia != null ? "ASUS and NVIDIA" : _pc.IsAsusBoard ? "ASUS" : nvidia != null ? "NVIDIA" : null;
            _banner.Text = with == null
                ? "Windows Update (Updates tab) keeps this PC's drivers current."
                : "Click Check for updates to compare with " + with + "'s latest.";
            _supportButton.Visible = DriverChecker.SupportPage(_pc) != null;
            SetBusy(false, "");
            _checkButton.Enabled = with != null;
        }

        private async Task CheckAsync()
        {
            if (_pc == null) return;
            SetBusy(true, _pc.IsHp ? "Starting HP Image Assistant..." : "Checking...");
            _banner.Text = "Checking...";
            _list.Items.Clear();
            _notes.Text = "";
            var progress = new Progress<string>(message => _status.Text = message);

            PcInfo pc = _pc;
            DriverCheckResult result = await Task.Run(() => DriverChecker.Check(pc, progress));

            _list.BeginUpdate();
            try
            {
                foreach (DriverUpdate u in result.Updates)
                {
                    var item = new ListViewItem(u.Name) { Tag = u };
                    item.SubItems.Add(u.Kind);
                    item.SubItems.Add(string.IsNullOrEmpty(u.InstalledVersion) ? "-" : u.InstalledVersion);
                    item.SubItems.Add(string.IsNullOrEmpty(u.AvailableVersion) ? "-" : u.AvailableVersion);
                    item.SubItems.Add(u.Source.ToString());
                    item.ToolTipText = u.CanInstall
                        ? "Double-click for details."
                        : "TidyPC can't install this one. Double-click to open the download page.";
                    if (!u.CanInstall) item.ForeColor = SystemColors.GrayText;
                    // BIOS updates are never ticked for you.
                    item.Checked = u.CanInstall && !u.IsBios;
                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            int count = result.Updates.Count;
            bool bios = result.Updates.Any(u => u.IsBios);
            _banner.Text = count == 0
                ? "No driver or BIOS updates found."
                : "★ " + count + (count == 1 ? " update" : " updates") + " available" + (bios ? ", including a BIOS update." : ".");
            _notes.Text = string.Join(Environment.NewLine, result.Notes);
            SetBusy(false, "Last checked " + DateTime.Now.ToShortTimeString() + ".");
        }

        private void OnItemCheck(object sender, ItemCheckEventArgs e)
        {
            var u = _list.Items[e.Index].Tag as DriverUpdate;
            if (u != null && !u.CanInstall && e.NewValue == CheckState.Checked) e.NewValue = CheckState.Unchecked;
        }

        private async Task InstallAsync()
        {
            List<DriverUpdate> chosen = _list.CheckedItems.Cast<ListViewItem>()
                .Select(i => (DriverUpdate)i.Tag).Where(u => u.CanInstall).ToList();
            if (chosen.Count == 0)
            {
                MessageBox.Show(this, "Tick at least one update to install.", "TidyPC", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool bios = chosen.Any(u => u.IsBios);
            var text = new StringBuilder("Install these updates?\n\n");
            foreach (DriverUpdate u in chosen)
                text.AppendLine("   •  " + u.Name + " (" + u.AvailableVersion + ")");
            text.Append("\nSave your work first. Your screen may flicker while drivers install.");
            if (bios)
                text.Append("\n\nBIOS UPDATE: plug in the laptop's charger, close your apps, and don't turn off the PC. " +
                            "It will restart, possibly more than once, to finish. If you use BitLocker, keep your recovery key handy.");

            DialogResult answer = MessageBox.Show(this, text.ToString(), "Install updates", MessageBoxButtons.YesNo,
                bios ? MessageBoxIcon.Warning : MessageBoxIcon.Question,
                bios ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1);
            if (answer != DialogResult.Yes) return;

            var progress = new Progress<string>(message => _status.Text = message);
            var outcome = new StringBuilder();
            bool restart = false;
            bool failed = false;

            List<DriverUpdate> hp = chosen.Where(u => u.Source == DriverSource.HP).ToList();
            if (hp.Count > 0)
            {
                SetBusy(true, "Starting HP Image Assistant...");
                int code = await Task.Run(() => Hpia.Install(hp.Select(u => u.SoftPaqId), progress));
                outcome.AppendLine("HP: " + Hpia.Describe(code));
                restart |= Hpia.NeedsRestart(code) || (code == 0 && hp.Any(u => u.IsBios));
                failed |= code != 0 && code != 3010;
            }

            foreach (DriverUpdate u in chosen.Where(x => x.Source == DriverSource.NVIDIA))
            {
                SetBusy(true, "Downloading the NVIDIA driver...");
                try
                {
                    DriverUpdate update = u;
                    await Task.Run(() => NvidiaDrivers.Install(update, progress));
                    outcome.AppendLine("NVIDIA: the installer is open. Follow its steps to finish (choose Express if unsure).");
                }
                catch (Exception ex)
                {
                    failed = true;
                    outcome.AppendLine("NVIDIA: " + ex.Message);
                }
            }
            SetBusy(false, "");

            if (failed) outcome.Append("\nYou can install manually from the manufacturer's page: click Open support page.");
            MessageBox.Show(this, outcome.ToString().Trim(), "Install updates", MessageBoxButtons.OK,
                failed ? MessageBoxIcon.Warning : MessageBoxIcon.Information);

            if (restart &&
                MessageBox.Show(this, "Restart the PC now to finish installing?\n\nSave your work first.", "Restart",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 10") { UseShellExecute = false, CreateNoWindow = true });
            }

            _list.Items.Clear();
            _banner.Text = "Click Check for updates to see what's left.";
        }

        private void OpenInfoForSelected()
        {
            if (_list.SelectedItems.Count == 0) return;
            var u = _list.SelectedItems[0].Tag as DriverUpdate;
            string url = u == null ? null : u.InfoUrl ?? (_pc == null ? null : DriverChecker.SupportPage(_pc));
            if (url != null) TryOpen(url);
        }

        private void OpenSupportPage()
        {
            if (_pc == null) return;
            string url = DriverChecker.SupportPage(_pc);
            if (url == null) return;

            if (_pc.IsHp && !string.IsNullOrWhiteSpace(_pc.SerialNumber))
            {
                try { Clipboard.SetText(_pc.SerialNumber); } catch (Exception) { /* clipboard busy */ }
                MessageBox.Show(this, "HP's page will ask for your serial number. It's " + _pc.SerialNumber +
                                      " and has been copied, so you can paste it.", "TidyPC",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (_pc.IsAsusBoard && !string.IsNullOrWhiteSpace(_pc.BoardProduct))
            {
                try { Clipboard.SetText(_pc.BoardProduct); } catch (Exception) { /* clipboard busy */ }
                MessageBox.Show(this, "Search ASUS's page for your motherboard: " + _pc.BoardProduct +
                                      " (copied, so you can paste it). Your BIOS version is " + _pc.BiosVersion + ".", "TidyPC",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            TryOpen(url);
        }

        private void TryOpen(string url)
        {
            try
            {
                Web.Open(url);
            }
            catch (Exception)
            {
                MessageBox.Show(this, "Couldn't open the browser. The address is:\n\n" + url, "TidyPC",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _checkButton.Enabled = !busy;
            _installButton.Enabled = !busy && _list.Items.Count > 0;
            _supportButton.Enabled = !busy;
            _list.Enabled = !busy;
            _spinner.Visible = busy;
            UseWaitCursor = busy;
            _status.Text = message;
        }
    }
}
