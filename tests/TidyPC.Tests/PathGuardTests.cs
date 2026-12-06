using System.Collections.Generic;
using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class PathGuardTests
    {
        private static KnownPaths Fake()
        {
            return new KnownPaths
            {
                UserProfile = @"C:\Users\Ann",
                LocalAppData = @"C:\Users\Ann\AppData\Local",
                RoamingAppData = @"C:\Users\Ann\AppData\Roaming",
                Temp = @"C:\Users\Ann\AppData\Local\Temp\",
                WindowsDir = @"C:\Windows",
                ProgramData = @"C:\ProgramData",
                ProgramFiles = @"C:\Program Files",
                ProgramFilesX86 = @"C:\Program Files (x86)",
                PersonalFolders = new List<string>
                {
                    @"C:\Users\Ann\Documents", @"C:\Users\Ann\Downloads", @"C:\Users\Ann\OneDrive",
                },
            };
        }

        [TestCase(@"C:\Users\Ann\AppData\Local\Temp")]
        [TestCase(@"C:\Users\Ann\AppData\Local\Temp\")]
        [TestCase(@"C:\Windows\Temp")]
        [TestCase(@"C:\Windows\SoftwareDistribution\Download")]
        [TestCase(@"C:\Users\Ann\AppData\Local\Google\Chrome\User Data\Default\Cache")]
        [TestCase(@"C:\ProgramData\Microsoft\Windows\WER\ReportArchive")]
        public void AllowsCacheFolders(string path)
        {
            Assert.IsTrue(PathGuard.IsSafeToClean(path, Fake()), path);
        }

        [TestCase(@"C:\")]
        [TestCase(@"D:\")]
        [TestCase(@"C:\Users")]
        [TestCase(@"C:\Users\Ann")]
        [TestCase(@"C:\Users\ann\")]
        [TestCase(@"C:\Users\Ann\AppData")]
        [TestCase(@"C:\Users\Ann\AppData\Local")]
        [TestCase(@"C:\Windows")]
        [TestCase(@"C:\Program Files")]
        [TestCase(@"C:\ProgramData")]
        [TestCase(@"C:\Users\Ann\Documents")]
        [TestCase(@"C:\Users\Ann\Documents\Taxes")]
        [TestCase(@"C:\Users\Ann\Downloads\Temp")]
        [TestCase(@"C:\Users\Ann\OneDrive\AppData\Local\Temp")]
        [TestCase(@"C:\Users\Ann\AppData\Local\Temp\..\..\..\Documents")]
        [TestCase(@"relative\path")]
        [TestCase("")]
        public void RefusesImportantFolders(string path)
        {
            Assert.IsFalse(PathGuard.IsSafeToClean(path, Fake()), path);
        }

        [Test]
        public void IsSameOrInsideDoesNotMatchSimilarNames()
        {
            Assert.IsFalse(PathGuard.IsSameOrInside(@"C:\Users\Ann2", @"C:\Users\Ann"));
            Assert.IsTrue(PathGuard.IsSameOrInside(@"C:\Users\Ann\x", @"C:\Users\Ann"));
            Assert.IsTrue(PathGuard.IsSameOrInside(@"C:\x", @"C:\"));
        }
    }
}
