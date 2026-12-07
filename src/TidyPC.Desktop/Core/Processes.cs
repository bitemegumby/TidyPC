using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace TidyPC.Desktop.Core
{
    /// <summary>One running process as reported by <c>ps</c>.</summary>
    public sealed class UnixProcess
    {
        public int Pid { get; init; }
        public int Uid { get; init; }
        public long MemoryBytes { get; init; }
        /// <summary>Full executable path on Mac; the executable path (or short name) on Linux.</summary>
        public string Command { get; set; }
    }

    /// <summary>All processes of one app added together.</summary>
    public sealed class AppGroup
    {
        public string Name { get; init; }
        public long MemoryBytes { get; set; }
        /// <summary>True for an app with a Dock icon (Mac). Linux can't tell, so it's true for every user app there.</summary>
        public bool HasWindow { get; set; }
        public bool IsProtected { get; set; }
        public List<int> Pids { get; } = new();
        public int ProcessCount => Pids.Count;
    }

    public static class ProcessParsing
    {
        /// <summary>Parses the output of <c>ps -A -o pid=,uid=,rss=,comm=</c> (rss is in KB).</summary>
        public static List<UnixProcess> ParsePs(string output)
        {
            var list = new List<UnixProcess>();
            foreach (string raw in (output ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string[] parts = line.Split((char[])null, 4, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4) continue;
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid)) continue;
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int uid)) continue;
                if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long rssKb)) continue;
                list.Add(new UnixProcess { Pid = pid, Uid = uid, MemoryBytes = rssKb * 1024, Command = parts[3].Trim() });
            }
            return list;
        }
    }

    public static class ProcessGrouping
    {
        private static readonly string[] MacSystemPrefixes =
        {
            "/System/", "/usr/", "/bin/", "/sbin/", "/Library/Apple/", "/private/", "/Library/PrivilegedHelperTools/",
        };

        private static readonly HashSet<string> LinuxDesktopParts = new(StringComparer.Ordinal)
        {
            "systemd", "(sd-pam)", "gnome-shell", "gnome-session-binary", "gnome-session-ctl", "gnome-session-c",
            "Xwayland", "Xorg", "dbus-daemon", "dbus-broker", "dbus-broker-launch", "pipewire", "pipewire-pulse",
            "wireplumber", "pulseaudio", "gnome-keyring-daemon", "gnome-keyring-d", "ssh-agent", "gpg-agent",
            "mutter-x11-frames", "mutter-x11-fram", "snapd-desktop-integration", "snapd-desktop-i", "xdg-desktop-portal",
            "update-notifier", "ibus-daemon", "fcitx5", "plasmashell", "kwin_x11", "kwin_wayland", "ksmserver",
            "TidyPC",
        };

        private static readonly string[] LinuxDesktopPrefixes =
        {
            "gsd-", "at-spi", "ibus-", "xdg-", "gvfs", "evolution-", "tracker-", "goa-", "gdm", "polkit", "localsearch",
            "gnome-shell-", "dconf-", "kded", "kactivitymanage",
        };

        public static List<AppGroup> Group(IEnumerable<UnixProcess> processes, int myUid, int myPid, OsKind os)
        {
            var groups = new Dictionary<string, AppGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (UnixProcess p in processes)
            {
                if (p == null || p.Uid != myUid || string.IsNullOrWhiteSpace(p.Command)) continue;

                string name;
                bool mainApp;
                bool isProtected;
                if (os == OsKind.Mac)
                {
                    name = MacAppName(p.Command, out mainApp, out bool userApp);
                    isProtected = !userApp && MacSystemPrefixes.Any(prefix => p.Command.StartsWith(prefix, StringComparison.Ordinal));
                }
                else
                {
                    name = Path.GetFileName(p.Command.Replace(" (deleted)", ""));
                    if (string.IsNullOrEmpty(name)) name = p.Command;
                    mainApp = true;
                    isProtected = LinuxDesktopParts.Contains(name) ||
                                  LinuxDesktopPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
                }

                if (!groups.TryGetValue(name, out AppGroup g))
                {
                    g = new AppGroup { Name = name };
                    groups.Add(name, g);
                }
                g.Pids.Add(p.Pid);
                g.MemoryBytes += Math.Max(0, p.MemoryBytes);
                g.HasWindow |= mainApp && !isProtected;
                g.IsProtected |= isProtected || p.Pid == myPid || name == "TidyPC";
            }

            return groups.Values
                .OrderByDescending(g => g.MemoryBytes)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// "/Applications/Google Chrome.app/Contents/Frameworks/.../Google Chrome Helper" → "Google Chrome",
        /// so every helper process counts toward its app.
        /// </summary>
        public static string MacAppName(string path, out bool isMainApp, out bool isUserApp)
        {
            isMainApp = false;
            isUserApp = false;
            int app = path.IndexOf(".app/", StringComparison.Ordinal);
            if (app < 0) return Path.GetFileName(path);

            int slash = path.LastIndexOf('/', app);
            string name = path.Substring(slash + 1, app - slash - 1);
            string rest = path.Substring(app + ".app/".Length);
            isMainApp = rest.StartsWith("Contents/MacOS/", StringComparison.Ordinal) &&
                        rest.IndexOf(".app/", StringComparison.Ordinal) < 0;
            // Anything installed in an Applications folder is the user's (Safari, Notes and Mail live under /System/.../Applications).
            string parent = slash > 0 ? path.Substring(0, slash) : "";
            isUserApp = parent.EndsWith("/Applications", StringComparison.Ordinal) ||
                        parent.Contains("/Applications/", StringComparison.Ordinal);
            return name;
        }
    }

    public static class ProcessLister
    {
        public static List<UnixProcess> Snapshot()
        {
            Shell.Result r = Shell.Run("ps", "-A", "-o", "pid=,uid=,rss=,comm=");
            List<UnixProcess> list = ProcessParsing.ParsePs(r.Out);
            if (Os.Current == OsKind.Linux)
            {
                // ps shows a short name; the real executable groups helpers (e.g. Firefox's content processes) together.
                foreach (UnixProcess p in list)
                {
                    try
                    {
                        string target = new FileInfo("/proc/" + p.Pid + "/exe").LinkTarget;
                        if (!string.IsNullOrEmpty(target)) p.Command = target;
                    }
                    catch (Exception) { /* not ours or gone: keep the short name */ }
                }
            }
            return list;
        }

        public static int CurrentUid()
        {
            Shell.Result r = Shell.Run("id", "-u");
            return int.TryParse(r.Out.Trim(), out int uid) ? uid : -1;
        }

        public static int CurrentPid() => Environment.ProcessId;
    }

    /// <summary>Closes apps: politely first, by force only when the user says so.</summary>
    public static class AppCloser
    {
        /// <summary>Asks the apps to quit the normal way. Returns how many processes were asked.</summary>
        public static int RequestClose(IEnumerable<AppGroup> apps)
        {
            List<int> pids = apps.Where(a => !a.IsProtected).SelectMany(a => a.Pids).ToList();
            if (pids.Count == 0) return 0;

            if (Os.Current == OsKind.Mac)
            {
                // Same as choosing Quit from the app's menu, so it can ask to save work. No special permission needed.
                return pids.Count(MacApps.Terminate);
            }

            // On Linux the polite request is SIGTERM: apps close down cleanly (Firefox and Chrome keep your tabs).
            var args = new List<string> { "-TERM" };
            args.AddRange(pids.Select(p => p.ToString(CultureInfo.InvariantCulture)));
            Shell.Run("kill", args, 10_000);
            return pids.Count;
        }

        public static List<int> StillRunning(IEnumerable<int> pids)
        {
            var running = new List<int>();
            foreach (int pid in pids)
            {
                try
                {
                    using Process p = Process.GetProcessById(pid);
                    if (!p.HasExited) running.Add(pid);
                }
                catch (Exception) { /* exited */ }
            }
            return running;
        }

        /// <summary>Ends processes immediately; unsaved work is lost. Protected apps are never touched.</summary>
        public static int ForceClose(IEnumerable<AppGroup> apps, ICollection<int> onlyThese)
        {
            int ended = 0;
            foreach (AppGroup app in apps.Where(a => !a.IsProtected))
            {
                foreach (int pid in app.Pids.Where(onlyThese.Contains))
                {
                    try
                    {
                        using Process p = Process.GetProcessById(pid);
                        p.Kill();
                        ended++;
                    }
                    catch (Exception) { /* gone, or not allowed */ }
                }
            }
            return ended;
        }
    }

    /// <summary>Talks to macOS's NSRunningApplication to quit apps politely.</summary>
    internal static class MacApps
    {
        private const string ObjC = "/usr/lib/libobjc.A.dylib";

        [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendInt(IntPtr receiver, IntPtr selector, int arg);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool SendBool(IntPtr receiver, IntPtr selector);

        private static readonly object Gate = new();
        private static IntPtr _class;

        public static bool Terminate(int pid)
        {
            try
            {
                lock (Gate)
                {
                    if (_class == IntPtr.Zero)
                    {
                        NativeLibrary.TryLoad("/System/Library/Frameworks/AppKit.framework/AppKit", out _);
                        _class = objc_getClass("NSRunningApplication");
                        if (_class == IntPtr.Zero) return false;
                    }
                    IntPtr app = SendInt(_class, sel_registerName("runningApplicationWithProcessIdentifier:"), pid);
                    if (app == IntPtr.Zero) return false; // not an app (a helper or background tool)
                    return SendBool(app, sel_registerName("terminate"));
                }
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>How much memory the computer has and how much is in use.</summary>
    public static class SystemMemory
    {
        public static bool TryGet(out long total, out long used)
        {
            total = 0;
            used = 0;
            try
            {
                if (Os.Current == OsKind.Linux)
                    return ParseMeminfo(File.ReadAllText("/proc/meminfo"), out total, out used);

                Shell.Result size = Shell.Run("sysctl", "-n", "hw.memsize");
                if (!long.TryParse(size.Out.Trim(), out total) || total <= 0) return false;
                used = ParseVmStatUsed(Shell.Run("vm_stat").Out);
                return used > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Linux: used = MemTotal − MemAvailable.</summary>
        public static bool ParseMeminfo(string text, out long total, out long used)
        {
            long totalKb = -1, availableKb = -1;
            foreach (string line in (text ?? "").Split('\n'))
            {
                if (line.StartsWith("MemTotal:", StringComparison.Ordinal)) totalKb = Kb(line);
                else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal)) availableKb = Kb(line);
            }
            total = totalKb * 1024;
            used = (totalKb - availableKb) * 1024;
            return totalKb > 0 && availableKb >= 0;
        }

        private static long Kb(string line)
        {
            string[] parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 && long.TryParse(parts[1], out long v) ? v : -1;
        }

        /// <summary>Mac: used ≈ (active + wired + compressed) pages, roughly what Activity Monitor calls "Memory Used".</summary>
        public static long ParseVmStatUsed(string text)
        {
            long pageSize = 4096;
            long active = 0, wired = 0, compressed = 0;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                int ps = line.IndexOf("page size of ", StringComparison.Ordinal);
                if (ps >= 0)
                {
                    string rest = line.Substring(ps + "page size of ".Length);
                    string num = new string(rest.TakeWhile(char.IsDigit).ToArray());
                    if (long.TryParse(num, out long size) && size > 0) pageSize = size;
                    continue;
                }
                if (line.StartsWith("Pages active:", StringComparison.Ordinal)) active = Pages(line);
                else if (line.StartsWith("Pages wired down:", StringComparison.Ordinal)) wired = Pages(line);
                else if (line.StartsWith("Pages occupied by compressor:", StringComparison.Ordinal)) compressed = Pages(line);
            }
            return (active + wired + compressed) * pageSize;
        }

        private static long Pages(string line)
        {
            string value = line.Substring(line.IndexOf(':') + 1).Trim().TrimEnd('.');
            return long.TryParse(value, out long v) ? v : 0;
        }
    }
}
