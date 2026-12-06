using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class RecommenderTests
    {
        private const long MB = 1024 * 1024;
        private const long GB = 1024 * MB;
        private CultureInfo _savedCulture;

        [SetUp]
        public void UseInvariantCulture()
        {
            _savedCulture = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        }

        [TearDown]
        public void RestoreCulture()
        {
            Thread.CurrentThread.CurrentCulture = _savedCulture;
        }

        private static CleanupCategory Folder(string id)
        {
            return new FolderCategory(new KnownPaths(), id, id, "", true,
                new[] { new FolderTarget(@"C:\nowhere") }, TimeSpan.Zero);
        }

        private static ScanResult Scan(long bytes, bool blocked = false)
        {
            return new ScanResult { Bytes = bytes, Blocked = blocked };
        }

        private static AppGroup App(string name, long bytes, bool isProtected = false)
        {
            return new AppGroup { Name = name, MemoryBytes = bytes, IsProtected = isProtected };
        }

        [Test]
        public void RecommendsCleaningWhenAtLeast50MB()
        {
            Assert.IsTrue(Recommender.IsRecommendedCleanup(Folder("user-temp"), Scan(50 * MB)));
            Assert.IsFalse(Recommender.IsRecommendedCleanup(Folder("user-temp"), Scan(49 * MB)));
        }

        [Test]
        public void NeverRecommendsRecycleBinOrThumbnails()
        {
            Assert.IsFalse(Recommender.IsRecommendedCleanup(new RecycleBinCategory(), Scan(10 * GB)));
            Assert.IsFalse(Recommender.IsRecommendedCleanup(Folder("thumbnails"), Scan(10 * GB)));
        }

        [Test]
        public void DoesNotRecommendCleaningWhatIsBlocked()
        {
            Assert.IsFalse(Recommender.IsRecommendedCleanup(Folder("chrome-cache"), Scan(2 * GB, blocked: true)));
        }

        [Test]
        public void RecommendsClosingBigOrdinaryApps()
        {
            Assert.IsTrue(Recommender.IsRecommendedToClose(App("chrome", 500 * MB)));
            Assert.IsFalse(Recommender.IsRecommendedToClose(App("chrome", 499 * MB)));
        }

        [TestCase("OneDrive")]
        [TestCase("onedrive")]
        [TestCase("MsMpEng")]
        [TestCase("1Password")]
        [TestCase("nvcontainer")]
        [TestCase("RtkAudUService64")]
        public void NeverRecommendsClosingThingsPeopleWantRunning(string name)
        {
            Assert.IsFalse(Recommender.IsRecommendedToClose(App(name, 3 * GB)));
        }

        [Test]
        public void NeverRecommendsClosingProtected()
        {
            Assert.IsFalse(Recommender.IsRecommendedToClose(App("explorer", 3 * GB, isProtected: true)));
        }

        [Test]
        public void CleanBannerMentionsFullDriveOnlyWhenOver85Percent()
        {
            string full = Recommender.CleanBanner(3 * GB, 2, 100 * GB, 9 * GB, "C:");
            StringAssert.Contains("free up 3 GB", full);
            StringAssert.Contains("2 starred items", full);
            StringAssert.Contains("C: drive is 91% full (9 GB free)", full);

            string roomy = Recommender.CleanBanner(3 * GB, 1, 100 * GB, 50 * GB, "C:");
            StringAssert.Contains("starred item.", roomy);
            StringAssert.DoesNotContain("full", roomy);

            StringAssert.StartsWith("Nothing big to clean", Recommender.CleanBanner(0, 0, 100 * GB, 50 * GB, "C:"));
        }

        [Test]
        public void MemoryBannerCoversAllCases()
        {
            var two = new List<AppGroup> { App("a", 1 * GB), App("b", 1 * GB + 512 * MB) };
            var none = new List<AppGroup>();

            StringAssert.Contains("Memory is 87% full. Closing the 2 starred apps would free about 2.5 GB",
                Recommender.MemoryBanner(100 * GB, 87 * GB, two));
            StringAssert.Contains("no single app is using a lot",
                Recommender.MemoryBanner(100 * GB, 90 * GB, none));
            StringAssert.Contains("Memory looks fine (40% used). If your PC feels slow",
                Recommender.MemoryBanner(100 * GB, 40 * GB, two));
            StringAssert.Contains("Nothing needs closing",
                Recommender.MemoryBanner(100 * GB, 40 * GB, none));
        }
    }
}
