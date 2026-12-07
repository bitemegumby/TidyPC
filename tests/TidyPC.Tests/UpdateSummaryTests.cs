using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class UpdateSummaryTests
    {
        private static UpdateCheckResult Result(int normal, int security, bool restart = false)
        {
            var r = new UpdateCheckResult { Succeeded = true, RestartPending = restart };
            for (int i = 0; i < normal; i++) r.Updates.Add(new UpdateItem { Title = "u" + i });
            for (int i = 0; i < security; i++) r.Updates.Add(new UpdateItem { Title = "s" + i, IsSecurity = true });
            return r;
        }

        [Test]
        public void UpToDate()
        {
            StringAssert.Contains("Windows is up to date.", UpdateSummary.Headline(Result(0, 0), "Windows"));
            StringAssert.Contains("restart is needed", UpdateSummary.Headline(Result(0, 0, restart: true), "Windows"));
        }

        [Test]
        public void CountsAndSecurity()
        {
            StringAssert.Contains("3 updates available, including 1 security update.", UpdateSummary.Headline(Result(2, 1), "Windows"));
            StringAssert.Contains("4 updates available, including 2 security updates.", UpdateSummary.Headline(Result(2, 2), "Windows"));
            StringAssert.Contains("1 update available (a security update).", UpdateSummary.Headline(Result(0, 1), "Windows"));
            StringAssert.Contains("2 updates available.", UpdateSummary.Headline(Result(2, 0), "Windows"));
        }

        [Test]
        public void OnlyOptionalDriversMeansUpToDate()
        {
            // What the user's PC showed: Settings says "You're up to date", but 22 optional driver entries are waiting,
            // several of them the same driver listed once per device.
            var r = new UpdateCheckResult { Succeeded = true };
            for (int i = 0; i < 4; i++) r.Updates.Add(new UpdateItem { Title = "Intel(R) Corporation MEDIA Driver Update (20.40.12912.4)", IsOptional = true, IsDriver = true });
            for (int i = 0; i < 2; i++) r.Updates.Add(new UpdateItem { Title = "Intel Driver Update (2.3.20300.4905)", IsOptional = true, IsDriver = true });
            r.Updates.Add(new UpdateItem { Title = "HP Firmware Driver Update (1.10.0.0)", IsOptional = true, IsDriver = true });

            List<UpdateItem> merged = UpdateSummary.Consolidate(r.Updates);
            Assert.AreEqual(3, merged.Count);
            Assert.AreEqual(4, merged.Single(u => u.Title.Contains("MEDIA")).Count);
            r.Updates.Clear();
            r.Updates.AddRange(merged);

            string text = UpdateSummary.Headline(r, "Windows");
            StringAssert.StartsWith("\u2714 Windows is up to date.", text);
            StringAssert.Contains("3 optional driver updates are also available. Only install those if a device isn't working right.", text);
            Assert.AreEqual(0, r.RegularCount);
            Assert.AreEqual(7, r.OptionalCount);
        }

        [Test]
        public void RegularUpdatesComeFirstAndOptionalAreMentioned()
        {
            var r = new UpdateCheckResult { Succeeded = true };
            r.Updates.Add(new UpdateItem { Title = "Some driver", IsOptional = true, IsDriver = true });
            r.Updates.Add(new UpdateItem { Title = "2026-12 Cumulative Update", IsSecurity = true, NeedsRestart = true });
            List<UpdateItem> merged = UpdateSummary.Consolidate(r.Updates);
            Assert.IsFalse(merged[0].IsOptional, "regular updates are listed first");
            r.Updates.Clear();
            r.Updates.AddRange(merged);

            string text = UpdateSummary.Headline(r, "Windows");
            StringAssert.Contains("1 update available (a security update). Click Open updater to install.", text);
            StringAssert.Contains("1 optional driver update is also available.", text);
        }

        [Test]
        public void Failure()
        {
            string text = UpdateSummary.Headline(new UpdateCheckResult { Succeeded = false, Error = "offline" }, "Windows");
            StringAssert.StartsWith("Couldn't check for updates (offline)", text);
        }
    }
}
