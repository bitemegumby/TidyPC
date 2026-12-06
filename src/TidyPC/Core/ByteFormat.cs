using System.Globalization;

namespace TidyPC.Core
{
    /// <summary>Turns a byte count into friendly text like "1.5 GB".</summary>
    public static class ByteFormat
    {
        private static readonly string[] Units = { "bytes", "KB", "MB", "GB", "TB" };

        public static string Format(long bytes)
        {
            return Format(bytes, CultureInfo.CurrentCulture);
        }

        public static string Format(long bytes, CultureInfo culture)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024) return bytes.ToString(culture) + " bytes";

            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < Units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            string number = value.ToString(value >= 100 ? "0" : "0.#", culture);
            return number + " " + Units[unit];
        }
    }
}
