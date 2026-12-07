using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TidyPC.Core.Drivers;

namespace TidyPC.Tests
{
    public class VersionTextTests
    {
        [TestCase("572.16", "566.36", true)]
        [TestCase("566.36", "566.36", false)]
        [TestCase("566.36", "572.16", false)]
        [TestCase("1.10", "1.9", true)]
        [TestCase("01.07.00", "01.05.02", true)]
        [TestCase("2.0", "2.0.0", false)]
        [TestCase("2.0.1", "2.0", true)]
        [TestCase("", "1.0", false)]
        [TestCase("1.0", "", false)]
        [TestCase("Not installed", "1.0", false)]
        public void IsNewer(string available, string installed, bool expected)
        {
            Assert.AreEqual(expected, VersionText.IsNewer(available, installed));
        }

        [Test]
        public void AgeText()
        {
            var now = new DateTime(2026, 12, 7);
            Assert.AreEqual("from March 2024 (2 years ago)", VersionText.Age(new DateTime(2024, 3, 15), now));
            Assert.AreEqual("from June 2026 (6 months ago)", VersionText.Age(new DateTime(2026, 6, 1), now));
            Assert.AreEqual("from November 2026 (1 month ago)", VersionText.Age(new DateTime(2026, 11, 30), now));
            Assert.AreEqual("from December 2026", VersionText.Age(new DateTime(2026, 12, 1), now));
            Assert.AreEqual("", VersionText.Age(null, now));
            Assert.AreEqual(33, VersionText.MonthsOld(new DateTime(2024, 3, 15), now));
        }
    }

    public class PcInfoTests
    {
        [TestCase("32.0.15.6636", "566.36")]
        [TestCase("31.0.15.3623", "536.23")]
        [TestCase("30.0.14.7141", "471.41")]
        [TestCase("27.21.14.5671", "456.71")]
        [TestCase("", "")]
        [TestCase("1.2", "")]
        public void NvidiaVersionFromWindows(string windows, string expected)
        {
            Assert.AreEqual(expected, PcInfo.NvidiaVersionFromWindows(windows));
        }

        [TestCase("HP", true)]
        [TestCase("Hewlett-Packard", true)]
        [TestCase("HP Inc.", true)]
        [TestCase("ASUS", false)]
        [TestCase("HPE", false)]
        [TestCase("", false)]
        public void RecognisesHp(string maker, bool expected)
        {
            Assert.AreEqual(expected, PcInfo.IsHpName(maker));
        }

        [Test]
        public void WmiDatesAndMakers()
        {
            Assert.AreEqual(new DateTime(2024, 3, 15), PcInfo.WmiDate("20240315000000.000000+000"));
            Assert.IsNull(PcInfo.WmiDate("garbage"));
            Assert.IsNull(PcInfo.WmiDate(null));
            Assert.AreEqual("ASUS", PcInfo.ShortMaker("ASUSTeK COMPUTER INC."));
            Assert.AreEqual("MSI", PcInfo.ShortMaker("Micro-Star International Co., Ltd."));
            Assert.IsTrue(PcInfo.LooksLikePlaceholder("System Product Name"));
            Assert.IsTrue(PcInfo.LooksLikePlaceholder("To Be Filled By O.E.M."));
            Assert.IsFalse(PcInfo.LooksLikePlaceholder("HP ZBook Fury 16 G10"));
        }

        [Test]
        public void SummaryForHp()
        {
            var pc = new PcInfo
            {
                Manufacturer = "HP", Model = "HP ZBook Fury 16 G10 Mobile Workstation PC", BoardMaker = "HP", BoardProduct = "8B3F",
                BiosVersion = "V70 Ver. 01.05.02", BiosDate = new DateTime(2025, 6, 10),
            };
            Assert.IsTrue(pc.IsHp);
            Assert.IsFalse(pc.IsAsusBoard);
            Assert.AreEqual("HP ZBook Fury 16 G10 Mobile Workstation PC  ·  BIOS V70 Ver. 01.05.02 from June 2025 (18 months ago)",
                pc.Summary(new DateTime(2026, 12, 7)));
        }

