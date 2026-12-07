using System;
using System.Collections.Generic;
using System.Linq;

namespace TidyPC.Core.Drivers
{
    /// <summary>Decides which manufacturer checks apply to this PC and runs them.</summary>
    public static class DriverChecker
    {
        public const string AsusSupportPage = "https://www.asus.com/support/download-center/";
        public const int OldBiosMonths = 12;
        public const int OldGpuDriverMonths = 6;

        public static DriverCheckResult Check(PcInfo pc, IProgress<string> progress)
        {
            return Check(pc, progress, () => Hpia.Analyze(progress), NvidiaDrivers.Check, DateTime.Now);
        }

        /// <summary>The same check with HPIA and the NVIDIA lookup passed in, so the decisions can be tested.</summary>
        public static DriverCheckResult Check(PcInfo pc, IProgress<string> progress, Func<Hpia.AnalyzeResult> runHpia,
            Func<GpuInfo, bool, List<string>, DriverUpdate> checkNvidia, DateTime now)
        {
            var result = new DriverCheckResult();
            bool hpCovered = false;

            if (pc.IsHp)
            {
                Hpia.AnalyzeResult hp = null;
                try
                {
                    hp = runHpia();
                }
                catch (Exception ex)
                {
                    result.Notes.Add("Couldn't run HP Image Assistant: " + ex.Message + " Use HP's support page instead.");
                }

                if (hp != null)
                {
                    result.Updates.AddRange(hp.Updates ?? new List<DriverUpdate>());
                    if (hp.Message != null)
                        result.Notes.Add(hp.Message.IndexOf("support page", StringComparison.OrdinalIgnoreCase) >= 0
                            ? hp.Message
                            : hp.Message + " Use HP's support page to check manually.");
                    else if (result.Updates.Count == 0)
                        result.Notes.Add("\u2714 HP's drivers, BIOS and firmware are up to date.");
                    // When HPIA worked, HP's list already includes the right (HP-tested) NVIDIA driver.
                    hpCovered = hp.Message == null;
                }
            }

            if (pc.IsAsusBoard)
                AddAsusNotes(pc, now, result);

            GpuInfo nvidia = pc.Nvidia;
            if (nvidia != null && !hpCovered)
            {
                if (progress != null) progress.Report("Checking NVIDIA for a newer graphics driver...");
                DriverUpdate update = checkNvidia(nvidia, pc.IsNotebook, result.Notes);
                if (update != null) result.Updates.Add(update);
                else if (VersionText.MonthsOld(nvidia.DriverDate, now) >= OldGpuDriverMonths &&
                         !result.Notes.Any(n => n.StartsWith("\u2714 NVIDIA", StringComparison.Ordinal)))
                    result.Notes.Add("\u2605 Your NVIDIA driver is " + VersionText.Age(nvidia.DriverDate, now) + ". It's worth updating.");
            }

            if (!pc.IsHp && !pc.IsAsusBoard && nvidia == null)
                result.Notes.Add("TidyPC checks drivers and BIOS for HP PCs, ASUS motherboards and NVIDIA graphics cards. " +
                                 "For this PC, Windows Update (Updates tab) delivers driver updates.");
            return result;
        }

        public static void AddAsusNotes(PcInfo pc, DateTime now, DriverCheckResult result)
        {
            string board = (pc.BoardProduct ?? "").Trim();
            if (VersionText.MonthsOld(pc.BiosDate, now) >= OldBiosMonths)
                result.Notes.Add("★ Your ASUS motherboard BIOS (version " + pc.BiosVersion + ") is " + VersionText.Age(pc.BiosDate, now) +
                                 ". It's worth checking for an update.");
            result.Notes.Add("ASUS doesn't publish BIOS updates in a way TidyPC can check. Click Open support page, search for \"" + board +
                             "\", and compare the newest BIOS with yours (" + pc.BiosVersion + "). ASUS BIOS updates are installed " +
                             "from the BIOS screen with EZ Flash, not from Windows.");
        }

        /// <summary>The right manufacturer page for this PC, for manual downloads.</summary>
        public static string SupportPage(PcInfo pc)
        {
            if (pc.IsHp) return Hpia.SupportPage;
            if (pc.IsAsusBoard) return AsusSupportPage;
            if (pc.Nvidia != null) return NvidiaDrivers.DriversPage;
            return null;
        }
    }
}
