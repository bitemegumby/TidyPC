using System.Collections.Generic;

// Shared by the Windows app and the Mac/Ubuntu app. Keep this C# 7.3 compatible.
namespace TidyPC.Core
{
    /// <summary>One waiting system update.</summary>
    public sealed class UpdateItem
    {
        public string Title { get; set; }
        public bool IsSecurity { get; set; }
        public bool NeedsRestart { get; set; }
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
    }

    public static class UpdateSummary
    {
        /// <summary>One friendly sentence, e.g. "3 updates available, including 1 security update."</summary>
        public static string Headline(UpdateCheckResult r, string systemName)
        {
            if (r == null || !r.Succeeded)
            {
                string why = r == null || string.IsNullOrWhiteSpace(r.Error) ? "" : " (" + r.Error.Trim() + ")";
                return "Couldn't check for updates" + why + ". Try again, or open the updater yourself.";
            }

            int total = r.Updates.Count;
            int security = 0;
            foreach (UpdateItem u in r.Updates) if (u.IsSecurity) security++;

            if (total == 0)
            {
                return r.RestartPending
                    ? systemName + " is up to date, but a restart is needed to finish installing updates."
                    : "✔ " + systemName + " is up to date.";
            }

            string text = total == 1 ? "★ 1 update available" : "★ " + total + " updates available";
            if (security > 0)
            {
                if (total == 1) text += " (a security update)";
                else text += ", including " + (security == 1 ? "1 security update" : security + " security updates");
            }
            text += ". Click Open updater to install.";
            if (r.RestartPending) text += " A restart is also needed to finish earlier updates.";
            return text;
        }
    }
}