        [Test]
        public void SummaryForAsusCustomBuild()
        {
            var pc = new PcInfo
            {
                Manufacturer = "System manufacturer", Model = "System Product Name",
                BoardMaker = "ASUSTeK COMPUTER INC.", BoardProduct = "ROG STRIX B650-A GAMING WIFI",
                BiosVersion = "2613", BiosDate = new DateTime(2025, 5, 2),
            };
            Assert.IsFalse(pc.IsHp);
            Assert.IsTrue(pc.IsAsusBoard);
            StringAssert.StartsWith("ASUS ROG STRIX B650-A GAMING WIFI motherboard  ·  BIOS 2613 from May 2025", pc.Summary(new DateTime(2026, 12, 7)));
        }

        [Test]
        public void NvidiaCardIsFound()
        {
            var pc = new PcInfo();
            pc.Gpus.Add(new GpuInfo { Name = "Intel(R) UHD Graphics 770", WindowsDriverVersion = "31.0.101.4502" });
            pc.Gpus.Add(new GpuInfo { Name = "NVIDIA GeForce RTX 4070", WindowsDriverVersion = "32.0.15.6636" });
            Assert.AreEqual("NVIDIA GeForce RTX 4070", pc.Nvidia.Name);
            Assert.AreEqual("566.36", pc.Nvidia.NvidiaVersion);
            Assert.AreEqual("", pc.Gpus[0].NvidiaVersion);
        }

        [Test]
        public void ReadingThisPcDoesNotThrow()
        {
            PcInfo pc = PcInfo.Read();
            Assert.IsNotNull(pc.Summary(DateTime.Now));
            TestContext.WriteLine(pc.Summary(DateTime.Now) + " | maker=" + pc.Manufacturer + " board=" + pc.BoardMaker + "/" + pc.BoardProduct);
        }
    }

    public class SignatureTests
    {
        [TestCase("CN=HP Inc., O=HP Inc., L=Palo Alto, S=California, C=US", "HP Inc.")]
        [TestCase("CN=NVIDIA Corporation, O=NVIDIA Corporation, L=Santa Clara, S=California, C=US", "NVIDIA Corporation")]
        [TestCase("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US", "Microsoft Corporation")]
        [TestCase("SERIALNUMBER=123, OID.1.3.6.1.4.1.311.60.2.1.3=US, CN=\"Evil, Inc.\", O=\"Evil, Inc.\", C=US", "Evil, Inc.")]
        [TestCase("CN=Someone, O=HP Inc. Fake, C=US", "HP Inc. Fake")]
        [TestCase("CN=No Organization, C=US", null)]
        [TestCase("", null)]
        public void ReadsOrganization(string subject, string expected)
        {
            Assert.AreEqual(expected, Signature.OrganizationOf(subject));
        }

        private static string SignedWindowsFile()
        {
            string dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
            Assume.That(File.Exists(dotnet), "needs dotnet.exe, which is signed by Microsoft");
            return dotnet;
        }

        [Test]
        public void TrustsAProperlySignedFileFromTheRightCompanyOnly()
        {
            string file = SignedWindowsFile();
            Assert.AreEqual(0, Signature.VerifyEmbeddedSignature(file));
            Assert.AreEqual("Microsoft Corporation", Signature.SignerOrganization(file));

            string problem;
            Assert.IsTrue(Signature.IsSignedBy(file, "Microsoft Corporation", out problem), problem);
            Assert.IsFalse(Signature.IsSignedBy(file, Signature.HP, out problem));
            StringAssert.Contains("not HP Inc.", problem);
        }

        [Test]
        public void RejectsUnsignedAndTamperedFiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), "TidyPCSig-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string unsigned = Path.Combine(dir, "unsigned.exe");
                File.WriteAllText(unsigned, "not a real program");
                Assert.AreNotEqual(0, Signature.VerifyEmbeddedSignature(unsigned));
                string problem;
                Assert.IsFalse(Signature.IsSignedBy(unsigned, Signature.HP, out problem));

