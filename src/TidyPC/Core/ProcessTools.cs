using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace TidyPC.Core
{
    /// <summary>Reads the list of running processes without crashing on ones that vanish or deny access.</summary>
    public static class ProcessProvider
    {
        public static List<ProcessSnapshot> Snapshot()
        {
            var list = new List<ProcessSnapshot>();
            var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    var s = new ProcessSnapshot
                    {
                        Id = p.Id,
                        Name = p.ProcessName,
                        SessionId = p.SessionId,
                        MemoryBytes = p.WorkingSet64,
                    };
                    try { s.HasWindow = p.MainWindowHandle != IntPtr.Zero; }
                    catch (Exception) { s.HasWindow = false; }
                    s.Description = DescribeExecutable(ImagePath(p.Id), descriptions);
                    list.Add(s);
                }
                catch (Exception)
                {
                    // Exited while we looked, or belongs to the system: skip it.
                }
                finally
                {
                    p.Dispose();
                }
            }
            return list;
        }

        public static int CurrentSessionId()
        {
            using (Process me = Process.GetCurrentProcess()) return me.SessionId;
        }

        public static int CurrentProcessId()
        {
            using (Process me = Process.GetCurrentProcess()) return me.Id;
        }

        private static string DescribeExecutable(string path, Dictionary<string, string> cache)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string text;
            if (cache.TryGetValue(path, out text)) return text;
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                text = !string.IsNullOrWhiteSpace(info.FileDescription) ? info.FileDescription : info.ProductName;
            }
            catch (Exception)
            {
                text = null;
            }
            cache[path] = text;
            return text;
        }

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exeName, ref int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>Full path of a process's exe, or null if Windows won't say.</summary>
        public static string ImagePath(int processId)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally
            {
                CloseHandle(h);
            }
        }
    }

    /// <summary>Closes apps: politely first, by force only when the user says so.</summary>
    public static class AppCloser
    {
        /// <summary>Asks each process with a window to close, like clicking its X. Returns how many were asked.</summary>
        public static int RequestClose(IEnumerable<int> processIds)
        {
            int asked = 0;
            foreach (int id in processIds)
            {
                try
                {
                    using (Process p = Process.GetProcessById(id))
                    {
                        if (ProtectedProcesses.IsProtected(p.ProcessName)) continue;
                        if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow()) asked++;
                    }
                }
                catch (Exception)
                {
                    // Already gone.
                }
            }
            return asked;
        }

        /// <summary>The ids from the list that are still running.</summary>
        public static List<int> StillRunning(IEnumerable<int> processIds)
        {
            var running = new List<int>();
            foreach (int id in processIds)
            {
                try
                {
                    using (Process p = Process.GetProcessById(id))
                    {
                        if (!p.HasExited) running.Add(id);
                    }
                }
                catch (Exception)
                {
                    // ArgumentException means it has exited.
                }
            }
            return running;
        }

        /// <summary>Ends processes immediately. Unsaved work in them is lost. Returns how many ended.</summary>
        public static int ForceClose(IEnumerable<int> processIds)
        {
            int ended = 0;
            foreach (int id in processIds)
            {
                try
                {
                    using (Process p = Process.GetProcessById(id))
                    {
                        if (ProtectedProcesses.IsProtected(p.ProcessName)) continue;
                        p.Kill();
                        ended++;
                    }
                }
                catch (Exception)
                {
                    // Gone already, or Windows refused.
                }
            }
            return ended;
        }
    }

    /// <summary>How much memory the PC has and how much is in use.</summary>
    public static class SystemMemory
    {
        [StructLayout(LayoutKind.Sequential)]
        private sealed class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX buffer);

        public static bool TryGet(out long totalBytes, out long usedBytes)
        {
            totalBytes = 0;
            usedBytes = 0;
            var status = new MEMORYSTATUSEX();
            if (!GlobalMemoryStatusEx(status)) return false;
            totalBytes = (long)status.ullTotalPhys;
            usedBytes = (long)(status.ullTotalPhys - status.ullAvailPhys);
            return true;
        }
    }
}
