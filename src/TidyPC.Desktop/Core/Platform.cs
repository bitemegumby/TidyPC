using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace TidyPC.Desktop.Core
{
    public enum OsKind { Mac, Linux }

    public static class Os
    {
        public static OsKind Current =>
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? OsKind.Mac : OsKind.Linux;

        public static string FriendlyName => Current == OsKind.Mac ? "macOS" : "Ubuntu";
    }

    /// <summary>The folders TidyPC needs to know about, for this user, on Mac or Linux.</summary>
    public sealed class UnixPaths
    {
        public OsKind Kind { get; init; }
        public string Home { get; init; }
        /// <summary>Folders that must never be cleaned themselves, nor anything that contains them.</summary>
        public List<string> BigFolders { get; init; } = new();
        /// <summary>The user's own files. Nothing inside these is ever cleaned.</summary>
        public List<string> PersonalFolders { get; init; } = new();

        /// <summary>Linux paths are case-sensitive; Mac (APFS default) is not.</summary>
        public bool CaseSensitive => Kind == OsKind.Linux;

        public static UnixPaths Current() => For(Os.Current, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        public static UnixPaths For(OsKind os, string home)
        {
            string H(params string[] parts) => Path.Combine(new[] { home }.Concat(parts).ToArray());

            var paths = new UnixPaths { Kind = os, Home = home };
            paths.BigFolders.AddRange(new[] { "/", "/Users", "/home", "/usr", "/etc", "/var", "/opt", "/bin", "/sbin", "/lib", home });

            if (os == OsKind.Mac)
            {
                paths.BigFolders.AddRange(new[]
                {
                    "/System", "/Applications", "/Library", "/private", "/Volumes",
                    H("Library"), H("Applications"),
                });
                paths.PersonalFolders.AddRange(new[]
                {
                    H("Desktop"), H("Documents"), H("Downloads"), H("Pictures"), H("Movies"), H("Music"),
                    H("Public"), H("Library", "Mobile Documents"), H("Library", "CloudStorage"),
                    H("Library", "Mail"), H("Library", "Messages"), H("Library", "Photos"),
                });
            }
            else
            {
                paths.BigFolders.AddRange(new[] { H(".local"), H(".local", "share"), H(".config"), "/var/log", "/var/cache" });
                paths.PersonalFolders.AddRange(new[]
                {
                    H("Desktop"), H("Documents"), H("Downloads"), H("Pictures"), H("Music"), H("Videos"),
                    H("Public"), H("Templates"), H("snap"), H("Dropbox"), H("Nextcloud"),
                });
                paths.PersonalFolders.AddRange(XdgUserDirs(home));
            }

            return paths;
        }

        /// <summary>Reads ~/.config/user-dirs.dirs, where Ubuntu records renamed or translated folders.</summary>
        private static IEnumerable<string> XdgUserDirs(string home)
        {
            string file = Path.Combine(home, ".config", "user-dirs.dirs");
            if (!File.Exists(file)) return Array.Empty<string>();
            try
            {
                return ParseXdgUserDirs(File.ReadAllLines(file), home);
            }
            catch (Exception)
            {
                return Array.Empty<string>();
            }
        }

        public static List<string> ParseXdgUserDirs(IEnumerable<string> lines, string home)
        {
            var result = new List<string>();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (!line.StartsWith("XDG_", StringComparison.Ordinal)) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string value = line.Substring(eq + 1).Trim().Trim('"');
                value = value.Replace("$HOME", home);
                if (value.Length == 0 || value.TrimEnd('/') == home.TrimEnd('/')) continue; // "XDG_x=$HOME" means unused
                if (value.StartsWith("/", StringComparison.Ordinal)) result.Add(value);
            }
            return result;
        }
    }

    /// <summary>Runs command-line tools and captures their output.</summary>
    public static class Shell
    {
        public sealed class Result
        {
            public bool Started { get; init; }
            public bool TimedOut { get; init; }
            public int ExitCode { get; init; }
            public string Out { get; init; } = "";
            public string Err { get; init; } = "";
        }

        public static Result Run(string file, IEnumerable<string> args, int timeoutMs = 120_000)
        {
            var psi = new ProcessStartInfo(file)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (string a in args) psi.ArgumentList.Add(a);
            psi.Environment["LC_ALL"] = "C"; // predictable English output to read

            try
            {
                using Process p = Process.Start(psi);
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(true); } catch (Exception) { /* already gone */ }
                    return new Result { Started = true, TimedOut = true, ExitCode = -1 };
                }
                p.WaitForExit();
                return new Result { Started = true, ExitCode = p.ExitCode, Out = stdout.Result, Err = stderr.Result };
            }
            catch (Exception ex)
            {
                return new Result { Started = false, ExitCode = -1, Err = ex.Message };
            }
        }

        public static Result Run(string file, params string[] args) => Run(file, (IEnumerable<string>)args);

        /// <summary>Starts a program without waiting for it (used to open the system updater).</summary>
        public static bool Launch(string file, params string[] args)
        {
            try
            {
                var psi = new ProcessStartInfo(file) { UseShellExecute = false };
                foreach (string a in args) psi.ArgumentList.Add(a);
                using Process p = Process.Start(psi);
                return p != null;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
