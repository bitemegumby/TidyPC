using System;
using System.Linq;
using System.Reflection;

// Shared by the Windows app and the Mac/Ubuntu app. Keep this C# 7.3 compatible.
namespace TidyPC.Core
{
    /// <summary>The "Version 1.0.2 · build 4bd5f9e · built 2026-12-08" line shown at the bottom of the window.</summary>
    public static class BuildInfo
    {
        public static string Describe(Assembly assembly)
        {
            var info = assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false)
                .OfType<AssemblyInformationalVersionAttribute>().FirstOrDefault();
            var date = assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false)
                .OfType<AssemblyMetadataAttribute>().FirstOrDefault(m => m.Key == "BuildDate");
            Version v = assembly.GetName().Version;
            return Format(info != null ? info.InformationalVersion : (v == null ? "" : v.ToString(3)),
                          date != null ? date.Value : null);
        }

        /// <summary>"1.0.2+4bd5f9e1c2..." and "2026-12-08" → "Version 1.0.2 · build 4bd5f9e · built 2026-12-08".</summary>
        public static string Format(string informationalVersion, string buildDate)
        {
            string version = informationalVersion ?? "";
            string build = null;
            int plus = version.IndexOf('+');
            if (plus >= 0)
            {
                build = version.Substring(plus + 1).Trim();
                version = version.Substring(0, plus);
                if (build.Length > 7) build = build.Substring(0, 7);
            }

            string text = "Version " + (version.Trim().Length == 0 ? "unknown" : version.Trim());
            if (!string.IsNullOrEmpty(build)) text += " · build " + build;
            if (!string.IsNullOrWhiteSpace(buildDate)) text += " · built " + buildDate.Trim();
            return text;
        }
    }
}
