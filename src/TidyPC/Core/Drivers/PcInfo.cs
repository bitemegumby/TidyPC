using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace TidyPC.Core.Drivers
{
    public sealed class GpuInfo
    {
        public string Name { get; set; }
        /// <summary>Windows' driver version, e.g. "32.0.15.6636".</summary>
        public string WindowsDriverVersion { get; set; }
        public DateTime? DriverDate { get; set; }

        public bool IsNvidia
        {
            get { return Name != null && Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        /// <summary>The version NVIDIA uses, e.g. "566.36". Empty for other makers.</summary>
        public string NvidiaVersion
        {
            get { return IsNvidia ? PcInfo.NvidiaVersionFromWindows(WindowsDriverVersion) : ""; }
        }
    }

    /// <summary>Brand, model, BIOS and graphics card of this PC, read from Windows (WMI).</summary>
    public sealed class PcInfo
    {
        public string Manufacturer { get; set; }
        public string Model { get; set; }
        public string SerialNumber { get; set; }
        public string BoardMaker { get; set; }
        /// <summary>Motherboard name; on HP business PCs this is the 4-character platform ID (e.g. "8B3F").</summary>
        public string BoardProduct { get; set; }
        public string BiosVersion { get; set; }
        public DateTime? BiosDate { get; set; }
        public bool IsNotebook { get; set; }
        public List<GpuInfo> Gpus { get; private set; }

        public PcInfo()
        {
            Gpus = new List<GpuInfo>();
        }

        public bool IsHp
        {
            get { return IsHpName(Manufacturer); }
        }

        /// <summary>A custom build with an ASUS motherboard (not an ASUS laptop or prebuilt PC).</summary>
        public bool IsAsusBoard
        {
            get { return !IsHp && BoardMaker != null && BoardMaker.IndexOf("ASUS", StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        public GpuInfo Nvidia
        {
            get { return Gpus.FirstOrDefault(g => g.IsNvidia); }
        }

        public static bool IsHpName(string manufacturer)
        {
            if (string.IsNullOrWhiteSpace(manufacturer)) return false;
            string m = manufacturer.Trim();
            return string.Equals(m, "HP", StringComparison.OrdinalIgnoreCase)
                   || m.StartsWith("HP ", StringComparison.OrdinalIgnoreCase)
                   || m.StartsWith("HP,", StringComparison.OrdinalIgnoreCase)
                   || m.IndexOf("Hewlett-Packard", StringComparison.OrdinalIgnoreCase) >= 0
                   || m.IndexOf("Hewlett Packard", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Windows writes NVIDIA driver 566.36 as "32.0.15.6636": the last five digits are NVIDIA's version.
        /// </summary>
        public static string NvidiaVersionFromWindows(string windowsVersion)
        {
            if (string.IsNullOrWhiteSpace(windowsVersion)) return "";
            string digits = new string(windowsVersion.Where(char.IsDigit).ToArray());
            if (digits.Length < 5) return "";
            string last5 = digits.Substring(digits.Length - 5);
            return last5.Substring(0, 3).TrimStart('0').PadLeft(1, '0') + "." + last5.Substring(3);
        }

        /// <summary>One line to show people, e.g. "HP ZBook Fury 16 G10 · BIOS V70 Ver. 01.05.02 from June 2025".</summary>
        public string Summary(DateTime now)
        {
            string machine;
            if (IsHp)
            {
                machine = Clean(Model);
                if (machine.IndexOf("HP", StringComparison.OrdinalIgnoreCase) < 0) machine = ("HP " + machine).Trim();
            }
            else if (!LooksLikePlaceholder(Model))
            {
                machine = LooksLikePlaceholder(Manufacturer) || Clean(Model).StartsWith(Clean(Manufacturer), StringComparison.OrdinalIgnoreCase)
                    ? Clean(Model)
                    : Clean(Manufacturer) + " " + Clean(Model);
            }
            else if (!LooksLikePlaceholder(BoardProduct))
            {
                machine = (ShortMaker(BoardMaker) + " " + Clean(BoardProduct)).Trim() + " motherboard";
            }
            else
            {
                machine = "This PC";
            }

            string bios = "BIOS " + Clean(BiosVersion);
            string age = VersionText.Age(BiosDate, now);
            return machine.Trim() + "  ·  " + bios + (age.Length > 0 ? " " + age : "");
        }

        /// <summary>Custom-build PCs often report "System Product Name" or "To Be Filled By O.E.M." as the model.</summary>
        public static bool LooksLikePlaceholder(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return true;
            string v = value.Trim();
            return Regex.IsMatch(v, "^(System Product Name|System manufacturer|To Be Filled By O\\.E\\.M\\.|Default string|Not Applicable|None)$",
                RegexOptions.IgnoreCase);
        }

        /// <summary>"ASUSTeK COMPUTER INC." → "ASUS", "Micro-Star International Co., Ltd." → "MSI".</summary>
        public static string ShortMaker(string maker)
        {
            string m = Clean(maker);
            if (m.IndexOf("ASUS", StringComparison.OrdinalIgnoreCase) >= 0) return "ASUS";
            if (m.IndexOf("Micro-Star", StringComparison.OrdinalIgnoreCase) >= 0) return "MSI";
            if (m.IndexOf("Gigabyte", StringComparison.OrdinalIgnoreCase) >= 0) return "Gigabyte";
            if (m.IndexOf("ASRock", StringComparison.OrdinalIgnoreCase) >= 0) return "ASRock";
            return m;
        }

        private static string Clean(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "" : Regex.Replace(value.Trim(), "\\s+", " ");
        }

        // ---------------------------------------------------------------- reading from Windows

        private static readonly int[] NotebookChassisTypes = { 8, 9, 10, 11, 12, 14, 18, 21, 31, 32 };

        public static PcInfo Read()
        {
            var info = new PcInfo();
            ForEach("SELECT Manufacturer, Model FROM Win32_ComputerSystem", o =>
            {
                info.Manufacturer = Str(o, "Manufacturer");
                info.Model = Str(o, "Model");
            });
            ForEach("SELECT Manufacturer, Product FROM Win32_BaseBoard", o =>
            {
                info.BoardMaker = Str(o, "Manufacturer");
                info.BoardProduct = Str(o, "Product");
            });
            ForEach("SELECT SMBIOSBIOSVersion, ReleaseDate, SerialNumber FROM Win32_BIOS", o =>
            {
                info.BiosVersion = Str(o, "SMBIOSBIOSVersion");
                info.BiosDate = WmiDate(Str(o, "ReleaseDate"));
                info.SerialNumber = Str(o, "SerialNumber");
            });
            ForEach("SELECT ChassisTypes FROM Win32_SystemEnclosure", o =>
            {
                var types = o["ChassisTypes"] as ushort[];
                if (types != null && types.Any(t => NotebookChassisTypes.Contains(t))) info.IsNotebook = true;
            });
            ForEach("SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController", o =>
            {
                info.Gpus.Add(new GpuInfo
                {
                    Name = Str(o, "Name"),
                    WindowsDriverVersion = Str(o, "DriverVersion"),
                    DriverDate = WmiDate(Str(o, "DriverDate")),
                });
            });
            return info;
        }

        private static void ForEach(string query, Action<ManagementBaseObject> read)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementBaseObject o in results)
                    {
                        using (o)
                        {
                            try { read(o); }
                            catch (Exception) { /* one odd field shouldn't hide the rest */ }
                        }
                    }
                }
            }
            catch (Exception)
            {
                // WMI unavailable: leave these fields empty.
            }
        }

        private static string Str(ManagementBaseObject o, string property)
        {
            object v = o[property];
            return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
        }

        /// <summary>WMI dates look like "20240315000000.000000+000".</summary>
        public static DateTime? WmiDate(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < 8) return null;
            DateTime d;
            if (DateTime.TryParseExact(value.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                return d;
            return null;
        }
    }
}
