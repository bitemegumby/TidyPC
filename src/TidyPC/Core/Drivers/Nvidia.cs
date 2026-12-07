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
using Microsoft.Win32;

namespace TidyPC.Core.Drivers
{
    /// <summary>
    /// Best-effort check for the latest NVIDIA driver, using the same lookups as NVIDIA's own driver search page.
    /// NVIDIA doesn't document these, so if they change TidyPC falls back to a link to NVIDIA's driver page.
    /// </summary>
    public static class NvidiaDrivers
    {
        public const string DriversPage = "https://www.nvidia.com/en-us/drivers/";
        public const string AppPage = "https://www.nvidia.com/en-us/software/nvidia-app/";
        private const string LookupUrl = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID={0}";
        public const string DriverLookupUrl =
            "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&pfid={0}&osID={1}&dch={2}";

        /// <summary>
        /// Extra options tried first: asking for several results lets TidyPC pick a Game Ready driver over a Studio one.
        /// If NVIDIA doesn't answer that, the plain lookup (which returns one driver) is used.
        /// </summary>
        public static readonly string[] LookupExtras = { "&numberOfResults=10", "" };
        /// <summary>NVIDIA's ID for 64-bit Windows 10, which also covers Windows 11 (same driver).</summary>
        private const string Windows64OsId = "57";

        private static readonly Regex WindowsNameRegex = new Regex(
            @"(?<=NVIDIA )(.*(?= \([A-Z]+\))|.*(?= [0-9]+GB)|.*(?= COLLECTORS EDITION)|.*(?= with Max-Q Design)|.*)");
        private static readonly Regex VariantRegex = new Regex(@".*(?= \([A-Z]+\))|.*(?= [0-9]+GB)|.*");
        private static readonly Regex NotebookSeriesRegex = new Regex(@".*(\(Notebook|Quadro Blade).*");

        /// <summary>"NVIDIA GeForce RTX 4070 Super" → "GeForce RTX 4070 SUPER", the name NVIDIA's lists use.</summary>
        public static string CleanWindowsName(string windowsName)
        {
            if (string.IsNullOrWhiteSpace(windowsName)) return null;
            Match m = WindowsNameRegex.Match(windowsName.Trim());
            if (!m.Success || m.Value.Trim().Length == 0) return null;
            return Regex.Replace(m.Value, @"\bSuper\b", "SUPER").Trim();
        }

        /// <summary>Product names in NVIDIA's lists, cleaned the same way ("NVIDIA GeForce GTX 1060 6GB" → "GeForce GTX 1060").</summary>
        public static string CleanListName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            string n = name.Replace("NVIDIA", "").Split('/')[0].Trim();
            return VariantRegex.Match(n).Value.Trim();
        }

        /// <summary>
        /// Builds "product name → product ID" for desktop or laptop cards from NVIDIA's series list (TypeID=2)
        /// and product list (TypeID=3).
        /// </summary>
        public static Dictionary<string, string> ParseProducts(string seriesXml, string productsXml, bool notebook)
        {
            var notebookSeries = new HashSet<string>(
                LookupValues(seriesXml).Where(v => NotebookSeriesRegex.IsMatch(v.Name)).Select(v => v.Value));

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (LookupValue v in LookupValues(productsXml))
            {
                bool isNotebook = v.ParentId != null && notebookSeries.Contains(v.ParentId);
                if (isNotebook != notebook) continue;
                string name = CleanListName(v.Name);
                if (name.Length > 0) map[name] = v.Value;
            }
            return map;
        }

        public sealed class LookupValue
        {
            public string ParentId;
            public string Name;
            public string Value;
        }

        public static List<LookupValue> LookupValues(string xml)
        {
            XDocument doc = XDocument.Parse(xml);
            return doc.Descendants().Where(e => e.Name.LocalName == "LookupValue")
                .Select(e => new LookupValue
                {
                    ParentId = (string)e.Attribute("ParentID"),
                    Name = (string)e.Elements().FirstOrDefault(x => x.Name.LocalName == "Name"),
                    Value = (string)e.Elements().FirstOrDefault(x => x.Name.LocalName == "Value"),
                })
                .Where(v => !string.IsNullOrEmpty(v.Name) && !string.IsNullOrEmpty(v.Value))
                .ToList();
        }

        public sealed class LatestDriver
        {
            public string Version;
            public string DownloadUrl;
            public string DetailsUrl;
            public bool IsStudio;
        }

        /// <summary>
        /// Reads NVIDIA's driver lookup answer: {"Success":"1","IDS":[{"downloadInfo":{"Version":"572.16","DownloadURL":"..."}}]}.
        /// Prefers the newest Game Ready driver; Studio drivers ("-nsd-" in the file name) are used only if nothing else is listed.
        /// </summary>
        public static LatestDriver ParseDriverLookup(string json)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var root = serializer.DeserializeObject(json) as IDictionary<string, object>;
            if (root == null) return null;
            object success;
            if (!root.TryGetValue("Success", out success) || Convert.ToString(success, CultureInfo.InvariantCulture) != "1") return null;

