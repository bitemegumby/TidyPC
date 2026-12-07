using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TidyPC.Desktop.Core
{
    public sealed class ScanResult
    {
        public long Bytes { get; set; }
        /// <summary>Optional heads-up shown in place of the description.</summary>
        public string Note { get; set; }
        /// <summary>True when cleaning would be skipped right now (no permission, app open, ...).</summary>
        public bool Blocked { get; set; }
    }

    /// <summary>One line in the Clean tab: a set of folders full of throwaway files.</summary>
    public sealed class CleanupCategory
    {
        private readonly UnixPaths _known;

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public bool CheckedByDefault { get; }
        public IReadOnlyList<FolderTarget> Targets { get; }
        public TimeSpan MinAge { get; }

        /// <summary>
        /// When set, cleaning needs the administrator password and is done by this shell command
        /// (run once, together with other such commands, through pkexec). TidyPC only measures these folders.
        /// </summary>
        public string AdminCommand { get; }

        /// <summary>Shown when the folder exists but TidyPC isn't allowed to read it.</summary>
        public string PermissionNote { get; }

        public bool NeedsAdmin => AdminCommand != null;

        public CleanupCategory(UnixPaths known, string id, string name, string description, bool checkedByDefault,
            IEnumerable<FolderTarget> targets, TimeSpan minAge, string adminCommand = null, string permissionNote = null)
        {
            _known = known;
            Id = id;
            Name = name;
            Description = description;
            CheckedByDefault = checkedByDefault;
            Targets = targets.ToList();
            MinAge = minAge;
            AdminCommand = adminCommand;
            PermissionNote = permissionNote;
        }

        public ScanResult Scan()
        {
            if (PermissionNote != null && Targets.Any(t => FileCleaner.IsBlockedByPermissions(t.Path)))
                return new ScanResult { Bytes = 0, Blocked = true, Note = PermissionNote };

            long total = Targets.Sum(t => FileCleaner.Measure(t, MinAge));
            return new ScanResult { Bytes = total, Note = NeedsAdmin ? "Needs your password. " + Description : null };
        }

        /// <summary>Cleans the folders directly. Not used for <see cref="NeedsAdmin"/> categories.</summary>
        public CleanResult Clean()
        {
            var result = new CleanResult();
            if (NeedsAdmin) return result;
            foreach (FolderTarget t in Targets)
            {
                if (!SafePath.IsSafeToClean(t.Path, _known)) continue;
                result.Add(FileCleaner.Clean(t, MinAge, _known));
            }
            return result;
        }
    }

    public static class CleanupCatalog
    {
        private static readonly TimeSpan OneDay = TimeSpan.FromHours(24);
        private static readonly TimeSpan OneWeek = TimeSpan.FromDays(7);

        public static List<CleanupCategory> Build(UnixPaths k) =>
            k.Kind == OsKind.Mac ? BuildMac(k) : BuildLinux(k);

        private static string H(UnixPaths k, params string[] parts) =>
            Path.Combine(new[] { k.Home }.Concat(parts).ToArray());

        private static List<CleanupCategory> BuildMac(UnixPaths k)
        {
            var list = new List<CleanupCategory>
            {
                new(k, "app-caches", "App caches",
                    "Files apps (including Safari, Chrome and Firefox) saved to load faster. They rebuild what they need. " +
                    "Files from the last 24 hours are kept. Passwords, history and bookmarks are not touched.",
                    true, new[] { new FolderTarget(H(k, "Library", "Caches")) }, OneDay),

                new(k, "logs", "App logs",
                    "Diagnostic logs written by apps. Files from the last 24 hours are kept.",
                    true, new[] { new FolderTarget(H(k, "Library", "Logs")) }, OneDay),

                new(k, "trash", "Trash",
                    "Files you deleted earlier. Emptying it removes them for good.",
                    false, new[] { new FolderTarget(H(k, ".Trash")) }, TimeSpan.Zero,
                    permissionNote: "To clean the Trash, allow TidyPC in System Settings → Privacy & Security → Full Disk Access."),
            };

            string derived = H(k, "Library", "Developer", "Xcode", "DerivedData");
            if (Directory.Exists(derived))
            {
                list.Add(new CleanupCategory(k, "xcode", "Xcode build leftovers",
                    "Temporary build files from Xcode. Xcode recreates them when needed.",
                    true, new[] { new FolderTarget(derived) }, TimeSpan.Zero));
            }
            return list;
        }

        private static List<CleanupCategory> BuildLinux(UnixPaths k)
        {
            return new List<CleanupCategory>
            {
                new(k, "app-caches", "App caches",
                    "Files apps (including Firefox and Chrome) saved to load faster. They rebuild what they need. " +
                    "Files from the last 24 hours are kept. Passwords, history and bookmarks are not touched.",
                    true, new[] { new FolderTarget(H(k, ".cache"), excludeDirs: new[] { "thumbnails" }) }, OneDay),

                new(k, "thumbnails", "Thumbnail cache",
                    "Small previews of your pictures and videos. They're rebuilt, so folders may load a little slower at first.",
                    false, new[] { new FolderTarget(H(k, ".cache", "thumbnails")) }, TimeSpan.Zero),

                new(k, "trash", "Trash",
                    "Files you deleted earlier. Emptying it removes them for good.",
                    false, new[]
                    {
                        new FolderTarget(H(k, ".local", "share", "Trash", "files")),
                        new FolderTarget(H(k, ".local", "share", "Trash", "info")),
                    }, TimeSpan.Zero),

                new(k, "apt-cache", "Downloaded update packages",
                    "Installer files Ubuntu keeps after installing updates. They're no longer needed.",
                    true, new[] { new FolderTarget("/var/cache/apt/archives", "*.deb", recursive: false) }, TimeSpan.Zero,
                    adminCommand: "apt-get clean"),

                new(k, "journal", "Old system logs",
                    "System logs older than a week. The last 7 days are kept.",
                    true, new[] { new FolderTarget("/var/log/journal") }, OneWeek,
                    adminCommand: "journalctl --vacuum-time=7d"),

                new(k, "crash-reports", "Crash reports",
                    "Reports saved when apps crashed. Only useful to developers.",
                    true, new[] { new FolderTarget("/var/crash", "*.crash", recursive: false) }, TimeSpan.Zero,
                    adminCommand: "rm -f /var/crash/*.crash"),
            };
        }

        /// <summary>Joins the admin commands of the chosen categories into one script, so the password is asked once.</summary>
        public static string AdminScript(IEnumerable<CleanupCategory> chosen)
        {
            var commands = chosen.Where(c => c.NeedsAdmin).Select(c => c.AdminCommand).Distinct().ToList();
            return commands.Count == 0 ? null : string.Join("; ", commands);
        }
    }

    /// <summary>Runs an admin-only cleanup on Linux through pkexec, which shows Ubuntu's own password prompt.</summary>
    public static class AdminRunner
    {
        public static bool Run(string script, out string error)
        {
            error = null;
            Shell.Result r = Shell.Run("pkexec", new[] { "/bin/sh", "-c", script }, timeoutMs: 10 * 60_000);
            if (!r.Started) { error = "Couldn't ask for the administrator password (pkexec is missing)."; return false; }
            if (r.ExitCode == 126 || r.ExitCode == 127) { error = "The password prompt was cancelled."; return false; }
            if (r.ExitCode != 0) { error = string.IsNullOrWhiteSpace(r.Err) ? "Exit code " + r.ExitCode : r.Err.Trim(); return false; }
            return true;
        }
    }
}
