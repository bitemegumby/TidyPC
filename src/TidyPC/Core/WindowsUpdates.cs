using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace TidyPC.Core
{
    /// <summary>Asks the built-in Windows Update Agent what's waiting. It only checks; it never installs.</summary>
    public static class WindowsUpdates
    {
        public static UpdateCheckResult Check()
        {
            var result = new UpdateCheckResult();
            try
            {
                Type sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session", true);
                dynamic session = Activator.CreateInstance(sessionType);
                session.ClientApplicationID = "TidyPC";
                dynamic searcher = session.CreateUpdateSearcher();
                dynamic found = searcher.Search("IsInstalled=0 and IsHidden=0");
                dynamic updates = found.Updates;

                int count = (int)updates.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic u = updates.Item(i);
                    var item = new UpdateItem { Title = (string)u.Title };

                    string severity = (string)u.MsrcSeverity;
                    bool security = !string.IsNullOrEmpty(severity);
                    dynamic categories = u.Categories;
                    int catCount = (int)categories.Count;
                    for (int c = 0; c < catCount; c++)
                    {
                        string name = (string)categories.Item(c).Name;
                        if (string.Equals(name, "Security Updates", StringComparison.OrdinalIgnoreCase)) security = true;
                    }
                    item.IsSecurity = security;

                    // RebootBehavior: 0 never, 1 always requires a restart, 2 can request one (most drivers).
                    try { item.NeedsRestart = (int)u.InstallationBehavior.RebootBehavior == 1; }
                    catch (Exception) { item.NeedsRestart = false; }

                    // BrowseOnly updates are "optional": Windows lists them under Advanced options → Optional updates
                    // and doesn't install them by itself. Most are hardware drivers.
                    try { item.IsOptional = (bool)u.BrowseOnly; }
                    catch (Exception) { item.IsOptional = false; }
                    // Skip optional matches: they include drivers older than the ones installed, which Settings hides.
                    // HP drivers and BIOS are handled properly by the Drivers and BIOS tab (HP Image Assistant).
                    if (item.IsOptional) continue;
                    try { item.IsDriver = (int)u.Type == 2; }
                    catch (Exception) { item.IsDriver = false; }

                    result.Updates.Add(item);
                }
                List<UpdateItem> merged = UpdateSummary.Consolidate(result.Updates);
                result.Updates.Clear();
                result.Updates.AddRange(merged);
                result.Succeeded = true;
            }
            catch (Exception ex)
            {
                result.Succeeded = false;
                result.Error = ex.Message;
            }

            try
            {
                Type infoType = Type.GetTypeFromProgID("Microsoft.Update.SystemInfo", true);
                dynamic info = Activator.CreateInstance(infoType);
                result.RestartPending = (bool)info.RebootRequired;
            }
            catch (Exception)
            {
                result.RestartPending = false;
            }

            return result;
        }

        /// <summary>Opens Settings at Windows Update → Advanced options → Optional updates, where optional drivers are listed.</summary>
        public static void OpenOptionalUpdates()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:windowsupdate-optionalupdates") { UseShellExecute = true });
            }
            catch (Exception)
            {
                OpenSettings(); // older Windows 10 without that page
            }
        }

        /// <summary>Opens Settings at the Windows Update page.</summary>
        public static void OpenSettings()
        {
            Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true });
        }
    }
}
