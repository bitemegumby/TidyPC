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
        public void Failure()
        {
            string text = UpdateSummary.Headline(new UpdateCheckResult { Succeeded = false, Error = "offline" }, "Windows");
            StringAssert.StartsWith("Couldn't check for updates (offline)", text);
        }
    }
}
