using System;
using System.Collections.Generic;

namespace TidyPC.Core
{
    /// <summary>Parts of Windows that must never be closed from TidyPC.</summary>
    public static class ProtectedProcesses
    {
        private static readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Core of Windows: closing these can crash or log out the PC.
            "System", "Idle", "Registry", "Memory Compression", "Secure System",
            "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "lsm",
            "svchost", "dwm", "fontdrvhost", "conhost", "dllhost", "sihost", "taskhostw",
            "WUDFHost", "audiodg", "spoolsv", "ctfmon", "RuntimeBroker", "smartscreen",
            "WmiPrvSE", "SgrmBroker", "MsMpEng", "NisSrv", "MpDefenderCoreService",
            "SecurityHealthService", "SecurityHealthSystray", "SearchIndexer",
            // The desktop, taskbar and Start menu.
            "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp",
            "TextInputHost", "ApplicationFrameHost", "LockApp", "Widgets", "WidgetService",
            "ShellHost", "UserOOBEBroker", "SystemSettingsBroker",
            // TidyPC itself.
            "TidyPC",
        };

        public static bool IsProtected(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return true;
            string name = processName.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            return Names.Contains(name);
        }
    }
}
