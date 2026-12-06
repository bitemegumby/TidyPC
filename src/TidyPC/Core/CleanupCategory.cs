using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace TidyPC.Core
{
    public sealed class ScanResult
    {
        public long Bytes { get; set; }
        /// <summary>Optional heads-up shown next to the size, e.g. "Close Chrome to clean this".</summary>
        public string Note { get; set; }
        /// <summary>True when cleaning would be skipped right now (for example, the browser is open).</summary>
        public bool Blocked { get; set; }
    }

    /// <summary>One line in the Clean tab, like "Windows temp files".</summary>
    public abstract class CleanupCategory
    {
        public string Id { get; protected set; }
        public string Name { get; protected set; }
        public string Description { get; protected set; }
        public bool CheckedByDefault { get; protected set; }

        public abstract ScanResult Scan();
        public abstract CleanResult Clean();
    }

    /// <summary>A category made of one or more folders full of throwaway files.</summary>
    public sealed class FolderCategory : CleanupCategory
    {
        private readonly KnownPaths _known;

        public IList<FolderTarget> Targets { get; private set; }
        public TimeSpan MinAge { get; private set; }
        /// <summary>Process names (without .exe) that must be closed first, e.g. "chrome".</summary>
        public IList<string> BlockingProcesses { get; private set; }
        /// <summary>Friendly name of the blocking app, e.g. "Chrome".</summary>
        public string BlockingAppName { get; private set; }
        /// <summary>Windows services to pause while cleaning, e.g. "wuauserv".</summary>
        public IList<string> ServicesToPause { get; private set; }

        public FolderCategory(
            KnownPaths known, string id, string name, string description, bool checkedByDefault,
            IEnumerable<FolderTarget> targets, TimeSpan minAge,
            IEnumerable<string> blockingProcesses = null, string blockingAppName = null,
            IEnumerable<string> servicesToPause = null)
        {
            _known = known;
            Id = id;
            Name = name;
            Description = description;
            CheckedByDefault = checkedByDefault;
            Targets = targets.ToList();
            MinAge = minAge;
            BlockingProcesses = (blockingProcesses ?? Enumerable.Empty<string>()).ToList();
            BlockingAppName = blockingAppName;
            ServicesToPause = (servicesToPause ?? Enumerable.Empty<string>()).ToList();
        }

        public override ScanResult Scan()
        {
            long total = 0;
            foreach (FolderTarget t in Targets) total += FileCleaner.Measure(t, MinAge);
            bool blocked = IsBlocked();
            return new ScanResult
            {
                Bytes = total,
                Blocked = blocked,
                Note = blocked ? "Close " + BlockingAppName + " to clean this" : null,
            };
        }

        public override CleanResult Clean()
        {
            var result = new CleanResult();
            if (IsBlocked())
            {
                result.Notes.Add("Skipped: " + BlockingAppName + " is open. Close it and try again.");
                return result;
            }

            // Don't disturb Windows services when there's nothing to remove.
            if (ServicesToPause.Count > 0 && Scan().Bytes == 0) return result;

            using (ServicePause.Pause(ServicesToPause, result.Notes))
            {
                foreach (FolderTarget t in Targets)
                {
                    if (!PathGuard.IsSafeToClean(t.Path, _known)) continue;
                    result.Add(FileCleaner.Clean(t, MinAge, _known));
                }
            }
            return result;
        }

        private bool IsBlocked()
        {
            foreach (string name in BlockingProcesses)
            {
                Process[] running = Process.GetProcessesByName(name);
                bool any = running.Length > 0;
                foreach (Process p in running) p.Dispose();
                if (any) return true;
            }
            return false;
        }
    }

    /// <summary>The Recycle Bin on all drives.</summary>
    public sealed class RecycleBinCategory : CleanupCategory
    {
        public RecycleBinCategory()
        {
            Id = "recycle-bin";
            Name = "Recycle Bin";
            Description = "Files you deleted earlier. Emptying it removes them for good.";
            CheckedByDefault = false;
        }

        public override ScanResult Scan()
        {
            long size;
            long count;
            if (!RecycleBinNative.Query(out size, out count))
                return new ScanResult { Bytes = 0, Note = "Couldn't read the Recycle Bin size" };
            return new ScanResult
            {
                Bytes = size,
                Note = count == 1 ? "1 item" : count + " items",
            };
        }

        public override CleanResult Clean()
        {
            var result = new CleanResult();
            long size;
            long count;
            if (!RecycleBinNative.Query(out size, out count)) { size = 0; count = 0; }
            if (count == 0) return result;

            if (RecycleBinNative.Empty())
            {
                result.BytesFreed = size;
                result.FilesDeleted = (int)Math.Min(count, int.MaxValue);
            }
            else
            {
                result.Notes.Add("Windows couldn't empty the Recycle Bin.");
            }
            return result;
        }
    }

    internal static class RecycleBinNative
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct SHQUERYRBINFO32
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SHQUERYRBINFO64
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        private static extern int Query32(string rootPath, ref SHQUERYRBINFO32 info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        private static extern int Query64(string rootPath, ref SHQUERYRBINFO64 info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string rootPath, uint flags);

        private const uint SHERB_NOCONFIRMATION = 0x1;
        private const uint SHERB_NOPROGRESSUI = 0x2;
        private const uint SHERB_NOSOUND = 0x4;

        public static bool Query(out long size, out long count)
        {
            size = 0;
            count = 0;
            try
            {
                int hr;
                if (IntPtr.Size == 8)
                {
                    var info = new SHQUERYRBINFO64 { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO64)) };
                    hr = Query64(null, ref info);
                    size = info.i64Size;
                    count = info.i64NumItems;
                }
                else
                {
                    var info = new SHQUERYRBINFO32 { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO32)) };
                    hr = Query32(null, ref info);
                    size = info.i64Size;
                    count = info.i64NumItems;
                }
                return hr == 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool Empty()
        {
            try
            {
                int hr = SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
                // E_UNEXPECTED is returned when the bin was already empty.
                return hr == 0 || hr == unchecked((int)0x8000FFFF);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
