using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class CleanupCatalogTests
    {
        [Test]
        public void HasTheCoreCategoriesWithSafeDefaults()
        {
            List<CleanupCategory> cats = CleanupCatalog.Build(KnownPaths.Current());
            Dictionary<string, CleanupCategory> byId = cats.ToDictionary(c => c.Id);

            string[] expected =
            {
                "user-temp", "windows-temp", "recycle-bin", "windows-update",
                "delivery-optimization", "crash-reports", "thumbnails",
            };
            foreach (string id in expected) Assert.IsTrue(byId.ContainsKey(id), "missing " + id);

            Assert.IsFalse(byId["recycle-bin"].CheckedByDefault, "Recycle Bin must start unticked");
            Assert.IsFalse(byId["thumbnails"].CheckedByDefault, "thumbnails must start unticked");
            Assert.IsTrue(byId["user-temp"].CheckedByDefault);
            Assert.IsTrue(byId["windows-update"].CheckedByDefault);

            Assert.AreEqual(cats.Count, byId.Count, "ids must be unique");
        }

        [Test]
        public void NoTargetIsAnImportantFolderOrInsidePersonalFiles()
        {
            KnownPaths known = KnownPaths.Current();
            foreach (FolderCategory cat in CleanupCatalog.Build(known).OfType<FolderCategory>())
            {
                Assert.IsNotEmpty(cat.Targets, cat.Id);
                foreach (FolderTarget t in cat.Targets)
                {
                    Assert.IsTrue(PathGuard.IsSafeToClean(t.Path, known), cat.Id + ": " + t.Path);
                    foreach (string personal in known.PersonalFolders)
                        Assert.IsFalse(PathGuard.IsSameOrInside(t.Path, personal), cat.Id + ": " + t.Path);
                }
            }
        }

        [Test]
        public void TempFoldersKeepRecentFiles()
        {
            Dictionary<string, FolderCategory> byId = CleanupCatalog.Build(KnownPaths.Current())
                .OfType<FolderCategory>().ToDictionary(c => c.Id);
            Assert.AreEqual(24, byId["user-temp"].MinAge.TotalHours);
            Assert.AreEqual(24, byId["windows-temp"].MinAge.TotalHours);
        }

        [Test]
        public void ScanningEverythingDoesNotThrow()
        {
            foreach (CleanupCategory cat in CleanupCatalog.Build(KnownPaths.Current()))
            {
                ScanResult r = cat.Scan();
                Assert.GreaterOrEqual(r.Bytes, 0, cat.Id);
            }
        }
    }
}
