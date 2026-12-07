using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using TidyPC.Core;
using TidyPC.Desktop.Core;

namespace TidyPC.Desktop.UI
{
    /// <summary>"Memory" tab: see what's using memory and close what you don't need.</summary>
    internal sealed class MemoryView : DockPanel
    {
        private readonly TextBlock _summary = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new Avalonia.Thickness(0, 0, 0, 4) };
        private readonly TextBlock _banner = Ui.Banner();
        private readonly SimpleTable _table;
        private readonly Button _refreshButton;
        private readonly Button _recommendButton;
        private readonly Button _closeButton;
        private readonly ProgressBar _spinner = Ui.Spinner();
        private readonly TextBlock _status = Ui.Status();
        private bool _busy;
        private bool _started;

        public MemoryView()
        {
            var top = new StackPanel();
            top.Children.Add(_summary);
            top.Children.Add(_banner);
            top.Children.Add(Ui.Text("Tick apps you don't need, then click Close selected. " +
                                     "Parts of the system are hidden and can't be closed here."));

            _table = new SimpleTable(true, ("App", 0, false), ("Memory", 90, true), ("Tip", 180, false),
                ("Type", 110, false), ("Processes", 80, true));

            _refreshButton = Ui.Button("Refresh", async (_, _) => await RunSafely(RefreshAsync));
            _recommendButton = Ui.Button("Select recommended", (_, _) => SelectRecommended());
            _closeButton = Ui.Button("Close selected", async (_, _) => await RunSafely(CloseSelectedAsync));

            Ui.Layout(this, top, _table, Ui.Bar(_refreshButton, _recommendButton, _closeButton, _spinner, _status));

            Loaded += async (_, _) =>
            {
                if (_started) return;
                _started = true;
                await RunSafely(RefreshAsync);
            };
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
                await Dialogs.Tell(this, "TidyPC", "Something went wrong:\n\n" + ex.Message);
            }
        }

        private async Task RefreshAsync()
        {
            SetBusy(true, "Checking running apps...");
            var ticked = new HashSet<string>(_table.Rows.Where(r => r.IsChecked).Select(r => ((AppGroup)r.Tag).Name));

            var (groups, total, used, hasMemory) = await Task.Run(() =>
            {
                List<AppGroup> g = ProcessGrouping.Group(ProcessLister.Snapshot(), ProcessLister.CurrentUid(),
                    ProcessLister.CurrentPid(), Os.Current);
                bool ok = SystemMemory.TryGet(out long t, out long u);
                return (g, t, u, ok);
            });

            List<AppGroup> visible = groups.Where(g => !g.IsProtected).ToList();
            List<AppGroup> recommended = visible.Where(Recommender.IsRecommendedToClose).ToList();

            _table.Quiet = true;
            _table.Clear();
            foreach (AppGroup g in visible)
            {
                TableRow row = _table.Add(g, g.Name, ByteFormat.Format(g.MemoryBytes),
                    Recommender.IsRecommendedToClose(g) ? "★ Close to free memory" : "",
                    g.HasWindow ? "App" : "Background", g.ProcessCount.ToString());
                row.IsChecked = ticked.Contains(g.Name);
                ToolTip.SetTip(row.Root, g.HasWindow
                    ? "It will be asked to quit normally."
                    : "A background tool with no window. It may only close if forced.");
            }
            _table.Quiet = false;

            if (hasMemory)
            {
                _summary.Text = "Memory in use: " + ByteFormat.Format(used) + " of " + ByteFormat.Format(total) +
                                " (" + Recommender.Percent(used, total) + "%)";
                _banner.Text = Recommender.MemoryBanner(total, used, recommended);
            }
            else
            {
                _summary.Text = "Memory in use";
                _banner.Text = "";
            }
            _recommendButton.IsVisible = recommended.Count > 0;

            SetBusy(false, visible.Count + " apps you can close are running.");
        }

        private void SelectRecommended()
        {
            foreach (TableRow row in _table.Rows)
                row.IsChecked = Recommender.IsRecommendedToClose((AppGroup)row.Tag);
        }

        private async Task CloseSelectedAsync()
        {
            List<AppGroup> chosen = _table.Rows.Where(r => r.IsChecked).Select(r => (AppGroup)r.Tag)
                .Where(a => !a.IsProtected).ToList();
            if (chosen.Count == 0)
            {
                await Dialogs.Tell(this, "TidyPC", "Tick at least one app to close.");
                return;
            }

            string message = "Close these apps?\n\n" +
                             Ui.Bullets(chosen.Select(a => a.Name + " (" + ByteFormat.Format(a.MemoryBytes) + ")")) +
                             "\n\nThey'll be asked to quit normally, so you can save your work if they ask. " +
                             "If any are still running after a few seconds, TidyPC will ask before forcing them closed.";
            if (!await Dialogs.Ask(this, "Close apps", message, "Close", "Cancel")) return;

            SetBusy(true, "Asking apps to close...");
            if (Os.Current == OsKind.Mac) AppCloser.RequestClose(chosen); // talks to macOS on this thread
            else await Task.Run(() => AppCloser.RequestClose(chosen));

            List<int> pids = chosen.SelectMany(a => a.Pids).ToList();
            List<int> still = pids;
            for (int i = 0; i < 10 && still.Count > 0; i++)
            {
                await Task.Delay(500);
                still = await Task.Run(() => AppCloser.StillRunning(pids));
            }

            if (still.Count > 0)
            {
                var stillSet = new HashSet<int>(still);
                List<AppGroup> stuck = chosen.Where(a => a.Pids.Any(stillSet.Contains)).ToList();
                SetBusy(false, "");

                string warn = "These apps are still running:\n\n" + Ui.Bullets(stuck.Select(a => a.Name)) +
                              "\n\nSome may be waiting for you to save your work. Check them first.\n\n" +
                              "Force quit them now? Anything unsaved in them will be lost.";
                if (await Dialogs.Ask(this, "Force quit?", warn, "Force quit", "Cancel", careful: true))
                {
                    SetBusy(true, "Force quitting...");
                    await Task.Run(() => AppCloser.ForceClose(stuck, stillSet));
                    await Task.Delay(500);
                }
            }

            SetBusy(false, "");
            await RefreshAsync();
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _refreshButton.IsEnabled = !busy;
            _recommendButton.IsEnabled = !busy;
            _closeButton.IsEnabled = !busy;
            _table.IsEnabled = !busy;
            _spinner.IsVisible = busy;
            _status.Text = message;
        }
    }
}
