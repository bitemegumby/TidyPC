using System;
using System.Drawing;

namespace TidyPC.UI
{
    /// <summary>Scales fixed pixel sizes so the window looks right on high-resolution screens.</summary>
    internal static class Dpi
    {
        private static readonly float Factor = ReadFactor();

        public static int S(int pixelsAt100Percent)
        {
            return (int)Math.Round(pixelsAt100Percent * Factor);
        }

        private static float ReadFactor()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
            }
            catch (Exception)
            {
                return 1f;
            }
        }
    }
}
