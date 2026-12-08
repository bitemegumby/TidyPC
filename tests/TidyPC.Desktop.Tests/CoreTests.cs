using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TidyPC.Core;
using TidyPC.Desktop.Core;

namespace TidyPC.Desktop.Tests
{
    public class SafePathTests
    {
        private static readonly UnixPaths Linux = UnixPaths.For(OsKind.Linux, "/home/ann");
        private static readonly UnixPaths Mac = UnixPaths.For(OsKind.Mac, "/Users/ann");

        [TestCase("/home/ann/.cache")]
        [TestCase("/home/ann/.cache/mozilla")]
        [TestCase("/home/ann/.local/share/Trash/files")]
        [TestCase("/var/cache/apt/archives")]
        [TestCase("/var/log/journal")]
        [TestCase("/var/crash")]
        public void LinuxAllows(string path) => Assert.IsTrue(SafePath.IsSafeToClean(path, Linux), path);

        [TestCase("/")]
        [TestCase("/home")]
        [TestCase("/home/ann")]
        [TestCase("/home/ann/")]
        [TestCase("/home/ann/.local")]
        [TestCase("/home/ann/.config")]
        [TestCase("/home/ann/Documents")]
        [TestCase("/home/ann/Documents/taxes")]
        [TestCase("/home/ann/.cache/../Documents")]
        [TestCase("/home/ann/snap/firefox")]
        [TestCase("/var")]
        [TestCase("/var/log")]
        [TestCase("/usr")]
        [TestCase("relative/path")]
        [TestCase("")]
        public void LinuxRefuses(string path) => Assert.IsFalse(SafePath.IsSafeToClean(path, Linux), path);

        [TestCase("/Users/ann/Library/Caches")]
        [TestCase("/Users/ann/Library/Logs")]
        [TestCase("/Users/ann/.Trash")]
        [TestCase("/Users/ann/Library/Developer/Xcode/DerivedData")]
        public void MacAllows(string path) => Assert.IsTrue(SafePath.IsSafeToClean(path, Mac), path);

        [TestCase("/Users/ann")]
        [TestCase("/Users/ann/Library")]
        [TestCase("/Users/ann/library")]
        [TestCase("/Users/ann/Documents")]
        [TestCase("/Users/ann/documents/x")]
        [TestCase("/Users/ann/Library/Mobile Documents/com~apple~CloudDocs")]
        [TestCase("/Users/ann/Library/CloudStorage/OneDrive")]
        [TestCase("/Applications")]
        [TestCase("/System")]
        public void MacRefuses(string path) => Assert.IsFalse(SafePath.IsSafeToClean(path, Mac), path);

        [Test]
        public void ReadsRenamedUbuntuFolders()
        {
            List<string> dirs = UnixPaths.ParseXdgUserDirs(new[]
            {
                "# comment",
                "XDG_DESKTOP_DIR=\"$HOME/Escritorio\"",
                "XDG_DOCUMENTS_DIR=\"$HOME/Documentos\"",
                "XDG_PUBLICSHARE_DIR=\"$HOME\"",
            }, "/home/ann");
            CollectionAssert.AreEquivalent(new[] { "/home/ann/Escritorio", "/home/ann/Documentos" }, dirs);
        }
    }

    public class FileCleanerTests
    {
        private string _work;
        private UnixPaths _known;

        [SetUp]
        public void SetUp()
        {
            _work = Path.Combine(Path.GetTempPath(), "TidyPCTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_work);
            _known = UnixPaths.Current();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                foreach (string d in Directory.GetDirectories(_work, "*", SearchOption.AllDirectories))
                    try { File.SetUnixFileMode(d, (UnixFileMode)0b111_000_000); } catch (Exception) { }
                Directory.Delete(_work, true);
            }
            catch (Exception) { /* best effort */ }
        }

        private string Dir(string name)
        {
            string d = Path.Combine(_work, name);
            Directory.CreateDirectory(d);
            return d;
        }

