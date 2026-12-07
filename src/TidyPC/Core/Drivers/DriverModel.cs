using System;
using System.Collections.Generic;
using System.Globalization;

namespace TidyPC.Core.Drivers
{
    public enum DriverSource { HP, NVIDIA, ASUS }

    /// <summary>One driver, BIOS or firmware update found online.</summary>
    public sealed class DriverUpdate
    {
        public DriverSource Source { get; set; }
        public string Name { get; set; }
        /// <summary>"BIOS", "Driver" or "Firmware".</summary>
        public string Kind { get; set; }
        public string InstalledVersion { get; set; }
        public string AvailableVersion { get; set; }
        /// <summary>HP SoftPaq number without the "sp" prefix, e.g. "152345".</summary>
        public string SoftPaqId { get; set; }
        /// <summary>Direct download of the official installer (NVIDIA).</summary>
        public string DownloadUrl { get; set; }
        /// <summary>Page with details or a manual download.</summary>
        public string InfoUrl { get; set; }
        /// <summary>True when TidyPC can install it (HP through HP Image Assistant, NVIDIA through NVIDIA's installer).</summary>
        public bool CanInstall { get; set; }

        public bool IsBios
        {
            get { return string.Equals(Kind, "BIOS", StringComparison.OrdinalIgnoreCase); }
        }
    }

    /// <summary>What a driver and BIOS check found.</summary>
    public sealed class DriverCheckResult
    {
        public List<DriverUpdate> Updates { get; private set; }
        /// <summary>Plain-language lines shown under the list (e.g. "Your BIOS is from 2023 ...").</summary>
        public List<string> Notes { get; private set; }

        public DriverCheckResult()
        {
            Updates = new List<DriverUpdate>();
            Notes = new List<string>();
        }
    }

    public static class VersionText
    {
        /// <summary>
        /// True when <paramref name="available"/> is a higher version than <paramref name="installed"/>,
        /// comparing the numbers part by part ("572.16" &gt; "566.36", "1.10" &gt; "1.9").
        /// Unknown or unreadable versions are never "newer", so nothing is offered by mistake.
        /// </summary>
        public static bool IsNewer(string available, string installed)
        {
            List<long> a = Numbers(available);
            List<long> b = Numbers(installed);
            if (a.Count == 0 || b.Count == 0) return false;
            int n = Math.Max(a.Count, b.Count);
            for (int i = 0; i < n; i++)
            {
                long x = i < a.Count ? a[i] : 0;
                long y = i < b.Count ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        private static List<long> Numbers(string version)
        {
            var parts = new List<long>();
            if (string.IsNullOrWhiteSpace(version)) return parts;
            var current = "";
            foreach (char c in version)
            {
                if (char.IsDigit(c)) { current += c; continue; }
                if (current.Length > 0) { parts.Add(Parse(current)); current = ""; }
                if (c != '.' && parts.Count > 0) break; // stop at the first non-version text, e.g. "1.2 (beta)"
            }
            if (current.Length > 0) parts.Add(Parse(current));
            return parts;
        }

        private static long Parse(string digits)
        {
            long v;
            return long.TryParse(digits.Length > 15 ? digits.Substring(0, 15) : digits, NumberStyles.None,
                CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        /// <summary>"from March 2024 (2 years ago)" style text.</summary>
        public static string Age(DateTime? date, DateTime now)
        {
            if (!date.HasValue) return "";
            int months = (now.Year - date.Value.Year) * 12 + now.Month - date.Value.Month;
            string when = date.Value.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            if (months < 1) return "from " + when;
            if (months < 24) return "from " + when + " (" + months + (months == 1 ? " month ago)" : " months ago)");
            return "from " + when + " (" + (months / 12) + " years ago)";
        }

        public static int MonthsOld(DateTime? date, DateTime now)
        {
            if (!date.HasValue) return 0;
            return Math.Max(0, (now.Year - date.Value.Year) * 12 + now.Month - date.Value.Month);
        }
    }
}
