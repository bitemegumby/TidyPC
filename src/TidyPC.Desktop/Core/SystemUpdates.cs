using System;
using System.Collections.Generic;
using System.IO;
using TidyPC.Core;

namespace TidyPC.Desktop.Core
{
    /// <summary>Checks what system updates are waiting. It only checks; installing is left to the system's own updater.</summary>
    public static class SystemUpdates
    {
        public static UpdateCheckResult Check()
        {
            return Os.Current == OsKind.Mac ? CheckMac() : CheckLinux();
        }

        /// <summary>True where TidyPC can install system updates itself (Ubuntu, through apt).</summary>
        public static bool CanInstall => Os.Current == OsKind.Linux;

        /// <summary>
        /// What Ubuntu runs to install the waiting updates, as root (one password prompt through pkexec):
        /// refresh the package lists, then upgrade. It never removes packages ("--with-new-pkgs upgrade", not
        /// dist-upgrade or autoremove), keeps your edited settings files, and waits up to 10 minutes if Ubuntu
        /// is already installing updates in the background.
        /// </summary>
        public const string LinuxUpgradeScript =
            "export DEBIAN_FRONTEND=noninteractive; " +
            "apt-get -o DPkg::Lock::Timeout=600 update && " +
            "apt-get -o DPkg::Lock::Timeout=600 -y --with-new-pkgs " +
            "-o Dpkg::Options::=--force-confdef -o Dpkg::Options::=--force-confold upgrade";

        public sealed class InstallResult
        {
            public bool Succeeded { get; init; }
            public bool Cancelled { get; init; }
            public string Error { get; init; }
            public bool RestartNeeded { get; init; }
        }

        /// <summary>Installs all waiting updates on Ubuntu. Can take a long time; run it off the UI thread.</summary>
        public static InstallResult InstallLinux()
        {
            Shell.Result r = Shell.Run("pkexec", new[] { "/bin/sh", "-c", LinuxUpgradeScript }, timeoutMs: 90 * 60_000);
            bool restart = File.Exists("/var/run/reboot-required");
            if (!r.Started) return new InstallResult { Error = "Couldn't ask for the password (pkexec is missing)." };
            if (r.TimedOut) return new InstallResult { Error = "The update took longer than 90 minutes and was stopped.", RestartNeeded = restart };
            if (r.ExitCode == 126 || r.ExitCode == 127) return new InstallResult { Cancelled = true };
            if (r.ExitCode != 0) return new InstallResult { Error = AptError(r.Out + "\n" + r.Err, r.ExitCode), RestartNeeded = restart };
            return new InstallResult { Succeeded = true, RestartNeeded = restart };
        }

