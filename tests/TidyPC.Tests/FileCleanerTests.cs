using System;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class FileCleanerTests
    {
        private string _work;
        private KnownPaths _known;

        [SetUp]
        public void SetUp()
        {
            _work = Path.Combine(Path.GetTempPath(), "TidyPCTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_work);
            _known = KnownPaths.Current();
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(Path.Combine(Path.GetTempPath(), "TidyPCTests"), true); }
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
        public void CleanDeletesFilesAndEmptySubfoldersButKeepsTarget()
        {
            string target = Dir("cache");
            MakeFile(target, "a.tmp", 100);
            MakeFile(Path.Combine(target, "sub", "deeper"), "b.tmp", 50);

            Assert.AreEqual(150, FileCleaner.Measure(new FolderTarget(target), TimeSpan.Zero));

            CleanResult r = FileCleaner.Clean(new FolderTarget(target), TimeSpan.Zero, _known);

            Assert.AreEqual(150, r.BytesFreed);
            Assert.AreEqual(2, r.FilesDeleted);
            Assert.AreEqual(0, r.FilesSkipped);
            Assert.IsTrue(Directory.Exists(target), "target folder itself must stay");
            Assert.IsEmpty(Directory.GetFileSystemEntries(target));
        }

        [Test]
        public void CleanRespectsMinAge()
        {
            string target = Dir("temp");
            string oldFile = MakeFile(target, "old.tmp", 10, ageHours: 48);
            string newFile = MakeFile(target, "new.tmp", 10, ageHours: 0);

            Assert.AreEqual(10, FileCleaner.Measure(new FolderTarget(target), TimeSpan.FromHours(24)));
            FileCleaner.Clean(new FolderTarget(target), TimeSpan.FromHours(24), _known);

            Assert.IsFalse(File.Exists(oldFile));
            Assert.IsTrue(File.Exists(newFile));
        }

        [Test]
        public void CleanSkipsLockedFile()
        {
            string target = Dir("locked");
            string locked = MakeFile(target, "inuse.tmp", 10);
            MakeFile(target, "free.tmp", 10);

            CleanResult r;
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                r = FileCleaner.Clean(new FolderTarget(target), TimeSpan.Zero, _known);
            }

            Assert.AreEqual(1, r.FilesDeleted);
            Assert.AreEqual(1, r.FilesSkipped);
            Assert.IsTrue(File.Exists(locked));
        }

        [Test]
        public void CleanDeletesReadOnlyFile()
        {
            string target = Dir("ro");
            string ro = MakeFile(target, "ro.tmp", 10);
            File.SetAttributes(ro, FileAttributes.ReadOnly);

            CleanResult r = FileCleaner.Clean(new FolderTarget(target), TimeSpan.Zero, _known);

            Assert.AreEqual(1, r.FilesDeleted);
            Assert.IsFalse(File.Exists(ro));
        }

        [Test]
        public void CleanDoesNotFollowJunction()
        {
            string target = Dir("withlink");
            string precious = Dir("precious");
            string preciousFile = MakeFile(precious, "keep-me.txt", 10);
            string link = Path.Combine(target, "link");

            var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + precious + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            using (Process p = Process.Start(psi)) { p.WaitForExit(); }
            Assume.That(Directory.Exists(link), "could not create junction on this machine");

            Assert.AreEqual(0, FileCleaner.Measure(new FolderTarget(target), TimeSpan.Zero));
            FileCleaner.Clean(new FolderTarget(target), TimeSpan.Zero, _known);

            Assert.IsTrue(File.Exists(preciousFile), "files behind a junction must never be deleted");
        }

        [Test]
        public void PatternAndNonRecursiveLimitWhatCounts()
        {
            string target = Dir("thumbs");
            MakeFile(target, "thumbcache_256.db", 30);
            MakeFile(target, "other.db", 30);
            MakeFile(Path.Combine(target, "sub"), "thumbcache_32.db", 30);

            var t = new FolderTarget(target, "thumbcache_*.db", recursive: false);
            Assert.AreEqual(30, FileCleaner.Measure(t, TimeSpan.Zero));

            CleanResult r = FileCleaner.Clean(t, TimeSpan.Zero, _known);
            Assert.AreEqual(1, r.FilesDeleted);
            Assert.IsTrue(File.Exists(Path.Combine(target, "other.db")));
            Assert.IsTrue(File.Exists(Path.Combine(target, "sub", "thumbcache_32.db")));
        }

        [Test]
        public void MissingFolderIsZeroAndHarmless()
        {
            string missing = Path.Combine(_work, "nope");
            Assert.AreEqual(0, FileCleaner.Measure(new FolderTarget(missing), TimeSpan.Zero));
            Assert.AreEqual(0, FileCleaner.Clean(new FolderTarget(missing), TimeSpan.Zero, _known).FilesDeleted);
        }

        [Test]
        public void CleanRefusesProtectedFolder()
        {
            Assert.Throws<InvalidOperationException>(() =>
                FileCleaner.Clean(new FolderTarget(_known.UserProfile), TimeSpan.Zero, _known));
        }
    }
}
