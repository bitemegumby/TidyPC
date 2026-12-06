using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TidyPC.Core
{
    /// <summary>Everything the Clean tab offers, in display order.</summary>
    public static class CleanupCatalog
    {
        private static readonly TimeSpan OneDay = TimeSpan.FromHours(24);

        public static List<CleanupCategory> Build(KnownPaths k)
        {
            var list = new List<CleanupCategory>();

            list.Add(new FolderCategory(k, "user-temp", "Your temporary files",
                "Leftovers apps put in your Temp folder. Files from the last 24 hours are kept in case something is using them.",
                true, new[] { new FolderTarget(k.Temp) }, OneDay));

            list.Add(new FolderCategory(k, "windows-temp", "Windows temporary files",
                "Leftovers in C:\\Windows\\Temp from installers and updates. Files from the last 24 hours are kept.",
                true, new[] { new FolderTarget(Path.Combine(k.WindowsDir, "Temp")) }, OneDay));

            list.Add(new RecycleBinCategory());

            AddChromiumCache(list, k, "chrome-cache", "Chrome", "chrome",
                Path.Combine(k.LocalAppData, "Google", "Chrome", "User Data"));
            AddChromiumCache(list, k, "edge-cache", "Microsoft Edge", "msedge",
                Path.Combine(k.LocalAppData, "Microsoft", "Edge", "User Data"));
            AddFirefoxCache(list, k);

            list.Add(new FolderCategory(k, "windows-update", "Windows Update leftovers",
                "Update files Windows already downloaded and installed. Windows fetches them again if it ever needs them.",
                true, new[] { new FolderTarget(Path.Combine(k.WindowsDir, "SoftwareDistribution", "Download")) },
                TimeSpan.Zero, servicesToPause: new[] { "wuauserv" }));

            list.Add(new FolderCategory(k, "delivery-optimization", "Delivery Optimization files",
                "Copies of updates Windows keeps to share with other PCs. Safe to remove.",
                true, new[]
                {
                    new FolderTarget(Path.Combine(k.WindowsDir, "ServiceProfiles", "NetworkService", "AppData",
                        "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")),
                },
                TimeSpan.Zero, servicesToPause: new[] { "DoSvc" }));

            list.Add(new FolderCategory(k, "crash-reports", "Crash dumps and error reports",
                "Reports saved when apps crashed. Only useful to developers.",
                true, new[]
                {
                    new FolderTarget(Path.Combine(k.LocalAppData, "CrashDumps")),
                    new FolderTarget(Path.Combine(k.LocalAppData, "Microsoft", "Windows", "WER", "ReportArchive")),
                    new FolderTarget(Path.Combine(k.LocalAppData, "Microsoft", "Windows", "WER", "ReportQueue")),
                    new FolderTarget(Path.Combine(k.ProgramData, "Microsoft", "Windows", "WER", "ReportArchive")),
                    new FolderTarget(Path.Combine(k.ProgramData, "Microsoft", "Windows", "WER", "ReportQueue")),
                },
                TimeSpan.Zero));

            list.Add(new FolderCategory(k, "thumbnails", "Thumbnail cache",
                "Small previews of your pictures and videos. Windows rebuilds them, so folders may load a little slower at first.",
                false, new[]
                {
                    new FolderTarget(Path.Combine(k.LocalAppData, "Microsoft", "Windows", "Explorer"),
                        "thumbcache_*.db", recursive: false),
                },
                TimeSpan.Zero));

            return list;
        }

        /// <summary>Chrome and Edge keep one cache per profile ("Default", "Profile 1", ...).</summary>
        private static void AddChromiumCache(List<CleanupCategory> list, KnownPaths k, string id,
            string appName, string processName, string userDataDir)
        {
            var targets = new List<FolderTarget>();
            foreach (string profile in SafeSubdirectories(userDataDir))
            {
                string name = Path.GetFileName(profile);
                if (name != "Default" && !name.StartsWith("Profile ", StringComparison.Ordinal)) continue;
                targets.Add(new FolderTarget(Path.Combine(profile, "Cache")));
                targets.Add(new FolderTarget(Path.Combine(profile, "Code Cache")));
                targets.Add(new FolderTarget(Path.Combine(profile, "GPUCache")));
            }
            if (targets.Count == 0) return; // browser not installed

            list.Add(new FolderCategory(k, id, appName + " cache",
                "Copies of websites " + appName + " saved to load pages faster. Your passwords, history, bookmarks and sign-ins are not touched.",
                true, targets, TimeSpan.Zero,
                blockingProcesses: new[] { processName }, blockingAppName: appName));
        }

        private static void AddFirefoxCache(List<CleanupCategory> list, KnownPaths k)
        {
            string profiles = Path.Combine(k.LocalAppData, "Mozilla", "Firefox", "Profiles");
            List<FolderTarget> targets = SafeSubdirectories(profiles)
                .Select(p => new FolderTarget(Path.Combine(p, "cache2")))
                .ToList();
            if (targets.Count == 0) return;

            list.Add(new FolderCategory(k, "firefox-cache", "Firefox cache",
                "Copies of websites Firefox saved to load pages faster. Your passwords, history, bookmarks and sign-ins are not touched.",
                true, targets, TimeSpan.Zero,
                blockingProcesses: new[] { "firefox" }, blockingAppName: "Firefox"));
        }

        private static IEnumerable<string> SafeSubdirectories(string dir)
        {
            try
            {
                return Directory.Exists(dir) ? Directory.GetDirectories(dir) : new string[0];
            }
            catch (Exception)
            {
                return new string[0];
            }
        }
    }
}
