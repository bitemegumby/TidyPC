using System.Globalization;
using NUnit.Framework;
using TidyPC.Core;

namespace TidyPC.Tests
{
    public class ByteFormatTests
    {
        private static string F(long bytes)
        {
            return ByteFormat.Format(bytes, CultureInfo.InvariantCulture);
        }

        [Test]
        public void SmallValuesShowBytes()
        {
            Assert.AreEqual("0 bytes", F(0));
            Assert.AreEqual("1023 bytes", F(1023));
        }

        [Test]
        public void NegativeIsTreatedAsZero()
        {
            Assert.AreEqual("0 bytes", F(-5));
        }

        [Test]
        public void LargerValuesUseUnitsWithOneDecimal()
        {
            Assert.AreEqual("1.5 KB", F(1536));
            Assert.AreEqual("12.3 MB", F((long)(12.34 * 1024 * 1024)));
            Assert.AreEqual("2 GB", F(2L * 1024 * 1024 * 1024));
        }

        [Test]
        public void HundredsDropTheDecimal()
        {
            Assert.AreEqual("150 MB", F(150L * 1024 * 1024 + 300 * 1024));
        }
    }
}
