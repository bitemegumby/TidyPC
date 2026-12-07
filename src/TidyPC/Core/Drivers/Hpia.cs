using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace TidyPC.Core.Drivers
{
    /// <summary>
    /// Runs HP Image Assistant (HPIA), HP's own tool for keeping HP business PCs' drivers, BIOS and firmware current.
    /// TidyPC downloads HPIA from HP, checks HP's signature, and uses it to check and install updates.
    /// </summary>
    public static class Hpia
    {
        /// <summary>Used if HP's release page can't be read. HP lists 5.3.7 as current (Dec 2026).</summary>
        public const string FallbackVersion = "5.3.7";
        public const string ReleasePage = "https://ftp.ext.hp.com/pub/caps-softpaq/cmit/HPIA.html";
        public const string DownloadUrlFormat = "https://hpia.hpcloud.hp.com/downloads/hpia/hp-hpia-{0}.exe";
        public const string SupportPage = "https://support.hp.com/us-en/drivers";

        /// <summary>HPIA is refreshed from HP after this many days, so HP's latest fixes are used.</summary>
        public const int RefreshAfterDays = 60;

        private static string Root
        {
            get { return Storage.Root; }
        }

        public static string ToolFolder { get { return Path.Combine(Root, "HPIA"); } }
        public static string ToolPath { get { return Path.Combine(ToolFolder, "HPImageAssistant.exe"); } }
        private static string WorkFolder { get { return Path.Combine(Root, "HPIA-work"); } }
        /// <summary>Written when TidyPC downloads HPIA; its date says when HPIA should be refreshed.</summary>
        private static string Marker { get { return Path.Combine(ToolFolder, "downloaded-by-tidypc.txt"); } }

        // ---------------------------------------------------------------- getting HPIA

        /// <summary>Finds the newest "hp-hpia-x.y.z.exe" mentioned on HP's release page.</summary>
        public static string LatestVersionFromPage(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            Version best = null;
            foreach (Match m in Regex.Matches(html, @"hp-hpia-(\d+(?:\.\d+){1,3})\.exe", RegexOptions.IgnoreCase))
            {
                Version v;
                if (Version.TryParse(m.Groups[1].Value, out v) && (best == null || v > best)) best = v;
            }
            return best == null ? null : best.ToString();
        }

        /// <summary>
        /// Makes sure a genuine, recent HPIA is ready, downloading it from HP when missing, older than
        /// <see cref="RefreshAfterDays"/> days, or not signed by HP. Returns the path to HPImageAssistant.exe.
        /// </summary>
        public static string EnsureTool(IProgress<string> progress)
        {
            string problem;
            if (File.Exists(ToolPath))
            {
                bool recent = File.Exists(Marker) &&
                              (DateTime.UtcNow - File.GetLastWriteTimeUtc(Marker)).TotalDays < RefreshAfterDays;
                if (recent && Signature.IsSignedBy(ToolPath, Signature.HP, out problem)) return ToolPath;
            }
            if (Directory.Exists(ToolFolder)) Directory.Delete(ToolFolder, true);

            Report(progress, "Finding the latest HP Image Assistant...");
            string version = null;
            try { version = LatestVersionFromPage(Web.GetText(ReleasePage)); }
            catch (Exception) { /* use the known version */ }
            if (string.IsNullOrEmpty(version)) version = FallbackVersion;

            string url = string.Format(CultureInfo.InvariantCulture, DownloadUrlFormat, version);
            string package = Path.Combine(Root, "Downloads", "hp-hpia-" + version + ".exe");
            Report(progress, "Downloading HP Image Assistant " + version + " from HP...");
            Web.Download(url, package, new Progress<string>(p => Report(progress, "Downloading HP Image Assistant: " + p)));

            Report(progress, "Checking HP's digital signature...");
            if (!Signature.IsSignedBy(package, Signature.HP, out problem))
            {
                TryDelete(package);
                throw new InvalidOperationException("TidyPC didn't use the HP Image Assistant download because " + problem + ".");
            }

            Report(progress, "Unpacking HP Image Assistant...");
            Directory.CreateDirectory(ToolFolder);
            // Standard HP SoftPaq switches: /s silent, /e extract only, /f target folder.
            int exit = Run(package, "/s /e /f \"" + ToolFolder + "\"", TimeSpan.FromMinutes(10));
            TryDelete(package);
            if (!File.Exists(ToolPath))
                throw new InvalidOperationException("HP Image Assistant couldn't be unpacked (code " + exit + ").");
            if (!Signature.IsSignedBy(ToolPath, Signature.HP, out problem))
                throw new InvalidOperationException("TidyPC didn't run HP Image Assistant because " + problem + ".");
            File.WriteAllText(Marker, "HP Image Assistant " + version + " downloaded " + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture));
            return ToolPath;
        }

        // ---------------------------------------------------------------- checking

        public sealed class AnalyzeResult
        {
            public int ExitCode { get; set; }
            public List<DriverUpdate> Updates { get; set; }
            public string Message { get; set; }
        }

        /// <summary>Asks HPIA which BIOS, driver and firmware updates this PC needs. Installs nothing.</summary>
        public static AnalyzeResult Analyze(IProgress<string> progress)
        {
            string tool = EnsureTool(progress);
            string reportFolder = NewFolder("report");

            Report(progress, "HP Image Assistant is checking this PC against HP's list. This can take a few minutes...");
            string common = " /Selection:All /Action:List /Silent /IgnoreGenericOsError /ReportFolder:\"" + reportFolder + "\"";
            int exit = RunTool(tool, "/Operation:Analyze /Category:BIOS,Drivers,Firmware" + common, TimeSpan.FromMinutes(30));
            if (exit == 4097)
            {
                // Older HPIA versions don't take a list of categories: check everything and keep BIOS, drivers and firmware.
                exit = RunTool(tool, "/Operation:Analyze /Category:All" + common, TimeSpan.FromMinutes(30));
            }

            var result = new AnalyzeResult { ExitCode = exit, Updates = new List<DriverUpdate>() };
            if (exit == 0 || exit == 256 || exit == 4104)
            {
                result.Updates = ReadReports(reportFolder);
                if (exit == 0 && result.Updates.Count == 0 && !HasAnyReport(reportFolder))
                    result.Message = "HP Image Assistant finished but didn't write a report.";
            }
            else
            {
                result.Message = Describe(exit);
            }
            return result;
        }

        // ---------------------------------------------------------------- installing

        /// <summary>
        /// Has HPIA install exactly these SoftPaqs, with HP's own installers (which also handle BitLocker and restarts for BIOS updates).
        /// Returns HPIA's exit code; see <see cref="Describe"/>.
        /// </summary>
        public static int Install(IEnumerable<string> softPaqIds, IProgress<string> progress)
        {
            List<string> ids = softPaqIds.Select(NormalizeSoftPaqId).Where(id => id != null).Distinct().ToList();
            if (ids.Count == 0) return 257;

            string tool = EnsureTool(progress);
            string folder = NewFolder("install");
            string list = Path.Combine(folder, "softpaqs.txt");
            File.WriteAllLines(list, ids);
            string downloads = Path.Combine(folder, "softpaqs");
            Directory.CreateDirectory(downloads);

            Report(progress, "HP Image Assistant is downloading and installing " + ids.Count +
                             (ids.Count == 1 ? " update" : " updates") + ". Don't turn off the PC...");
            return RunTool(tool,
                "/Operation:Analyze /Action:Install /SPList:\"" + list + "\" /Silent /AutoCleanup" +
                " /ReportFolder:\"" + folder + "\" /SoftPaqDownloadFolder:\"" + downloads + "\"",
                TimeSpan.FromHours(2));
        }

        /// <summary>"sp152345", "SP152345.exe" or "152345" → "152345".</summary>
        public static string NormalizeSoftPaqId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            Match m = Regex.Match(id.Trim(), @"^(?:sp)?(\d{3,8})(?:\.exe)?$", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>Plain-language meaning of HPIA's exit codes (from HP's HPIA User Guide).</summary>
        public static string Describe(int code)
        {
            switch (code)
            {
                case 0: return "Done.";
                case 256: return "No updates needed.";
                case 257: return "No updates were selected.";
                case 3010: return "Installed. Restart the PC to finish.";
                case 3011: return "Some updates can't be installed automatically. Use HP's support page for those.";
                case 3020: return "Some updates didn't install. Use HP's support page to install them manually.";
                case 4096: return "HP Image Assistant doesn't support this HP model. Use HP's support page instead.";
                case 4098: return "No internet connection.";
                case 4099: return "HP didn't recognise one of the selected updates.";
                case 4102: return "This PC needs TLS 1.2 turned on to reach HP.";
                case 4103: return "Couldn't reach HP's servers. Try again later.";
                case 8199: return "An update couldn't be downloaded from HP. Try again later.";
                case 8200: return "An update couldn't be unpacked.";
                case 16384:
                case 16385:
                case 16389: return "HP's list for this PC couldn't be read. Try again later.";
                case 16386: return "HP doesn't have an update list for this PC's version of Windows.";
                case -1: return "HP Image Assistant took too long and was stopped.";
                default: return "HP Image Assistant stopped with code " + code + ".";
            }
        }

        public static bool NeedsRestart(int code)
        {
            return code == 3010;
        }

        // ---------------------------------------------------------------- reading HPIA's report

        public static List<DriverUpdate> ReadReports(string folder)
        {
            var fromXml = new List<DriverUpdate>();
            var fromJson = new List<DriverUpdate>();
            if (!Directory.Exists(folder)) return fromXml;

            foreach (string file in Directory.GetFiles(folder, "*.xml", SearchOption.AllDirectories))
            {
                try { fromXml.AddRange(ParseXmlReport(File.ReadAllText(file))); }
                catch (Exception) { /* not a report */ }
            }
            foreach (string file in Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories))
            {
                try { fromJson.AddRange(ParseJsonReport(File.ReadAllText(file))); }
                catch (Exception) { /* not a report */ }
            }
            return Merge(fromXml, fromJson);
        }

        private static bool HasAnyReport(string folder)
        {
            return Directory.Exists(folder) &&
                   (Directory.GetFiles(folder, "*.xml", SearchOption.AllDirectories).Length > 0 ||
                    Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Length > 0);
        }

        /// <summary>
        /// The XML report lists recommendations under Recommendations/BIOS, /Drivers, /Firmware, /Software, each with
        /// TargetComponent, TargetVersion (installed), ReferenceVersion (available), Comments and a Solution/Softpaq.
        /// </summary>
        public static List<DriverUpdate> ParseXmlReport(string xml)
        {
            var list = new List<DriverUpdate>();
            XDocument doc = XDocument.Parse(xml);
            foreach (XElement rec in doc.Descendants().Where(e => Is(e, "Recommendation")))
            {
                XElement category = rec.Parent;
                if (category == null || !rec.Ancestors().Any(a => Is(a, "Recommendations"))) continue;
                string kind = KindFromCategory(category.Name.LocalName);
                if (kind == null) continue; // software and accessories aren't offered

                XElement softpaq = rec.Descendants().FirstOrDefault(e => Is(e, "Softpaq") || Is(e, "SoftPaq"));
                string name = Child(rec, "TargetComponent") ?? (softpaq == null ? null : Child(softpaq, "Name")) ?? "HP update";
                string id = FindSoftPaqId(softpaq ?? rec);

                list.Add(new DriverUpdate
                {
                    Source = DriverSource.HP,
                    Kind = kind,
                    Name = name,
                    InstalledVersion = Child(rec, "TargetVersion") ?? "",
                    AvailableVersion = Child(rec, "ReferenceVersion") ?? (softpaq == null ? "" : Child(softpaq, "Version") ?? ""),
                    SoftPaqId = id,
                    InfoUrl = FullUrl(Descendant(rec, "ReleaseNotesUrl")),
                    CanInstall = id != null,
                });
            }
            return list;
        }

        /// <summary>The JSON report: HPIA.Recommendations[] with Name, SoftPaqID, ReleaseNotesUrl and more.</summary>
        public static List<DriverUpdate> ParseJsonReport(string json)
        {
            var list = new List<DriverUpdate>();
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            object root = serializer.DeserializeObject(json);
            object hpia = Get(root, "HPIA");
            var recs = Get(hpia, "Recommendations") as IEnumerable;
            if (recs == null || recs is string) return list;

            foreach (object rec in recs)
            {
                string category = Text(Get(rec, "Category")) ?? Text(Get(rec, "Type")) ?? "Drivers";
                string kind = KindFromCategory(category);
                if (kind == null) continue;
                string id = NormalizeSoftPaqId(Text(Get(rec, "SoftPaqID")) ?? Text(Get(rec, "SoftPaqId")) ?? Text(Get(rec, "SoftpaqId")));
                list.Add(new DriverUpdate
                {
                    Source = DriverSource.HP,
                    Kind = kind,
                    Name = Text(Get(rec, "TargetComponent")) ?? Text(Get(rec, "Name")) ?? "HP update",
                    InstalledVersion = Text(Get(rec, "TargetVersion")) ?? "",
                    AvailableVersion = Text(Get(rec, "ReferenceVersion")) ?? Text(Get(rec, "Version")) ?? "",
                    SoftPaqId = id,
                    InfoUrl = FullUrl(Text(Get(rec, "ReleaseNotesUrl"))),
                    CanInstall = id != null,
                });
            }
            return list;
        }

        /// <summary>Prefers the XML report (it has versions); fills in SoftPaq numbers from the JSON report when missing.</summary>
        public static List<DriverUpdate> Merge(List<DriverUpdate> fromXml, List<DriverUpdate> fromJson)
        {
            List<DriverUpdate> primary = fromXml.Count > 0 ? fromXml : fromJson;
            if (primary == fromXml)
            {
                foreach (DriverUpdate u in primary.Where(x => x.SoftPaqId == null))
                {
                    DriverUpdate match = fromJson.FirstOrDefault(j => j.SoftPaqId != null && SameName(j.Name, u.Name));
                    if (match != null)
                    {
                        u.SoftPaqId = match.SoftPaqId;
                        u.CanInstall = true;
                        if (string.IsNullOrEmpty(u.InfoUrl)) u.InfoUrl = match.InfoUrl;
                    }
                }
            }

            // The same SoftPaq can appear in more than one report file; keep one.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<DriverUpdate>();
            foreach (DriverUpdate u in primary)
            {
                string key = u.SoftPaqId ?? (u.Name + "|" + u.AvailableVersion);
                if (seen.Add(key)) result.Add(u);
            }
            return result
                .OrderBy(u => u.IsBios ? 0 : u.Kind == "Firmware" ? 1 : 2)
                .ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool SameName(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0 || b.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string KindFromCategory(string category)
        {
            if (string.IsNullOrWhiteSpace(category)) return null;
            string c = category.Trim();
            if (c.Equals("BIOS", StringComparison.OrdinalIgnoreCase)) return "BIOS";
            if (c.StartsWith("Firmware", StringComparison.OrdinalIgnoreCase)) return "Firmware";
            if (c.StartsWith("Driver", StringComparison.OrdinalIgnoreCase)) return "Driver";
            return null;
        }

        private static string FindSoftPaqId(XElement scope)
        {
            foreach (string field in new[] { "Id", "SoftPaqId", "SoftpaqId", "Number", "Url" })
            {
                string value = Descendant(scope, field);
                if (value == null) continue;
                string id = NormalizeSoftPaqId(value);
                if (id != null) return id;
                // URLs look like ftp.hp.com/pub/softpaq/sp154001-154500/sp154321.exe: the number in the
                // file name is the SoftPaq, not the folder's range.
                Match file = Regex.Match(value, @"sp(\d{3,8})\.(?:exe|html|cva)\b", RegexOptions.IgnoreCase | RegexOptions.RightToLeft);
                if (file.Success) return file.Groups[1].Value;
            }
            return null;
        }

        private static string FullUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            url = url.Trim();
            return url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? url : "https://" + url.TrimStart('/');
        }

        private static bool Is(XElement e, string name)
        {
            return string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);
        }

        private static string Child(XElement e, string name)
        {
            XElement c = e.Elements().FirstOrDefault(x => Is(x, name));
            return c == null || string.IsNullOrWhiteSpace(c.Value) ? null : c.Value.Trim();
        }

        private static string Descendant(XElement e, string name)
        {
            XElement c = e.Descendants().FirstOrDefault(x => Is(x, name) && !x.HasElements);
            return c == null || string.IsNullOrWhiteSpace(c.Value) ? null : c.Value.Trim();
        }

        private static object Get(object node, string key)
        {
            var dict = node as IDictionary<string, object>;
            if (dict == null) return null;
            foreach (KeyValuePair<string, object> kv in dict)
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }

        private static string Text(object value)
        {
            if (value == null) return null;
            string s = Convert.ToString(value, CultureInfo.InvariantCulture);
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }

        // ---------------------------------------------------------------- helpers

        private static string NewFolder(string kind)
        {
            string folder = Path.Combine(WorkFolder, kind + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            CleanOldFolders(kind, keep: folder);
            return folder;
        }

        /// <summary>Keeps TidyPC's own HPIA work folder from growing: removes earlier runs.</summary>
        private static void CleanOldFolders(string kind, string keep)
        {
            try
            {
                foreach (string old in Directory.GetDirectories(WorkFolder, kind + "-*"))
                    if (!string.Equals(old, keep, StringComparison.OrdinalIgnoreCase)) Directory.Delete(old, true);
            }
            catch (Exception) { /* not important */ }
        }

        /// <summary>Runs HPIA after checking, right before starting it, that it is still HP's genuine file.</summary>
        private static int RunTool(string tool, string arguments, TimeSpan timeout)
        {
            string problem;
            if (!Signature.IsSignedBy(tool, Signature.HP, out problem))
                throw new InvalidOperationException("TidyPC didn't run HP Image Assistant because " + problem + ".");
            return Run(tool, arguments, timeout);
        }

        private static int Run(string file, string arguments, TimeSpan timeout)
        {
            var psi = new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(file),
            };
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit((int)Math.Min(int.MaxValue, timeout.TotalMilliseconds)))
                {
                    try { p.Kill(); } catch (Exception) { /* already gone */ }
                    return -1;
                }
                return p.ExitCode;
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { /* not important */ }
        }

        private static void Report(IProgress<string> progress, string message)
        {
            if (progress != null) progress.Report(message);
        }
    }
}
