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
        private readonly Button _installButton;
        private int _waiting;
        private readonly ProgressBar _spinner = Ui.Spinner();
        private readonly TextBlock _status = Ui.Status();
        private bool _busy;
        private bool _started;

        public UpdatesView()
        {
            string updater = Os.Current == OsKind.Mac ? "Software Update" : "Software Updater";
            var top = new StackPanel();
            top.Children.Add(_banner);
            top.Children.Add(Ui.Text(SystemUpdates.CanInstall
                ? "Install updates uses Ubuntu's own updater (apt) and asks for your password. It never removes anything."
                : "TidyPC only checks. Installing is done by " + updater + " itself, which handles restarts safely."));

            _table = new SimpleTable(false, ("Waiting update", 0, false), ("Type", 110, false), ("Restart", 90, false));

            _checkButton = Ui.Button("Check again", async (_, _) => await CheckAsync());
            Button open = Ui.Button("Open updater", async (_, _) => await OpenUpdaterAsync());
            _installButton = Ui.Button("Install updates", async (_, _) => await InstallAsync());
            _installButton.IsVisible = false;

            Ui.Layout(this, top, _table, Ui.Bar(_checkButton, _installButton, open, _spinner, _status));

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

            _waiting = result.Succeeded ? result.Updates.Count : 0;
            _installButton.IsVisible = SystemUpdates.CanInstall && _waiting > 0;
            _status.Text = result.Succeeded ? "Last checked " + DateTime.Now.ToShortTimeString() + "." : "";
            _spinner.IsVisible = false;
            _checkButton.IsEnabled = true;
            _busy = false;
        }

        private async Task InstallAsync()
        {
            if (_busy || _waiting == 0) return;
            string message = "Install " + (_waiting == 1 ? "the waiting update" : "all " + _waiting + " waiting updates") + "?\n\n" +
                             "Ubuntu will ask for your password. This can take several minutes, and some apps may need " +
                             "to be reopened afterwards. Keep the computer on and plugged in until it's done.";
            if (!await Dialogs.Ask(this, "Install updates", message, "Install", "Cancel")) return;

            _busy = true;
            _checkButton.IsEnabled = false;
            _installButton.IsEnabled = false;
            _spinner.IsVisible = true;
            _status.Text = "Installing updates. This can take a while...";

            SystemUpdates.InstallResult result;
            try { result = await Task.Run(() => SystemUpdates.InstallLinux()); }
            catch (Exception ex) { result = new SystemUpdates.InstallResult { Error = ex.Message }; }

            _spinner.IsVisible = false;
            _checkButton.IsEnabled = true;
            _installButton.IsEnabled = true;
            _busy = false;

            if (!result.Cancelled)
            {
                string text = result.Succeeded ? "Updates installed." : "Some updates didn't install: " + result.Error;
                if (result.RestartNeeded) text += "\n\nRestart the computer to finish.";
                await Dialogs.Tell(this, "Install updates", text);
            }
            await CheckAsync();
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
