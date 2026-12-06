using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class MemoryTests
    {
        private static ProcessSnapshot P(int id, string name, long mb, bool window = false, int session = 1, string desc = null)
        {
            return new ProcessSnapshot
            {
                Id = id, Name = name, MemoryBytes = mb * 1024 * 1024,
                HasWindow = window, SessionId = session, Description = desc,
            };
        }

        [Test]
        public void GroupsByNameIgnoringCaseAndAddsMemory()
        {
            List<AppGroup> groups = AppGrouper.Group(new[]
            {
                P(1, "chrome", 300, window: true, desc: "Google Chrome"),
                P(2, "Chrome", 200),
                P(3, "chrome", 100),
                P(4, "Spotify", 250, window: true),
            }, sessionId: 1, ownProcessId: 999);

            Assert.AreEqual(2, groups.Count);
            AppGroup chrome = groups[0];
            Assert.AreEqual(600L * 1024 * 1024, chrome.MemoryBytes);
            Assert.AreEqual(3, chrome.ProcessCount);
            Assert.IsTrue(chrome.HasWindow);
            Assert.AreEqual("Google Chrome", chrome.DisplayName);
            Assert.AreEqual("Spotify", groups[1].DisplayName, "falls back to the process name");
        }

        [Test]
        public void SortsBiggestFirst()
        {
            List<AppGroup> groups = AppGrouper.Group(new[]
            {
                P(1, "small", 10), P(2, "big", 900), P(3, "medium", 200),
            }, 1, 999);
            CollectionAssert.AreEqual(new[] { "big", "medium", "small" }, groups.Select(g => g.Name).ToArray());
        }

        [Test]
        public void LeavesOutOtherSessions()
        {
            List<AppGroup> groups = AppGrouper.Group(new[]
            {
                P(1, "svchost", 500, session: 0), P(2, "notepad", 5, session: 1),
            }, 1, 999);
            Assert.AreEqual(1, groups.Count);
            Assert.AreEqual("notepad", groups[0].Name);
        }

        [Test]
        public void MarksWindowsPartsAndTidyPCItselfAsProtected()
        {
            List<AppGroup> groups = AppGrouper.Group(new[]
            {
                P(1, "explorer", 100, window: true), P(2, "dwm", 100),
                P(3, "MyCopyOfThisApp", 50), P(4, "notepad", 5),
            }, 1, ownProcessId: 3);

            Dictionary<string, AppGroup> byName = groups.ToDictionary(g => g.Name);
            Assert.IsTrue(byName["explorer"].IsProtected);
            Assert.IsTrue(byName["dwm"].IsProtected);
            Assert.IsTrue(byName["MyCopyOfThisApp"].IsProtected, "own process (even if renamed)");
            Assert.IsFalse(byName["notepad"].IsProtected);
        }

        [TestCase("csrss", true)]
        [TestCase("CSRSS.exe", true)]
        [TestCase("explorer", true)]
        [TestCase("TidyPC", true)]
        [TestCase("", true)]
        [TestCase("chrome", false)]
        [TestCase("Spotify", false)]
        [TestCase("Teams", false)]
        public void ProtectedList(string name, bool expected)
        {
            Assert.AreEqual(expected, ProtectedProcesses.IsProtected(name));
        }

        [Test]
        public void LiveSnapshotFindsThisTestRun()
        {
            List<ProcessSnapshot> snaps = ProcessProvider.Snapshot();
            int me = ProcessProvider.CurrentProcessId();
            Assert.IsTrue(snaps.Any(s => s.Id == me));

            long total, used;
            Assert.IsTrue(SystemMemory.TryGet(out total, out used));
            Assert.Greater(total, 0);
            Assert.Greater(used, 0);
            Assert.LessOrEqual(used, total);
        }
    }
}
