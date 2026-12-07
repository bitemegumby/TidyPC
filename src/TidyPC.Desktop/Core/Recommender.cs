using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TidyPC.Core;

namespace TidyPC.Desktop.Core
{
    /// <summary>What TidyPC suggests. Same rules as the Windows app: it only suggests; the user confirms.</summary>
    public static class Recommender
    {
        public const long MinCleanBytes = 50L * 1024 * 1024;   // 50 MB
        public const long MinAppBytes = 500L * 1024 * 1024;    // 500 MB
        public const int DiskFullPercent = 85;
        public const int MemoryFullPercent = 80;

        private static readonly HashSet<string> NeverRecommendClean = new(StringComparer.Ordinal) { "trash", "thumbnails" };

        /// <summary>Apps people want left running even when big: sync, security, password managers, drivers.</summary>
        private static readonly HashSet<string> KeepRunning = new(StringComparer.OrdinalIgnoreCase)
        {
            "Dropbox", "Google Drive", "OneDrive", "iCloud", "Nextcloud", "nextcloud", "dropbox", "insync",
            "1Password", "1Password 7", "Bitwarden", "KeePassXC", "keepassxc", "LastPass", "Dashlane", "NordPass", "bitwarden",
            "Malwarebytes", "Little Snitch", "LuLu", "CleanMyMac", "Sophos", "clamd",
            "nvidia-settings", "Xorg", "Xwayland", "pipewire", "pulseaudio", "wireplumber",
        };

        public static bool IsRecommendedCleanup(CleanupCategory category, ScanResult scan)
        {
            if (category == null || scan == null) return false;
            if (NeverRecommendClean.Contains(category.Id) || scan.Blocked) return false;
            return scan.Bytes >= MinCleanBytes;
        }

        public static bool IsRecommendedToClose(AppGroup app)
        {
            if (app == null || app.IsProtected || KeepRunning.Contains(app.Name)) return false;
            return app.MemoryBytes >= MinAppBytes;
        }

        public static int Percent(long part, long whole) =>
            whole <= 0 ? 0 : (int)Math.Round(100.0 * Math.Max(0, part) / whole);

        public static string CleanBanner(long recommendedBytes, int recommendedCount, long diskTotal, long diskFree)
        {
            string text = recommendedCount > 0
                ? "★ Recommended: free up " + ByteFormat.Format(recommendedBytes) + " by cleaning the " +
                  (recommendedCount == 1 ? "starred item." : recommendedCount + " starred items.")
                : "Nothing big to clean right now.";

            int used = Percent(diskTotal - diskFree, diskTotal);
            if (diskTotal > 0 && used >= DiskFullPercent)
                text += "  Your disk is " + used + "% full (" + ByteFormat.Format(diskFree) + " free).";
            return text;
        }

        public static string MemoryBanner(long total, long used, IList<AppGroup> recommended)
        {
            int percent = Percent(used, total);
            long freeable = recommended?.Sum(a => a.MemoryBytes) ?? 0;
            int count = recommended?.Count ?? 0;
            string apps = count == 1 ? "the starred app" : "the " + count + " starred apps";

            if (percent >= MemoryFullPercent)
            {
                return count > 0
                    ? "★ Memory is " + percent + "% full. Closing " + apps + " would free about " + ByteFormat.Format(freeable) + "."
                    : "Memory is " + percent + "% full, but no single app is using a lot. Closing apps you aren't using can still help.";
            }
            return count > 0
                ? "Memory looks fine (" + percent + "% used). If your computer feels slow, " + apps + " use the most (about " + ByteFormat.Format(freeable) + ")."
                : "Memory looks fine (" + percent + "% used). Nothing needs closing.";
        }

        /// <summary>Size and free space of the disk holding the user's home folder.</summary>
        public static bool TryGetHomeDisk(string home, out long total, out long free)
        {
            total = 0;
            free = 0;
            try
            {
                DriveInfo best = null;
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    string root;
                    try
                    {
                        if (!d.IsReady || d.TotalSize <= 0) continue;
                        root = d.RootDirectory.FullName;
                    }
                    catch (Exception) { continue; }

                    if (!SafePath.IsSameOrInside(home, root, caseSensitive: true)) continue;
                    if (best == null || root.Length > best.RootDirectory.FullName.Length) best = d;
                }
                if (best == null) return false;
                total = best.TotalSize;
                free = best.AvailableFreeSpace;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