        private static string MakeFile(string folder, string name, int bytes, int ageHours = 48)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            File.WriteAllBytes(path, new byte[bytes]);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-ageHours));
            return path;
        }

        [Test]
        public void DeletesFilesAndEmptyFoldersButKeepsTarget()
        {
            string target = Dir("cache");
            MakeFile(target, "a", 100);
            MakeFile(Path.Combine(target, "sub", "deeper"), "b", 50);

            Assert.AreEqual(150, FileCleaner.Measure(new FolderTarget(target), TimeSpan.Zero));
            CleanResult r = FileCleaner.Clean(new FolderTarget(target), TimeSpan.Zero, _known);

            Assert.AreEqual(150, r.BytesFreed);
            Assert.AreEqual(2, r.FilesDeleted);
            Assert.IsTrue(Directory.Exists(target));
            Assert.IsEmpty(Directory.GetFileSystemEntries(target));
        }

        [Test]
        public void KeepsRecentFiles()
        {
            string target = Dir("tmp");
            string old = MakeFile(target, "old", 10, ageHours: 48);
            string fresh = MakeFile(target, "new", 10, ageHours: 0);

            FileCleaner.Clean(new FolderTarget(target), TimeSpan.FromHours(24), _known);
            Assert.IsFalse(File.Exists(old));
            Assert.IsTrue(File.Exists(fresh));
        }

        [Test]
        public void NeverFollowsSymlinks()
        {
            string target = Dir("withlinks");
            string precious = Dir("precious");
            string keep = MakeFile(precious, "keep-me.txt", 10);
            Directory.CreateSymbolicLink(Path.Combine(target, "dirlink"), precious);
            File.CreateSymbolicLink(Path.Combine(target, "filelink"), keep);

            Assert.AreEqual(0, FileCleaner.Measure(new FolderTarget(target), TimeSpan.Zero));
            FileCleaner.Clean(new FolderTarget(target), TimeSpan.Zero, _known);

            Assert.IsTrue(File.Exists(keep), "files behind a link must never be deleted");
        }

        [Test]
        public void SkipsExcludedTopLevelFolders()
        {
            string target = Dir("dotcache");
            MakeFile(Path.Combine(target, "thumbnails"), "t.png", 10);
            MakeFile(Path.Combine(target, "app"), "c.bin", 10);

            var t = new FolderTarget(target, excludeDirs: new[] { "thumbnails" });
            Assert.AreEqual(10, FileCleaner.Measure(t, TimeSpan.Zero));
            FileCleaner.Clean(t, TimeSpan.Zero, _known);
            Assert.IsTrue(File.Exists(Path.Combine(target, "thumbnails", "t.png")));
        }

        [Test]
        public void PatternLimitsWhatCounts()
        {
            string target = Dir("archives");
            MakeFile(target, "a.deb", 10);
            MakeFile(target, "lock", 10);
            Assert.AreEqual(10, FileCleaner.Measure(new FolderTarget(target, "*.deb", recursive: false), TimeSpan.Zero));
        }

        [Test]
        public void DetectsFolderItCannotRead()
        {
            string locked = Dir("locked");
            MakeFile(locked, "x", 10);
            File.SetUnixFileMode(locked, UnixFileMode.None);
            try
            {
                Assume.That(Environment.UserName != "root", "root can read anything");
                Assert.IsTrue(FileCleaner.IsBlockedByPermissions(locked));
                Assert.AreEqual(0, FileCleaner.Measure(new FolderTarget(locked), TimeSpan.Zero));
            }
            finally
            {
                File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        [Test]
        public void RefusesHomeFolder()
        {
            Assert.Throws<InvalidOperationException>(() =>
                FileCleaner.Clean(new FolderTarget(_known.Home), TimeSpan.Zero, _known));
        }

        [Test]
        public void MissingFolderIsHarmless()
        {
            Assert.AreEqual(0, FileCleaner.Measure(new FolderTarget(Path.Combine(_work, "nope")), TimeSpan.Zero));
        }
    }

    public class CatalogTests
    {
        [Test]
        public void EveryTargetIsSafeAndOutsidePersonalFiles([Values(OsKind.Mac, OsKind.Linux)] OsKind os)
        {
            string home = os == OsKind.Mac ? "/Users/ann" : "/home/ann";
            UnixPaths known = UnixPaths.For(os, home);
            foreach (CleanupCategory cat in CleanupCatalog.Build(known))
            {
                Assert.IsNotEmpty(cat.Targets, cat.Id);
                foreach (FolderTarget t in cat.Targets)
                {
                    Assert.IsTrue(SafePath.IsSafeToClean(t.Path, known), cat.Id + ": " + t.Path);
                    foreach (string personal in known.PersonalFolders)
                        Assert.IsFalse(SafePath.IsSameOrInside(t.Path, personal, known.CaseSensitive), cat.Id + ": " + t.Path);
                }
            }
        }

        [Test]
        public void TrashAndThumbnailsStartUnticked([Values(OsKind.Mac, OsKind.Linux)] OsKind os)
        {
            UnixPaths known = UnixPaths.For(os, os == OsKind.Mac ? "/Users/ann" : "/home/ann");
            Dictionary<string, CleanupCategory> byId = CleanupCatalog.Build(known).ToDictionary(c => c.Id);
            Assert.IsTrue(byId.ContainsKey("app-caches"));
            Assert.IsFalse(byId["trash"].CheckedByDefault);
            if (byId.TryGetValue("thumbnails", out CleanupCategory thumbs)) Assert.IsFalse(thumbs.CheckedByDefault);
            Assert.AreEqual(24, byId["app-caches"].MinAge.TotalHours);
        }

        [Test]
        public void OnlyUbuntuNeedsThePassword()
        {
            Assert.IsFalse(CleanupCatalog.Build(UnixPaths.For(OsKind.Mac, "/Users/ann")).Any(c => c.NeedsAdmin));

            List<CleanupCategory> linux = CleanupCatalog.Build(UnixPaths.For(OsKind.Linux, "/home/ann"));
            Assert.AreEqual("apt-get clean; journalctl --vacuum-time=7d; rm -f /var/crash/*.crash",
                CleanupCatalog.AdminScript(linux));
            Assert.IsNull(CleanupCatalog.AdminScript(linux.Where(c => !c.NeedsAdmin)));
        }

        [Test]
        public void ScanningThisComputerDoesNotThrow()
        {
            foreach (CleanupCategory cat in CleanupCatalog.Build(UnixPaths.Current()))
                Assert.GreaterOrEqual(cat.Scan().Bytes, 0, cat.Id);
        }
    }

    public class ProcessTests
    {
        private const string MacPs =
            "  101   501  204800 /Applications/Google Chrome.app/Contents/MacOS/Google Chrome\n" +
            "  102   501  512000 /Applications/Google Chrome.app/Contents/Frameworks/Google Chrome Framework.framework/Versions/1/Helpers/Google Chrome Helper (Renderer).app/Contents/MacOS/Google Chrome Helper (Renderer)\n" +
            "  103   501   80000 /System/Library/CoreServices/Finder.app/Contents/MacOS/Finder\n" +
            "  104   501   90000 /System/Volumes/Preboot/Cryptexes/App/System/Applications/Safari.app/Contents/MacOS/Safari\n" +
            "  105     0  300000 /usr/libexec/someDaemon\n" +
            "  106   501   10000 /usr/sbin/cfprefsd\n" +
            "  107   501   20000 /Users/ann/bin/sync-tool\n" +
            "garbage line\n";

        [Test]
        public void ParsesPsOutputIncludingSpacesInPaths()
        {
            List<UnixProcess> list = ProcessParsing.ParsePs(MacPs);
            Assert.AreEqual(7, list.Count);
            Assert.AreEqual(101, list[0].Pid);
            Assert.AreEqual(501, list[0].Uid);
            Assert.AreEqual(204800L * 1024, list[0].MemoryBytes);
            Assert.AreEqual("/Applications/Google Chrome.app/Contents/MacOS/Google Chrome", list[0].Command);
        }

        [Test]
        public void MacGroupsHelpersIntoTheirApp()
        {
            List<AppGroup> groups = ProcessGrouping.Group(ProcessParsing.ParsePs(MacPs), 501, 999, OsKind.Mac);
            Dictionary<string, AppGroup> byName = groups.ToDictionary(g => g.Name);

            AppGroup chrome = byName["Google Chrome"];
            Assert.AreEqual(2, chrome.ProcessCount);
            Assert.AreEqual((204800L + 512000L) * 1024, chrome.MemoryBytes);
            Assert.IsTrue(chrome.HasWindow);
            Assert.IsFalse(chrome.IsProtected);
            Assert.AreEqual("Google Chrome", groups[0].Name, "biggest first");

            Assert.IsTrue(byName["Finder"].IsProtected, "Finder is part of macOS");
            Assert.IsFalse(byName["Safari"].IsProtected, "Safari is the user's app even though it lives under /System");
            Assert.IsTrue(byName["cfprefsd"].IsProtected);
            Assert.IsFalse(byName["sync-tool"].HasWindow, "a command-line tool is a background process");
            Assert.IsFalse(byName.ContainsKey("someDaemon"), "other users' processes are left out");
        }

        [Test]
        public void MacOwnProcessIsProtected()
        {
            List<AppGroup> groups = ProcessGrouping.Group(ProcessParsing.ParsePs(MacPs), 501, 107, OsKind.Mac);
            Assert.IsTrue(groups.Single(g => g.Name == "sync-tool").IsProtected);
        }

        [Test]
        public void LinuxProtectsDesktopParts()
        {
            var procs = new List<UnixProcess>
            {
                new() { Pid = 1, Uid = 1000, MemoryBytes = 400_000_000, Command = "/usr/bin/gnome-shell" },
                new() { Pid = 2, Uid = 1000, MemoryBytes = 10_000_000, Command = "/usr/libexec/gsd-color" },
                new() { Pid = 3, Uid = 1000, MemoryBytes = 700_000_000, Command = "/snap/firefox/5000/usr/lib/firefox/firefox" },
                new() { Pid = 4, Uid = 1000, MemoryBytes = 300_000_000, Command = "/snap/firefox/5000/usr/lib/firefox/firefox" },
                new() { Pid = 5, Uid = 1000, MemoryBytes = 5_000_000, Command = "/usr/bin/old-tool (deleted)" },
            };
            Dictionary<string, AppGroup> byName = ProcessGrouping.Group(procs, 1000, 999, OsKind.Linux).ToDictionary(g => g.Name);

            Assert.IsTrue(byName["gnome-shell"].IsProtected);
            Assert.IsTrue(byName["gsd-color"].IsProtected);
            Assert.IsFalse(byName["firefox"].IsProtected);
            Assert.AreEqual(2, byName["firefox"].ProcessCount);
            Assert.IsTrue(byName.ContainsKey("old-tool"));
        }

        [Test]
        public void LiveSnapshotFindsThisTestRun()
        {
            List<UnixProcess> list = ProcessLister.Snapshot();
            Assert.IsTrue(list.Any(p => p.Pid == ProcessLister.CurrentPid()));
            Assert.GreaterOrEqual(ProcessLister.CurrentUid(), 0);
            Assert.IsTrue(SystemMemory.TryGet(out long total, out long used));
            Assert.Greater(total, 0);
            Assert.Greater(used, 0);
            Assert.LessOrEqual(used, total);
            Assert.IsTrue(Recommender.TryGetHomeDisk(UnixPaths.Current().Home, out long disk, out long free));
            Assert.Greater(disk, 0);
            Assert.GreaterOrEqual(free, 0);
        }
    }

    public class MemoryParsingTests
    {
        [Test]
        public void LinuxMeminfo()
        {
            const string text = "MemTotal:       16000000 kB\nMemFree:         1000000 kB\nMemAvailable:    6000000 kB\n";
            Assert.IsTrue(SystemMemory.ParseMeminfo(text, out long total, out long used));
            Assert.AreEqual(16000000L * 1024, total);
            Assert.AreEqual(10000000L * 1024, used);
        }

        [Test]
        public void MacVmStat()
        {
            const string text =
                "Mach Virtual Memory Statistics: (page size of 16384 bytes)\n" +
                "Pages free:                               10000.\n" +
                "Pages active:                            200000.\n" +
                "Pages inactive:                          150000.\n" +
                "Pages wired down:                        100000.\n" +
                "Pages occupied by compressor:             50000.\n";
            Assert.AreEqual((200000L + 100000L + 50000L) * 16384, SystemMemory.ParseVmStatUsed(text));
        }
    }

    public class UpdateParsingTests
    {
        [Test]
        public void MacNothingNew()
        {
            UpdateCheckResult r = SystemUpdates.ParseSoftwareUpdate("Software Update Tool\n\nFinding available software\nNo new software available.\n");
            Assert.IsTrue(r.Succeeded);
            Assert.AreEqual(0, r.Updates.Count);
        }

        [Test]
        public void MacTwoUpdates()
        {
            const string text =
                "Software Update Tool\n\nFinding available software\nSoftware Update found the following new or updated software:\n" +
                "* Label: macOS Sequoia 15.2-24C101\n" +
                "\tTitle: macOS Sequoia 15.2, Version: 15.2, Size: 3045842KiB, Recommended: YES, Action: restart, \n" +
                "* Label: Safari18.2SequoiaAuto-18.2\n" +
                "\tTitle: Safari, Version: 18.2, Size: 190000KiB, Recommended: YES, \n";
            UpdateCheckResult r = SystemUpdates.ParseSoftwareUpdate(text);
            Assert.IsTrue(r.Succeeded);
            Assert.AreEqual(2, r.Updates.Count);
            Assert.AreEqual("macOS Sequoia 15.2", r.Updates[0].Title);
            Assert.IsTrue(r.Updates[0].NeedsRestart);
            Assert.AreEqual("Safari 18.2", r.Updates[1].Title);
            Assert.IsFalse(r.Updates[1].NeedsRestart);
        }

        [Test]
        public void MacGarbageIsAFailure()
        {
            Assert.IsFalse(SystemUpdates.ParseSoftwareUpdate("something odd").Succeeded);
        }

        [Test]
        public void UbuntuAptList()
        {
            const string text =
                "Listing...\n" +
                "firefox/jammy-updates,jammy-security 133.0+build1 amd64 [upgradable from: 132.0]\n" +
                "libc6/jammy-updates 2.35-0ubuntu3.9 amd64 [upgradable from: 2.35-0ubuntu3.8]\n" +
                "linux-image-generic/jammy-updates 5.15.0.130 amd64 [upgradable from: 5.15.0.126]\n";
            UpdateCheckResult r = SystemUpdates.ParseAptUpgradable(text);
            Assert.AreEqual(3, r.Updates.Count);
            Assert.AreEqual("firefox 133.0+build1", r.Updates[0].Title);
            Assert.IsTrue(r.Updates[0].IsSecurity);
            Assert.IsFalse(r.Updates[1].IsSecurity);
            Assert.IsTrue(r.Updates[2].NeedsRestart);
            StringAssert.Contains("3 updates available, including 1 security update", UpdateSummary.Headline(r, "Ubuntu"));
        }
    }

    public class UbuntuInstallTests
    {
        [Test]
        public void UpgradeNeverRemovesPackagesAndKeepsSettings()
        {
            string script = SystemUpdates.LinuxUpgradeScript;
            StringAssert.Contains("apt-get -o DPkg::Lock::Timeout=600 update &&", script);
            StringAssert.Contains("-y --with-new-pkgs", script);
            StringAssert.Contains("--force-confold", script);
            StringAssert.EndsWith(" upgrade", script);
            StringAssert.DoesNotContain("dist-upgrade", script);
            StringAssert.DoesNotContain("full-upgrade", script);
            StringAssert.DoesNotContain("autoremove", script);
            StringAssert.DoesNotContain("remove", script.Replace("--with-new-pkgs", ""));
        }

        [Test]
        public void ExplainsAptErrors()
        {
            Assert.AreEqual("Ubuntu is busy installing updates in the background. Try again in a few minutes.",
                SystemUpdates.AptError("Reading package lists...\nE: Could not get lock /var/lib/dpkg/lock-frontend. It is held by process 1234 (unattended-upgr)\n", 100));
            Assert.AreEqual("Unable to fetch some archives, maybe run apt-get update or try with --fix-missing?",
                SystemUpdates.AptError("W: something\nE: Failed to fetch http://x\nE: Unable to fetch some archives, maybe run apt-get update or try with --fix-missing?", 100));
            Assert.AreEqual("The updater stopped with code 100.", SystemUpdates.AptError("no errors listed", 100));
        }
    }

    public class RecommenderTests
    {
        private const long MB = 1024 * 1024;

        [Test]
        public void Rules()
        {
            UnixPaths known = UnixPaths.For(OsKind.Linux, "/home/ann");
            Dictionary<string, CleanupCategory> byId = CleanupCatalog.Build(known).ToDictionary(c => c.Id);

            Assert.IsTrue(Recommender.IsRecommendedCleanup(byId["app-caches"], new ScanResult { Bytes = 50 * MB }));
            Assert.IsFalse(Recommender.IsRecommendedCleanup(byId["app-caches"], new ScanResult { Bytes = 49 * MB }));
            Assert.IsFalse(Recommender.IsRecommendedCleanup(byId["trash"], new ScanResult { Bytes = 5000 * MB }));
            Assert.IsFalse(Recommender.IsRecommendedCleanup(byId["app-caches"], new ScanResult { Bytes = 5000 * MB, Blocked = true }));

            Assert.IsTrue(Recommender.IsRecommendedToClose(new AppGroup { Name = "firefox", MemoryBytes = 600 * MB }));
            Assert.IsFalse(Recommender.IsRecommendedToClose(new AppGroup { Name = "Dropbox", MemoryBytes = 900 * MB }));
            Assert.IsFalse(Recommender.IsRecommendedToClose(new AppGroup { Name = "gnome-shell", MemoryBytes = 900 * MB, IsProtected = true }));
        }

        [Test]
        public void Banners()
        {
            StringAssert.Contains("disk is 90% full", Recommender.CleanBanner(100 * MB, 1, 1000 * MB, 100 * MB));
            StringAssert.DoesNotContain("full", Recommender.CleanBanner(100 * MB, 1, 1000 * MB, 500 * MB));
            StringAssert.Contains("Nothing needs closing", Recommender.MemoryBanner(100, 40, new List<AppGroup>()));
        }
    }
}
