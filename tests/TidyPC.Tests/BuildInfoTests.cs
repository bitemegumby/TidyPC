using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class BuildInfoTests
    {
        [Test]
        public void ShowsVersionBuildAndDate()
        {
            Assert.AreEqual("Version 1.0.2 · build 4bd5f9e · built 2026-12-08",
                BuildInfo.Format("1.0.2+4bd5f9e1c2a3b4c5d6e7f8091a2b3c4d5e6f7a8b", "2026-12-08"));
            Assert.AreEqual("Version 1.0.2", BuildInfo.Format("1.0.2", null));
            Assert.AreEqual("Version unknown", BuildInfo.Format("", ""));
        }

        [Test]
        public void TheAppCarriesItsBuildInfo()
        {
            string text = BuildInfo.Describe(typeof(TidyPC.Core.ByteFormat).Assembly);
            TestContext.WriteLine(text);
            StringAssert.StartsWith("Version ", text);
            StringAssert.Contains(" · built 20", text);
        }
    }
}
