using System;
using System.Collections.Generic;
using System.Linq;

// Shared by the Windows app and the Mac/Ubuntu app. Keep this C# 7.3 compatible.
namespace TidyPC.Core
{
    /// <summary>One waiting system update.</summary>
    public sealed class UpdateItem
    {
        public string Title { get; set; }
        public bool IsSecurity { get; set; }
        /// <summary>True only when the system says the update definitely needs a restart.</summary>
        public bool NeedsRestart { get; set; }
        /// <summary>
        /// Windows only: an optional update (mostly hardware drivers). Windows doesn't install these by itself and lists them
        /// under Advanced options → Optional updates, not on the main Windows Update page.
        /// </summary>
        public bool IsOptional { get; set; }
        public bool IsDriver { get; set; }
        /// <summary>How many identical entries were merged into this one (Windows lists a driver once per matching device).</summary>
        public int Count { get; set; }

        public UpdateItem()
        {
            Count = 1;
        }
    }

    /// <summary>What a check for system updates found.</summary>
    public sealed class UpdateCheckResult
    {
        public bool Succeeded { get; set; }
        public string Error { get; set; }
        public bool RestartPending { get; set; }
        public List<UpdateItem> Updates { get; private set; }

        public UpdateCheckResult()
        {
            Updates = new List<UpdateItem>();
        }

        public int RegularCount
        {
            get { return Updates.Where(u => !u.IsOptional).Sum(u => u.Count); }
        }

        public int OptionalCount
        {
            get { return Updates.Where(u => u.IsOptional).Sum(u => u.Count); }
        }
    }

    public static class UpdateSummary
    {
        /// <summary>
        /// Merges entries with the same title (Windows lists one driver once per matching device), keeping regular
        /// updates before optional ones.
        /// </summary>
        public static List<UpdateItem> Consolidate(IEnumerable<UpdateItem> updates)
        {
            var merged = new List<UpdateItem>();
            var byKey = new Dictionary<string, UpdateItem>(StringComparer.OrdinalIgnoreCase);
            foreach (UpdateItem u in updates)
            {
                string key = (u.IsOptional ? "o|" : "r|") + (u.Title ?? "").Trim();
                UpdateItem existing;
                if (byKey.TryGetValue(key, out existing))
                {
                    existing.Count += Math.Max(1, u.Count);
                    existing.IsSecurity |= u.IsSecurity;
                    existing.NeedsRestart |= u.NeedsRestart;
                    continue;
                }
                var copy = new UpdateItem
                {
                    Title = u.Title,
                    IsSecurity = u.IsSecurity,
                    NeedsRestart = u.NeedsRestart,
                    IsOptional = u.IsOptional,
                    IsDriver = u.IsDriver,
                    Count = Math.Max(1, u.Count),
                };
                byKey.Add(key, copy);
                merged.Add(copy);
            }
            return merged.OrderBy(u => u.IsOptional ? 1 : 0).ToList();
        }

        /// <summary>One friendly sentence, e.g. "3 updates available, including 1 security update."</summary>
        public static string Headline(UpdateCheckResult r, string systemName)
        {
            if (r == null || !r.Succeeded)
            {
                string why = r == null || string.IsNullOrWhiteSpace(r.Error) ? "" : " (" + r.Error.Trim() + ")";
                return "Couldn't check for updates" + why + ". Try again, or open the updater yourself.";
            }

            int total = r.Updates.Where(u => !u.IsOptional).Count();
            int security = r.Updates.Count(u => !u.IsOptional && u.IsSecurity);
            int optional = r.Updates.Where(u => u.IsOptional).Count();

            string text;
            if (total == 0)
            {
                text = r.RestartPending
                    ? systemName + " is up to date, but a restart is needed to finish installing updates."
                    : "✔ " + systemName + " is up to date.";
            }
            else
            {
                text = total == 1 ? "★ 1 update available" : "★ " + total + " updates available";
                if (security > 0)
                {
                    if (total == 1) text += " (a security update)";
                    else text += ", including " + (security == 1 ? "1 security update" : security + " security updates");
                }
                text += ". Click Open updater to install.";
                if (r.RestartPending) text += " A restart is also needed to finish earlier updates.";
            }

            if (optional > 0)
                text += " " + (optional == 1 ? "1 optional driver update is" : optional + " optional driver updates are") +
                        " also available. Only install those if a device isn't working right.";
            return text;
        }
    }
}
