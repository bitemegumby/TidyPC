using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using TidyPC.Core;
using TidyPC.Desktop.Core;

namespace TidyPC.Desktop.UI
{
    /// <summary>"Clean up storage" tab: scan, tick, clean.</summary>
    internal sealed class CleanView : DockPanel
    {
        private readonly TextBlock _banner = Ui.Banner();
        private readonly SimpleTable _table;
        private readonly Button _scanButton;
        private readonly Button _recommendButton;
        private readonly Button _cleanButton;
        private readonly ProgressBar _spinner = Ui.Spinner();
        private readonly TextBlock _status = Ui.Status();
        private readonly Dictionary<string, ScanResult> _scans = new();
        private UnixPaths _paths = UnixPaths.Current();
        private bool _busy;
        private bool _started;

        public CleanView()
        {
            var top = new StackPanel();
            top.Children.Add(_banner);
            top.Children.Add(Ui.Text("Tick what you want to remove, then click Clean selected. " +
                                     "Your own files (Documents, Desktop, Downloads, Pictures) are never touched."));

            _table = new SimpleTable(true, ("What", 220, false), ("Size", 90, true), ("Tip", 130, false), ("Details", 0, false));
            _table.CheckedChanged += () => { if (!_busy) ShowTotal(); };

            _scanButton = Ui.Button("Scan again", async (_, _) => await RunSafely(ScanAsync));
            _recommendButton = Ui.Button("Select recommended", (_, _) => SelectRecommended());
            _cleanButton = Ui.Button("Clean selected", async (_, _) => await RunSafely(CleanAsync));

            Ui.Layout(this, top, _table, Ui.Bar(_scanButton, _recommendButton, _cleanButton, _spinner, _status));

            Loaded += async (_, _) =>
            {
                if (_started) return;
                _started = true;
                await RunSafely(ScanAsync);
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

        private async Task ScanAsync()
        {
            SetBusy(true, "Looking for junk files...");
            _banner.Text = "Scanning...";

            var ticked = _table.Rows.ToDictionary(r => ((CleanupCategory)r.Tag).Id, r => r.IsChecked);
            _paths = UnixPaths.Current();
            UnixPaths paths = _paths;
            List<CleanupCategory> categories = await Task.Run(() => CleanupCatalog.Build(paths));

            _scans.Clear();
            _table.Clear();
            _table.Quiet = true;
            foreach (CleanupCategory cat in categories)
            {
                TableRow row = _table.Add(cat, cat.Name, "...", "", cat.Description);
                row.IsChecked = ticked.TryGetValue(cat.Id, out bool was) ? was : cat.CheckedByDefault;
                ToolTip.SetTip(row.Root, cat.Description);
            }
            _table.Quiet = false;

            foreach (TableRow row in _table.Rows)
            {
                var cat = (CleanupCategory)row.Tag;
                SetBusy(true, "Checking " + cat.Name + "...");
                ScanResult r = await Task.Run(() => SafeScan(cat));
                _scans[cat.Id] = r;
                row.Cells[1].Text = ByteFormat.Format(r.Bytes);
                row.Cells[2].Text = Recommender.IsRecommendedCleanup(cat, r) ? "★ Recommended" : "";
                row.Cells[3].Text = r.Note ?? cat.Description;
            }

            ShowRecommendation();
            SetBusy(false, "");
        }

        private async Task CleanAsync()
        {
            List<CleanupCategory> chosen = _table.Rows.Where(r => r.IsChecked).Select(r => (CleanupCategory)r.Tag).ToList();
            if (chosen.Count == 0)
            {
                await Dialogs.Tell(this, "TidyPC", "Tick at least one item to clean.");
                return;
            }

            bool needsPassword = chosen.Any(c => c.NeedsAdmin);
            string message =
                "TidyPC will permanently delete about " + ByteFormat.Format(SelectedBytes()) + " from:\n\n" +
                Ui.Bullets(chosen.Select(c => c.Name)) +
                "\n\nYour own files (Documents, Desktop, Downloads, Pictures) are never touched." +
                (needsPassword ? "\n\nSome items need your password. Ubuntu will ask for it once." : "") +
                "\n\nContinue?";
            if (!await Dialogs.Ask(this, "Clean up", message, "Clean", "Cancel")) return;

            var total = new CleanResult();
            foreach (CleanupCategory cat in chosen.Where(c => !c.NeedsAdmin))
            {
                SetBusy(true, "Cleaning " + cat.Name + "...");
                total.Add(await Task.Run(() => SafeClean(cat)));
            }

            List<CleanupCategory> adminOnes = chosen.Where(c => c.NeedsAdmin).ToList();
            if (adminOnes.Count > 0)
            {
                SetBusy(true, "Waiting for your password...");
                long before = adminOnes.Sum(c => _scans.TryGetValue(c.Id, out ScanResult s) ? s.Bytes : 0);
                string script = CleanupCatalog.AdminScript(adminOnes);
                var (ok, error) = await Task.Run(() =>
                {
                    bool done = AdminRunner.Run(script, out string err);
                    return (done, err);
                });

                if (ok)
                {
                    long after = await Task.Run(() => adminOnes.Sum(c => SafeScan(c).Bytes));
                    total.BytesFreed += Math.Max(0, before - after);
                }
                else
                {
                    total.Notes.Add("Skipped the items that need your password: " + error);
                }
            }
            SetBusy(false, "");

            var summary = new StringBuilder("Done! Freed " + ByteFormat.Format(total.BytesFreed) + ".");
            if (total.FilesSkipped > 0)
                summary.Append("\n\n" + total.FilesSkipped + " files were in use and were left alone. That's normal.");
            List<string> notes = total.Notes.Distinct().ToList();
            if (notes.Count > 0) summary.Append("\n\n" + string.Join("\n", notes));
            await Dialogs.Tell(this, "Clean up", summary.ToString());

            await ScanAsync();
        }

        private static ScanResult SafeScan(CleanupCategory cat)
        {
            try { return cat.Scan(); }
            catch (Exception ex) { return new ScanResult { Note = "Couldn't check this: " + ex.Message, Blocked = true }; }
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

        private bool IsRecommended(TableRow row)
        {
            var cat = (CleanupCategory)row.Tag;
            return _scans.TryGetValue(cat.Id, out ScanResult r) && Recommender.IsRecommendedCleanup(cat, r);
        }

        private void ShowRecommendation()
        {
            List<TableRow> recommended = _table.Rows.Where(IsRecommended).ToList();
            long bytes = recommended.Sum(r => _scans[((CleanupCategory)r.Tag).Id].Bytes);
            Recommender.TryGetHomeDisk(_paths.Home, out long total, out long free);
            _banner.Text = Recommender.CleanBanner(bytes, recommended.Count, total, free);
            _recommendButton.IsVisible = recommended.Count > 0;
        }

        private void SelectRecommended()
        {
            _table.Quiet = true;
            foreach (TableRow row in _table.Rows) row.IsChecked = IsRecommended(row);
            _table.Quiet = false;
            ShowTotal();
        }

        private long SelectedBytes() =>
            _table.Rows.Where(r => r.IsChecked)
                .Sum(r => _scans.TryGetValue(((CleanupCategory)r.Tag).Id, out ScanResult s) ? s.Bytes : 0);

        private void ShowTotal() =>
            _status.Text = "Ticked items: about " + ByteFormat.Format(SelectedBytes()) + " can be freed.";

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _scanButton.IsEnabled = !busy;
            _recommendButton.IsEnabled = !busy;
            _cleanButton.IsEnabled = !busy;
            _table.IsEnabled = !busy;
            _spinner.IsVisible = busy;
            if (busy) _status.Text = message;
            else ShowTotal();
        }
    }
}
