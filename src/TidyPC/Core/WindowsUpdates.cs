using System;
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

                    try { item.NeedsRestart = (int)u.InstallationBehavior.RebootBehavior != 0; }
                    catch (Exception) { item.NeedsRestart = false; }

                    result.Updates.Add(item);
                }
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

        /// <summary>Opens Settings at the Windows Update page.</summary>
        public static void OpenSettings()
        {
            Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true });
        }
    }
}