                string tampered = Path.Combine(dir, "tampered.exe");
                File.Copy(SignedWindowsFile(), tampered);
                byte[] bytes = File.ReadAllBytes(tampered);
                bytes[bytes.Length / 3] ^= 0xFF; // change one byte inside the signed part
                File.WriteAllBytes(tampered, bytes);
                Assert.AreNotEqual(0, Signature.VerifyEmbeddedSignature(tampered), "a changed file must fail");
                Assert.IsFalse(Signature.IsSignedBy(tampered, "Microsoft Corporation", out problem));

                Assert.AreNotEqual(0, Signature.VerifyEmbeddedSignature(Path.Combine(dir, "missing.exe")));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }

    public class HpiaTests
    {
        [Test]
        public void FindsNewestVersionOnReleasePage()
        {
            const string html = "<a href=\"https://hpia.hpcloud.hp.com/downloads/hpia/hp-hpia-5.3.7.exe\">sp174326</a> ... " +
                                "older: hp-hpia-5.3.6.exe hp-hpia-5.10.0.exe? no: HP-HPIA-5.2.1.EXE";
            Assert.AreEqual("5.10.0", Hpia.LatestVersionFromPage(html));
            Assert.AreEqual("5.3.7", Hpia.LatestVersionFromPage("<a href=\"hp-hpia-5.3.7.exe\">"));
            Assert.IsNull(Hpia.LatestVersionFromPage("nothing here"));
            Assert.IsNull(Hpia.LatestVersionFromPage(null));
        }

        [TestCase("sp152345", "152345")]
        [TestCase("SP152345.exe", "152345")]
        [TestCase("152345", "152345")]
        [TestCase(" sp99999 ", "99999")]
        [TestCase("152345; del c:", null)]
        [TestCase("abc", null)]
        [TestCase("", null)]
        public void NormalizesSoftPaqIds(string input, string expected)
        {
            Assert.AreEqual(expected, Hpia.NormalizeSoftPaqId(input));
        }

        private const string XmlReport = @"<?xml version=""1.0"" encoding=""utf-8""?>
<HPIA>
  <Summary><Drivers><OutOfDate>1</OutOfDate></Drivers></Summary>
  <Recommendations>
    <BIOS>
      <Recommendation>
        <TargetComponent>BIOS</TargetComponent>
        <TargetVersion>01.05.02</TargetVersion>
        <ReferenceVersion>01.07.00</ReferenceVersion>
        <Comments>Critical</Comments>
        <Solution><Softpaq><Name>HP ZBook Fury 16 G10 System BIOS</Name><Version>01.07.00</Version><Url>ftp.hp.com/pub/softpaq/sp154001-154500/sp154321.exe</Url><ReleaseNotesUrl>ftp.hp.com/pub/softpaq/sp154001-154500/sp154321.html</ReleaseNotesUrl></Softpaq></Solution>
      </Recommendation>
    </BIOS>
    <Drivers>
      <Recommendation>
        <TargetComponent>Intel Wireless LAN Drivers</TargetComponent>
        <TargetVersion>23.40.0.4</TargetVersion>
        <ReferenceVersion>23.60.1.2</ReferenceVersion>
        <Solution><Softpaq><Id>sp153999</Id><Name>Intel WLAN</Name></Softpaq></Solution>
      </Recommendation>
      <Recommendation>
        <TargetComponent>Mystery Driver</TargetComponent>
        <TargetVersion>Not installed</TargetVersion>
        <ReferenceVersion>2.0</ReferenceVersion>
      </Recommendation>
    </Drivers>
    <Software>
      <Recommendation><TargetComponent>HP Notifications</TargetComponent><TargetVersion>1</TargetVersion><ReferenceVersion>2</ReferenceVersion></Recommendation>
    </Software>
  </Recommendations>
</HPIA>";

        [Test]
        public void ReadsXmlReport()
        {
            List<DriverUpdate> list = Hpia.ParseXmlReport(XmlReport);
            Assert.AreEqual(3, list.Count, "software is left out");

            DriverUpdate bios = list.Single(u => u.IsBios);
            Assert.AreEqual("01.05.02", bios.InstalledVersion);
            Assert.AreEqual("01.07.00", bios.AvailableVersion);
            Assert.AreEqual("154321", bios.SoftPaqId);
            Assert.IsTrue(bios.CanInstall);
            Assert.AreEqual("https://ftp.hp.com/pub/softpaq/sp154001-154500/sp154321.html", bios.InfoUrl);

            DriverUpdate wifi = list.Single(u => u.Name == "Intel Wireless LAN Drivers");
            Assert.AreEqual("Driver", wifi.Kind);
            Assert.AreEqual("153999", wifi.SoftPaqId);

            DriverUpdate mystery = list.Single(u => u.Name == "Mystery Driver");
            Assert.IsNull(mystery.SoftPaqId);
            Assert.IsFalse(mystery.CanInstall, "without a SoftPaq number it can't be installed");
        }

        private const string JsonReport = @"{
  ""HPIA"": {
    ""HPIAOperation"": ""Analyze"", ""ExitCode"": 0,
    ""Recommendations"": [
      { ""Name"": ""Mystery Driver"", ""SoftPaqID"": ""sp150001"", ""RecommendationValue"": ""Recommended"", ""ReleaseNotesUrl"": ""https://ftp.hp.com/x.html"" },
      { ""Name"": ""Intel Wireless LAN Drivers"", ""SoftPaqID"": ""sp153999"" }
    ]
  }
}";

        [Test]
        public void ReadsJsonReportAndFillsGapsInXml()
        {
            List<DriverUpdate> json = Hpia.ParseJsonReport(JsonReport);
            Assert.AreEqual(2, json.Count);
            Assert.AreEqual("150001", json[0].SoftPaqId);

            List<DriverUpdate> merged = Hpia.Merge(Hpia.ParseXmlReport(XmlReport), json);
            Assert.AreEqual(3, merged.Count);
            Assert.IsTrue(merged[0].IsBios, "BIOS first");
            DriverUpdate mystery = merged.Single(u => u.Name == "Mystery Driver");
            Assert.AreEqual("150001", mystery.SoftPaqId);
            Assert.IsTrue(mystery.CanInstall);
            Assert.AreEqual("2.0", mystery.AvailableVersion, "versions still come from the XML report");
        }

        [Test]
        public void JsonOnlyStillWorks()
        {
            List<DriverUpdate> merged = Hpia.Merge(new List<DriverUpdate>(), Hpia.ParseJsonReport(JsonReport));
            Assert.AreEqual(2, merged.Count);
        }

        [Test]
        public void ReadsReportFilesFromAFolder()
        {
            string dir = Path.Combine(Path.GetTempPath(), "TidyPCHpia-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "sub"));
            try
            {
                File.WriteAllText(Path.Combine(dir, "sub", "PC.xml"), XmlReport);
                File.WriteAllText(Path.Combine(dir, "PC.json"), JsonReport);
                File.WriteAllText(Path.Combine(dir, "other.xml"), "<not-a-report/>");
                File.WriteAllText(Path.Combine(dir, "broken.json"), "{ not json");
                Assert.AreEqual(3, Hpia.ReadReports(dir).Count);
                Assert.AreEqual(0, Hpia.ReadReports(Path.Combine(dir, "missing")).Count);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ExplainsExitCodes()
        {
            StringAssert.Contains("Restart", Hpia.Describe(3010));
            StringAssert.Contains("doesn't support this HP model", Hpia.Describe(4096));
            StringAssert.Contains("code 12345", Hpia.Describe(12345));
            StringAssert.Contains("version of Windows", Hpia.Describe(16386));
            Assert.IsTrue(Hpia.NeedsRestart(3010));
            Assert.IsFalse(Hpia.NeedsRestart(0));
            Assert.AreEqual("BIOS", Hpia.KindFromCategory("BIOS"));
            Assert.AreEqual("Driver", Hpia.KindFromCategory("Drivers"));
            Assert.AreEqual("Firmware", Hpia.KindFromCategory("Firmware"));
            Assert.IsNull(Hpia.KindFromCategory("Software"));
            Assert.IsNull(Hpia.KindFromCategory("Accessories"));
        }
    }

    public class NvidiaTests
    {
        [TestCase("NVIDIA GeForce RTX 4070", "GeForce RTX 4070")]
        [TestCase("NVIDIA GeForce RTX 4070 Super", "GeForce RTX 4070 SUPER")]
        [TestCase("NVIDIA GeForce GTX 1060 6GB", "GeForce GTX 1060")]
        [TestCase("NVIDIA GeForce GTX 760 Ti (OEM)", "GeForce GTX 760 Ti")]
        [TestCase("NVIDIA GeForce RTX 3060 Laptop GPU", "GeForce RTX 3060 Laptop GPU")]
        [TestCase("NVIDIA RTX A2000 8GB Laptop GPU", "RTX A2000")]
        [TestCase("Intel(R) UHD Graphics", null)]
        public void CleansWindowsNames(string windows, string expected)
        {
            Assert.AreEqual(expected, NvidiaDrivers.CleanWindowsName(windows));
        }

        private const string Series = @"<LookupValueSearch><LookupValues>
<LookupValue ParentID=""1""><Name>GeForce RTX 40 Series</Name><Value>129</Value></LookupValue>
<LookupValue ParentID=""1""><Name>GeForce RTX 40 Series (Notebooks)</Name><Value>130</Value></LookupValue>
</LookupValues></LookupValueSearch>";

        private const string Products = @"<LookupValueSearch><LookupValues>
<LookupValue ParentID=""129""><Name>NVIDIA GeForce RTX 4070</Name><Value>1015</Value></LookupValue>
<LookupValue ParentID=""129""><Name>GeForce RTX 4070 SUPER</Name><Value>1039</Value></LookupValue>
<LookupValue ParentID=""130""><Name>GeForce RTX 4070 Laptop GPU</Name><Value>1007</Value></LookupValue>
<LookupValue ParentID=""130""><Name>GeForce RTX 4070</Name><Value>9999</Value></LookupValue>
</LookupValues></LookupValueSearch>";

        [Test]
        public void MapsProductsForDesktopsAndLaptops()
        {
            Dictionary<string, string> desktop = NvidiaDrivers.ParseProducts(Series, Products, notebook: false);
            Assert.AreEqual("1015", desktop["GeForce RTX 4070"]);
            Assert.AreEqual("1039", desktop["GeForce RTX 4070 SUPER"]);
            Assert.IsFalse(desktop.ContainsKey("GeForce RTX 4070 Laptop GPU"));

            Dictionary<string, string> laptop = NvidiaDrivers.ParseProducts(Series, Products, notebook: true);
            Assert.AreEqual("1007", laptop["GeForce RTX 4070 Laptop GPU"]);
            Assert.AreEqual("9999", laptop["GeForce RTX 4070"]);
        }

        [Test]
        public void ReadsDriverLookup()
        {
            const string ok = @"{""Success"":""1"",""IDS"":[{""downloadInfo"":{""Success"":""1"",""ID"":""238000"",""Version"":""572.16"",
""DownloadURL"":""https://us.download.nvidia.com/Windows/572.16/572.16-desktop-win10-win11-64bit-international-dch-whql.exe"",
""DetailsURL"":""https://www.nvidia.com/en-us/drivers/details/238000/""}}]}";
            NvidiaDrivers.LatestDriver d = NvidiaDrivers.ParseDriverLookup(ok);
            Assert.AreEqual("572.16", d.Version);
            StringAssert.StartsWith("https://us.download.nvidia.com/", d.DownloadUrl);
            Assert.AreEqual("https://www.nvidia.com/en-us/drivers/details/238000/", d.DetailsUrl);

            Assert.IsNull(NvidiaDrivers.ParseDriverLookup(@"{""Success"":""0"",""IDS"":[]}"));
            Assert.IsNull(NvidiaDrivers.ParseDriverLookup(@"{""Success"":1,""IDS"":[]}"));
            Assert.IsNull(NvidiaDrivers.ParseDriverLookup("[]"));

            const string insecure = @"{""Success"":""1"",""IDS"":[{""downloadInfo"":{""Version"":""572.16"",""DownloadURL"":""http://example.com/x.exe""}}]}";
            Assert.IsNull(NvidiaDrivers.ParseDriverLookup(insecure).DownloadUrl, "only https downloads are used");
        }

        [Test]
        public void PrefersNewestGameReadyOverStudio()
        {
            const string json = @"{""Success"":""1"",""IDS"":[
{""downloadInfo"":{""Version"":""621.47"",""DownloadURL"":""https://us.download.nvidia.com/Windows/621.47/621.47-desktop-win10-win11-64bit-international-nsd-dch-whql.exe""}},
{""downloadInfo"":{""Version"":""620.02"",""DownloadURL"":""https://us.download.nvidia.com/Windows/620.02/620.02-desktop-win10-win11-64bit-international-dch-whql.exe""}},
{""downloadInfo"":{""Version"":""618.10"",""DownloadURL"":""https://us.download.nvidia.com/Windows/618.10/618.10-desktop-win10-win11-64bit-international-dch-whql.exe""}}]}";
            NvidiaDrivers.LatestDriver d = NvidiaDrivers.ParseDriverLookup(json);
            Assert.AreEqual("620.02", d.Version);
            Assert.IsFalse(d.IsStudio);

            const string studioOnly = @"{""Success"":""1"",""IDS"":[{""downloadInfo"":{""Version"":""621.47"",""DownloadURL"":""https://x/621.47-nsd-dch.exe""}}]}";
            Assert.AreEqual("621.47", NvidiaDrivers.ParseDriverLookup(studioOnly).Version);
        }
    }

    public class DriverCheckerTests
    {
        [Test]
        public void AsusNotesMentionOldBiosAndHowToUpdate()
        {
            var pc = new PcInfo
            {
                Manufacturer = "System manufacturer", Model = "System Product Name", BoardMaker = "ASUSTeK COMPUTER INC.",
                BoardProduct = "ROG STRIX B650-A GAMING WIFI", BiosVersion = "1654", BiosDate = new DateTime(2024, 3, 15),
            };
            var result = new DriverCheckResult();
            DriverChecker.AddAsusNotes(pc, new DateTime(2026, 12, 7), result);
            StringAssert.Contains("★ Your ASUS motherboard BIOS (version 1654) is from March 2024", result.Notes[0]);
            StringAssert.Contains("ROG STRIX B650-A GAMING WIFI", result.Notes[1]);
            StringAssert.Contains("EZ Flash", result.Notes[1]);
            Assert.AreEqual(DriverChecker.AsusSupportPage, DriverChecker.SupportPage(pc));

            pc.BiosDate = new DateTime(2026, 9, 1);
            var fresh = new DriverCheckResult();
            DriverChecker.AddAsusNotes(pc, new DateTime(2026, 12, 7), fresh);
            Assert.AreEqual(1, fresh.Notes.Count, "no 'old BIOS' note for a recent BIOS");
        }

        private static PcInfo HpWithNvidia()
        {
            var pc = new PcInfo { Manufacturer = "HP", Model = "OMEN by HP 25L Desktop" };
            pc.Gpus.Add(new GpuInfo { Name = "NVIDIA GeForce RTX 4070", WindowsDriverVersion = "32.0.15.6636" });
            return pc;
        }

        private static DriverUpdate FakeNvidia(GpuInfo gpu, bool notebook, List<string> notes)
        {
            return new DriverUpdate { Source = DriverSource.NVIDIA, Name = "NVIDIA driver", Kind = "Driver", AvailableVersion = "621.47", CanInstall = true };
        }

        [Test]
        public void HpPcUsesHpiaAndSkipsNvidiaWhenHpiaWorks()
        {
            bool nvidiaAsked = false;
            DriverCheckResult r = DriverChecker.Check(HpWithNvidia(), null,
                () => new Hpia.AnalyzeResult { ExitCode = 0, Updates = new List<DriverUpdate> { new DriverUpdate { Source = DriverSource.HP, Name = "BIOS", Kind = "BIOS", SoftPaqId = "1", CanInstall = true } } },
                (g, n, notes) => { nvidiaAsked = true; return null; }, new DateTime(2026, 12, 7));
            Assert.AreEqual(1, r.Updates.Count);
            Assert.IsFalse(nvidiaAsked, "HP's list already covers the NVIDIA driver");
        }

        [Test]
        public void HpPcFallsBackToNvidiaWhenHpiaCantHelp()
        {
            DriverCheckResult r = DriverChecker.Check(HpWithNvidia(), null,
                () => new Hpia.AnalyzeResult { ExitCode = 4096, Updates = new List<DriverUpdate>(), Message = Hpia.Describe(4096) },
                FakeNvidia, new DateTime(2026, 12, 7));
            Assert.AreEqual(DriverSource.NVIDIA, r.Updates.Single().Source);
            StringAssert.Contains("doesn't support this HP model", r.Notes[0]);

            DriverCheckResult crashed = DriverChecker.Check(HpWithNvidia(), null,
                () => { throw new InvalidOperationException("no internet."); }, FakeNvidia, new DateTime(2026, 12, 7));
            Assert.AreEqual(DriverSource.NVIDIA, crashed.Updates.Single().Source);
            StringAssert.Contains("no internet.", crashed.Notes[0]);
        }

        [Test]
        public void HpUpToDate()
        {
            DriverCheckResult r = DriverChecker.Check(new PcInfo { Manufacturer = "HP" }, null,
                () => new Hpia.AnalyzeResult { ExitCode = 256, Updates = new List<DriverUpdate>() }, FakeNvidia, new DateTime(2026, 12, 7));
            Assert.AreEqual(0, r.Updates.Count);
            StringAssert.Contains("up to date", r.Notes.Single());
        }

        [Test]
        public void OldNvidiaDriverGetsAHintWhenTheLookupFails()
        {
            var pc = new PcInfo { Manufacturer = "System manufacturer", Model = "System Product Name", BoardMaker = "Micro-Star International Co., Ltd.", BoardProduct = "MAG B650" };
            pc.Gpus.Add(new GpuInfo { Name = "NVIDIA GeForce RTX 3060", WindowsDriverVersion = "31.0.15.3623", DriverDate = new DateTime(2025, 1, 10) });
            DriverCheckResult r = DriverChecker.Check(pc, null, () => { throw new Exception("not HP"); },
                (g, n, notes) => { notes.Add("Couldn't reach NVIDIA."); return null; }, new DateTime(2026, 12, 7));
            Assert.AreEqual(0, r.Updates.Count);
            Assert.IsTrue(r.Notes.Any(n => n.StartsWith("\u2605 Your NVIDIA driver is from January 2025")), string.Join(" | ", r.Notes));
        }

        [Test]
        public void StoresFilesWhereOnlyAdministratorsCanWrite()
        {
            StringAssert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Storage.Root);
            StringAssert.StartsWith(Storage.Root, Hpia.ToolPath);
            StringAssert.StartsWith(Storage.Root, Storage.Downloads);
        }

        [Test]
        public void OnlyOpensHttpsLinks()
        {
            Assert.Throws<ArgumentException>(() => Web.Open("file:///C:/Windows/System32/cmd.exe"));
            Assert.Throws<ArgumentException>(() => Web.Open("http://example.com"));
            Assert.Throws<ArgumentException>(() => Web.Open(null));
        }

        [Test]
        public void SupportPages()
        {
            Assert.AreEqual(Hpia.SupportPage, DriverChecker.SupportPage(new PcInfo { Manufacturer = "HP" }));
            var nv = new PcInfo { Manufacturer = "Dell Inc." };
            nv.Gpus.Add(new GpuInfo { Name = "NVIDIA GeForce RTX 4060" });
            Assert.AreEqual(NvidiaDrivers.DriversPage, DriverChecker.SupportPage(nv));
            Assert.IsNull(DriverChecker.SupportPage(new PcInfo { Manufacturer = "Dell Inc." }));
        }
    }

    /// <summary>
    /// Talk to HP's and NVIDIA's real servers. Run separately in CI (they need the internet and can be slow),
    /// so a server outage never blocks a build, but their results show whether the online parts still work.
    /// </summary>
    [Category("Online")]
    public class OnlineTests
    {
        [Test]
        public void HpReleasePageListsHpia()
        {
            string version = Hpia.LatestVersionFromPage(Web.GetText(Hpia.ReleasePage));
            TestContext.WriteLine("Latest HPIA: " + version);
            Assert.IsNotNull(version);
        }

        [Test]
        public void HpiaDownloadsVerifiesUnpacksAndRuns()
        {
            var messages = new List<string>();
            string tool = Hpia.EnsureTool(new Progress<string>(messages.Add));
            Assert.IsTrue(File.Exists(tool));
            TestContext.WriteLine("HPImageAssistant.exe signer: " + Signature.SignerOrganization(tool));

            // GitHub's machines aren't HP PCs, so HPIA should say the platform isn't supported, without hanging.
            Hpia.AnalyzeResult result = Hpia.Analyze(null);
            TestContext.WriteLine("Analyze exit code: " + result.ExitCode + " - " + result.Message + " - updates: " + result.Updates.Count);
            Assert.AreNotEqual(-1, result.ExitCode, "HPIA must not hang");
            Assert.AreNotEqual(4097, result.ExitCode, "HPIA must accept TidyPC's command line");
        }

        [Test]
        public void NvidiaLookupFindsANewerDriverForAnOldOne()
        {
            var notes = new List<string>();
            var gpu = new GpuInfo { Name = "NVIDIA GeForce RTX 4070", WindowsDriverVersion = "31.0.15.3623" }; // 536.23, from 2023
            DriverUpdate update = NvidiaDrivers.Check(gpu, false, notes);
            TestContext.WriteLine(string.Join(" | ", notes));
            Assert.IsNotNull(update, string.Join(" | ", notes));
            TestContext.WriteLine("Latest NVIDIA: " + update.AvailableVersion + " " + update.DownloadUrl);
            Assert.IsTrue(VersionText.IsNewer(update.AvailableVersion, "536.23"));
            StringAssert.StartsWith("https://", update.DownloadUrl);
            Assert.IsTrue(update.CanInstall);
            if (update.DownloadUrl.Contains("-nsd-"))
                TestContext.WriteLine("NOTE: NVIDIA only offered a Studio driver for this lookup.");
        }

        [Test]
        public void NvidiaLookupVariantsDiagnostic()
        {
            string url = string.Format(NvidiaDrivers.DriverLookupUrl, "1015", "57", 1);
            foreach (string extra in NvidiaDrivers.LookupExtras)
            {
                string body;
                try { body = Web.GetText(url + extra); }
                catch (Exception ex) { body = "ERROR " + ex.Message; }
                NvidiaDrivers.LatestDriver d = null;
                try { d = NvidiaDrivers.ParseDriverLookup(body); } catch (Exception) { }
                int count = System.Text.RegularExpressions.Regex.Matches(body, "\"downloadInfo\"").Count;
                TestContext.WriteLine("variant '" + extra + "': " + body.Length + " chars, " + count + " results, picked " +
                                      (d == null ? "none" : d.Version + (d.IsStudio ? " (Studio)" : " (Game Ready)")));
            }
        }
    }
}