        /// <summary>The most useful line of apt's output when it fails (its "E:" lines).</summary>
        public static string AptError(string output, int exitCode)
        {
            string last = null;
            foreach (string raw in (output ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("E:", StringComparison.Ordinal)) last = line.Substring(2).Trim();
            }
            if (last == null) return "The updater stopped with code " + exitCode + ".";
            if (last.IndexOf("Could not get lock", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Ubuntu is busy installing updates in the background. Try again in a few minutes.";
            return last;
        }

        public static bool OpenUpdater()
        {
            if (Os.Current == OsKind.Mac)
                return Shell.Launch("open", "x-apple.systempreferences:com.apple.preferences.softwareupdate");

            // Ubuntu's Software Updater first, then the app stores that can install updates.
            return Shell.Launch("update-manager")
                || Shell.Launch("gnome-software", "--mode=updates")
                || Shell.Launch("snap-store", "--mode=updates")
                || Shell.Launch("plasma-discover", "--mode", "update");
        }

        // ---- macOS --------------------------------------------------------------------------------

        private static UpdateCheckResult CheckMac()
        {
            Shell.Result r = Shell.Run("softwareupdate", new[] { "--list" }, timeoutMs: 5 * 60_000);
            if (!r.Started || r.TimedOut)
                return new UpdateCheckResult { Succeeded = false, Error = r.TimedOut ? "it took too long" : r.Err };
            return ParseSoftwareUpdate(r.Out + "\n" + r.Err);
        }

        /// <summary>
        /// Reads <c>softwareupdate --list</c>, which looks like:
        /// <code>
        /// * Label: macOS Sequoia 15.2-24C101
        /// 	Title: macOS Sequoia 15.2, Version: 15.2, Size: 3045842KiB, Recommended: YES, Action: restart,
        /// </code>
        /// or says "No new software available."
        /// </summary>
        public static UpdateCheckResult ParseSoftwareUpdate(string text)
        {
            var result = new UpdateCheckResult { Succeeded = true };
            UpdateItem current = null;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("* Label:", StringComparison.Ordinal))
                {
                    string label = line.Substring("* Label:".Length).Trim();
                    current = new UpdateItem
                    {
                        Title = label,
                        IsSecurity = label.IndexOf("Security", StringComparison.OrdinalIgnoreCase) >= 0,
                    };
                    result.Updates.Add(current);
                }
                else if (current != null && line.StartsWith("Title:", StringComparison.Ordinal))
                {
                    string title = line.Substring("Title:".Length).Trim();
                    int comma = title.IndexOf(", Version:", StringComparison.Ordinal);
                    string version = "";
                    if (comma >= 0)
                    {
                        int end = title.IndexOf(',', comma + 2);
                        version = (end > 0 ? title.Substring(comma + 2, end - comma - 2) : title.Substring(comma + 2))
                            .Replace("Version:", "").Trim();
                        title = title.Substring(0, comma);
                    }
                    current.Title = string.IsNullOrEmpty(version) || title.Contains(version) ? title : title + " " + version;
                    current.IsSecurity |= title.IndexOf("Security", StringComparison.OrdinalIgnoreCase) >= 0;
                    current.NeedsRestart = line.IndexOf("Action: restart", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }

            if (result.Updates.Count == 0 &&
                (text ?? "").IndexOf("No new software available", StringComparison.OrdinalIgnoreCase) < 0 &&
                (text ?? "").IndexOf("Software Update found", StringComparison.OrdinalIgnoreCase) < 0 &&
                (text ?? "").IndexOf("Finding available software", StringComparison.OrdinalIgnoreCase) < 0)
            {
                result.Succeeded = false;
                result.Error = "unexpected answer from softwareupdate";
            }
            return result;
        }

        // ---- Ubuntu -------------------------------------------------------------------------------

        private static UpdateCheckResult CheckLinux()
        {
            // Uses the package lists Ubuntu refreshes on its own each day, so no password is needed.
            Shell.Result r = Shell.Run("apt", new[] { "list", "--upgradable" }, timeoutMs: 2 * 60_000);
            UpdateCheckResult result;
            if (!r.Started || r.TimedOut || r.ExitCode != 0)
                result = new UpdateCheckResult { Succeeded = false, Error = r.TimedOut ? "it took too long" : FirstLine(r.Err) };
            else
                result = ParseAptUpgradable(r.Out);

            result.RestartPending = File.Exists("/var/run/reboot-required");
            return result;
        }

        /// <summary>
        /// Reads <c>apt list --upgradable</c> lines such as
        /// <c>firefox/jammy-updates,jammy-security 133.0+build1 amd64 [upgradable from: 132.0]</c>.
        /// </summary>
        public static UpdateCheckResult ParseAptUpgradable(string text)
        {
            var result = new UpdateCheckResult { Succeeded = true };
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.IndexOf("[upgradable from", StringComparison.Ordinal) < 0) continue;
                int slash = line.IndexOf('/');
                if (slash <= 0) continue;
                string name = line.Substring(0, slash);
                string[] parts = line.Substring(slash + 1).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string suites = parts.Length > 0 ? parts[0] : "";
                string version = parts.Length > 1 ? parts[1] : "";
                result.Updates.Add(new UpdateItem
                {
                    Title = string.IsNullOrEmpty(version) ? name : name + " " + version,
                    IsSecurity = suites.IndexOf("-security", StringComparison.Ordinal) >= 0,
                    NeedsRestart = name.StartsWith("linux-", StringComparison.Ordinal),
                });
            }
            return result;
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            foreach (string line in text.Split('\n'))
            {
                string t = line.Trim();
                if (t.Length > 0 && !t.StartsWith("WARNING:", StringComparison.Ordinal)) return t;
            }
            return null;
        }
    }
}