            object ids;
            if (!root.TryGetValue("IDS", out ids)) return null;
            var all = new List<LatestDriver>();
            foreach (object entry in (ids as IEnumerable) ?? new object[0])
            {
                var item = entry as IDictionary<string, object>;
                object infoObj;
                var info = item != null && item.TryGetValue("downloadInfo", out infoObj) ? infoObj as IDictionary<string, object> : null;
                if (info == null) continue;
                string version = Field(info, "Version");
                if (string.IsNullOrEmpty(version)) continue;
                string url = Field(info, "DownloadURL");
                all.Add(new LatestDriver
                {
                    Version = version,
                    DownloadUrl = url != null && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : null,
                    DetailsUrl = Field(info, "DetailsURL"),
                    IsStudio = url != null && url.IndexOf("-nsd-", StringComparison.OrdinalIgnoreCase) >= 0,
                });
            }
            if (all.Count == 0) return null;

            // Newest Game Ready driver; fall back to the newest of anything.
            IEnumerable<LatestDriver> gameReady = all.Where(d => !d.IsStudio);
            IEnumerable<LatestDriver> pool = gameReady.Any() ? gameReady : all;
            LatestDriver best = null;
            foreach (LatestDriver d in pool)
                if (best == null || VersionText.IsNewer(d.Version, best.Version)) best = d;
            return best;
        }

        private static string Field(IDictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return null;
            string s = Uri.UnescapeDataString(Convert.ToString(v, CultureInfo.InvariantCulture)).Trim();
            return s.Length == 0 ? null : s;
        }

        /// <summary>Looks up the newest driver for this card online. Returns null (with a note) when it can't tell.</summary>
        public static DriverUpdate Check(GpuInfo gpu, bool notebook, List<string> notes)
        {
            string installed = gpu.NvidiaVersion;
            string name = CleanWindowsName(gpu.Name);
            string fallback = "Compare on NVIDIA's driver page, or use the NVIDIA App to update.";
            if (name == null)
            {
                notes.Add("TidyPC couldn't read your NVIDIA card's name. " + fallback);
                return null;
            }

            LatestDriver latest;
            try
            {
                Dictionary<string, string> products = ParseProducts(
                    Web.GetText(string.Format(CultureInfo.InvariantCulture, LookupUrl, 2)),
                    Web.GetText(string.Format(CultureInfo.InvariantCulture, LookupUrl, 3)), notebook);
                string productId;
                if (!products.TryGetValue(name, out productId))
                {
                    notes.Add("NVIDIA's list doesn't include \"" + name + "\" yet. " + fallback);
                    return null;
                }
                string url = string.Format(CultureInfo.InvariantCulture, DriverLookupUrl, productId, Windows64OsId, UsesDchDriver() ? 1 : 0);
                latest = null;
                foreach (string extra in LookupExtras)
                {
                    try { latest = ParseDriverLookup(Web.GetText(url + extra)); }
                    catch (Exception) { latest = null; }
                    if (latest != null) break;
                }
            }
            catch (Exception)
            {
                notes.Add("Couldn't reach NVIDIA to check for a newer driver. " + fallback);
                return null;
            }

            if (latest == null)
            {
                notes.Add("NVIDIA didn't say which driver is newest for your " + name + ". " + fallback);
                return null;
            }

            if (!VersionText.IsNewer(latest.Version, installed))
            {
                notes.Add("✔ NVIDIA " + name + ": driver " + installed + " is the latest.");
                return null;
            }

            return new DriverUpdate
            {
                Source = DriverSource.NVIDIA,
                Kind = "Driver",
                Name = "NVIDIA " + name + " graphics driver",
                InstalledVersion = installed,
                AvailableVersion = latest.Version,
                DownloadUrl = latest.DownloadUrl,
                InfoUrl = latest.DetailsUrl ?? DriversPage,
                CanInstall = latest.DownloadUrl != null,
            };
        }

        /// <summary>Modern NVIDIA drivers are "DCH" drivers; this registry value tells which kind is installed.</summary>
        private static bool UsesDchDriver()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\nvlddmkm"))
                    return key == null || key.GetValue("DCHUVen") != null;
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>Downloads NVIDIA's installer, checks NVIDIA's signature, then opens the installer for the user to follow.</summary>
        public static void Install(DriverUpdate update, IProgress<string> progress)
        {
            if (update.DownloadUrl == null) throw new InvalidOperationException("No download link for this driver.");
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TidyPC", "Downloads");
            string file = Path.Combine(folder, "nvidia-driver-" + Regex.Replace(update.AvailableVersion, "[^0-9.]", "") + ".exe");

            if (progress != null) progress.Report("Downloading NVIDIA driver " + update.AvailableVersion + "...");
            Web.Download(update.DownloadUrl, file, new Progress<string>(p =>
            {
                if (progress != null) progress.Report("Downloading NVIDIA driver: " + p);
            }));

            if (progress != null) progress.Report("Checking NVIDIA's digital signature...");
            string problem;
            if (!Signature.IsSignedBy(file, Signature.Nvidia, out problem))
            {
                try { File.Delete(file); } catch (Exception) { /* ignore */ }
                throw new InvalidOperationException("TidyPC didn't run the NVIDIA download because " + problem + ".");
            }

            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = folder });
        }
    }
}
