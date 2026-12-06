using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TidyPC.Core
{
    /// <summary>Decides what TidyPC suggests cleaning or closing. It only suggests; the user always confirms.</summary>
    public static class Recommender
    {
        public const long MinCleanBytes = 50L * 1024 * 1024;      // 50 MB
        public const long MinAppBytes = 500L * 1024 * 1024;       // 500 MB
        public const int DiskFullPercent = 85;
        public const int MemoryFullPercent = 80;

        /// <summary>Categories that are the user's call and are never recommended.</summary>
        private static readonly HashSet<string> NeverRecommendClean =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "recycle-bin", "thumbnails" };

        /// <summary>Apps people want left running even when they're big: sync, security, drivers, passwords.</summary>
        private static readonly HashSet<string> KeepRunning = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Cloud sync
            "OneDrive", "Dropbox", "GoogleDriveFS", "iCloudDrive", "iCloudServices",
            // Security
            "MsMpEng", "avp", "avpui", "AvastUI", "AvastSvc", "avgui", "AVGSvc", "bdagent", "bdservicehost",
            "mbam", "MBAMService", "mbamtray", "NortonUI", "NortonSvc", "ccSvcHst", "mcshield", "McUICnt",
            "ekrn", "egui", "SophosUI",
            // Audio and graphics driver helpers
            "RtkAudUService64", "RtkAudioService64", "RAVBg64", "RAVCpl64", "WavesSvc64", "MaxxAudioPro",
            "nvcontainer", "NVDisplay.Container", "NVIDIA Share", "NVIDIA Overlay", "nvsphelper64",
            "igfxEM", "igfxCUIService", "igfxTray", "IntelGraphicsSoftware",
            "RadeonSoftware", "AMDRSServ", "AMDRSSrcExt", "atieclxx",
            // Password managers
            "1Password", "Bitwarden", "KeePass", "KeePassXC", "LastPass", "Dashlane", "NordPass", "Keeper",
        };

        public static bool IsRecommendedCleanup(CleanupCategory category, ScanResult scan)
        {
            if (category == null || scan == null) return false;
            if (NeverRecommendClean.Contains(category.Id)) return false;
            if (scan.Blocked) return false; // e.g. the browser is open, so cleaning would be skipped anyway
            return scan.Bytes >= MinCleanBytes;
        }

        public static bool IsRecommendedToClose(AppGroup app)
        {
            if (app == null || app.IsProtected) return false;
            if (KeepRunning.Contains(app.Name)) return false;
            return app.MemoryBytes >= MinAppBytes;
        }

        public static int Percent(long part, long whole)
        {
            if (whole <= 0) return 0;
            return (int)Math.Round(100.0 * Math.Max(0, part) / whole);
        }

        /// <summary>Banner for the Clean tab.</summary>
        public static string CleanBanner(long recommendedBytes, int recommendedCount, long diskTotal, long diskFree, string driveName)
        {
            string text = recommendedCount > 0
                ? "★ Recommended: free up " + ByteFormat.Format(recommendedBytes) + " by cleaning the " +
                  (recommendedCount == 1 ? "starred item." : recommendedCount + " starred items.")
                : "Nothing big to clean right now.";

            int used = Percent(diskTotal - diskFree, diskTotal);
            if (diskTotal > 0 && used >= DiskFullPercent)
                text += "  Your " + driveName + " drive is " + used + "% full (" + ByteFormat.Format(diskFree) + " free).";
            return text;
        }

        /// <summary>Banner for the Memory tab.</summary>
        public static string MemoryBanner(long memoryTotal, long memoryUsed, IList<AppGroup> recommended)
        {
            int used = Percent(memoryUsed, memoryTotal);
            long freeable = recommended == null ? 0 : recommended.Sum(a => a.MemoryBytes);
            int count = recommended == null ? 0 : recommended.Count;
            string apps = count == 1 ? "the starred app" : "the " + count + " starred apps";

            if (used >= MemoryFullPercent)
            {
                if (count > 0)
                    return "★ Memory is " + used + "% full. Closing " + apps + " would free about " +
                           ByteFormat.Format(freeable) + ".";
                return "Memory is " + used + "% full, but no single app is using a lot. " +
                       "Closing apps you aren't using can still help.";
            }

            if (count > 0)
                return "Memory looks fine (" + used + "% used). If your PC feels slow, " + apps +
                       " use the most (about " + ByteFormat.Format(freeable) + ").";
            return "Memory looks fine (" + used + "% used). Nothing needs closing.";
        }

        /// <summary>Size and free space of the drive Windows is on, e.g. "C:".</summary>
        public static bool TryGetSystemDrive(KnownPaths known, out string name, out long total, out long free)
        {
            name = "C:";
            total = 0;
            free = 0;
            try
            {
                string root = Path.GetPathRoot(known.WindowsDir);
                var drive = new DriveInfo(root);
                if (!drive.IsReady) return false;
                name = root.TrimEnd('\\');
                total = drive.TotalSize;
                free = drive.AvailableFreeSpace;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
