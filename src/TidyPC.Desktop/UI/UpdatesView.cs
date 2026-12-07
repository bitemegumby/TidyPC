using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using TidyPC.Core;
using TidyPC.Desktop.Core;

namespace TidyPC.Desktop.UI
{
    /// <summary>"Updates" tab: checks for system updates and opens the system's updater to install them.</summary>
    internal sealed class UpdatesView : DockPanel
    {
        private readonly TextBlock _banner = Ui.Banner();
        private readonly SimpleTable _table;
        private readonly Button _checkButton;
        private readonly ProgressBar _spinner = Ui.Spinner();
        private readonly TextBlock _status = Ui.Status();
        private bool _busy;
        private bool _started;

        public UpdatesView()
        {
            string updater = Os.Current == OsKind.Mac ? "Software Update" : "Software Updater";
            var top = new StackPanel();
            top.Children.Add(_banner);
            top.Children.Add(Ui.Text("TidyPC only checks. Installing is done by " + updater +
                                     " itself, which handles restarts safely."));

            _table = new SimpleTable(false, ("Waiting update", 0, false), ("Type", 110, false), ("Restart", 90, false));

            _checkButton = Ui.Button("Check again", async (_, _) => await CheckAsync());
            Button open = Ui.Button("Open updater", async (_, _) => await OpenUpdaterAsync());

            Ui.Layout(this, top, _table, Ui.Bar(_checkButton, open, _spinner, _status));

            Loaded += async (_, _) =>
            {
                if (_started) return;
                _started = true;
                await CheckAsync();
            };
        }

        private async Task CheckAsync()
        {
            if (_busy) return;
            _busy = true;
            _checkButton.IsEnabled = false;
            _spinner.IsVisible = true;
            _status.Text = "Checking for updates. This can take a minute...";
            _banner.Text = "Checking...";
            _table.Clear();

            UpdateCheckResult result;
            try
            {
                result = await Task.Run(() => SystemUpdates.Check());
            }
            catch (Exception ex)
            {
                result = new UpdateCheckResult { Succeeded = false, Error = ex.Message };
            }

            _banner.Text = UpdateSummary.Headline(result, Os.FriendlyName);
            foreach (UpdateItem u in result.Updates)
                _table.Add(u, u.Title ?? "(unnamed update)", u.IsSecurity ? "Security" : "Update", u.NeedsRestart ? "Likely" : "");

            _status.Text = result.Succeeded ? "Last checked " + DateTime.Now.ToShortTimeString() + "." : "";
            _spinner.IsVisible = false;
            _checkButton.IsEnabled = true;
            _busy = false;
        }

        private async Task OpenUpdaterAsync()
        {
            if (!SystemUpdates.OpenUpdater())
            {
                string where = Os.Current == OsKind.Mac
                    ? "Open System Settings and choose General → Software Update."
                    : "Open the Software Updater app from your app list.";
                await Dialogs.Tell(this, "TidyPC", "Couldn't open the updater.\n\n" + where);
            }
        }
    }
}
