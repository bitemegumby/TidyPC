using System;
using System.Collections.Generic;
using System.Linq;

namespace TidyPC.Core
{
    /// <summary>One running process, captured at a moment in time.</summary>
    public sealed class ProcessSnapshot
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public long MemoryBytes { get; set; }
        public bool HasWindow { get; set; }
        public string Description { get; set; }
        public int SessionId { get; set; }
    }

    /// <summary>All processes of one app added together, e.g. every "chrome" process.</summary>
    public sealed class AppGroup
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public long MemoryBytes { get; set; }
        public bool HasWindow { get; set; }
        public bool IsProtected { get; set; }
        public List<int> ProcessIds { get; set; }

        public int ProcessCount
        {
            get { return ProcessIds.Count; }
        }

        /// <summary>The name to show people: the app's description when it has one.</summary>
        public string DisplayName
        {
            get { return string.IsNullOrWhiteSpace(Description) ? Name : Description; }
        }

        public AppGroup()
        {
            ProcessIds = new List<int>();
        }
    }

    public static class AppGrouper
    {
        /// <summary>
        /// Groups the signed-in user's processes by name, biggest memory user first.
        /// Processes from other sessions (Windows services) are left out.
        /// </summary>
        public static List<AppGroup> Group(IEnumerable<ProcessSnapshot> snapshots, int sessionId, int ownProcessId)
        {
            var groups = new Dictionary<string, AppGroup>(StringComparer.OrdinalIgnoreCase);

            foreach (ProcessSnapshot s in snapshots)
            {
                if (s == null || s.SessionId != sessionId || string.IsNullOrWhiteSpace(s.Name)) continue;

                AppGroup g;
                if (!groups.TryGetValue(s.Name, out g))
                {
                    g = new AppGroup { Name = s.Name, IsProtected = ProtectedProcesses.IsProtected(s.Name) };
                    groups.Add(s.Name, g);
                }

                g.ProcessIds.Add(s.Id);
                g.MemoryBytes += Math.Max(0, s.MemoryBytes);
                g.HasWindow |= s.HasWindow;
                if (s.Id == ownProcessId) g.IsProtected = true;
                if (string.IsNullOrWhiteSpace(g.Description) && !string.IsNullOrWhiteSpace(s.Description))
                    g.Description = s.Description.Trim();
            }

            return groups.Values
                .OrderByDescending(g => g.MemoryBytes)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
