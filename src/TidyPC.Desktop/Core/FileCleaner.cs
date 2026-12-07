using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TidyPC.Desktop.Core
{
    /// <summary>Last line of defence: refuses to clean any folder that could hold important things.</summary>
    public static class SafePath
    {
        public static bool IsSafeToClean(string path, UnixPaths known)
        {
            if (string.IsNullOrWhiteSpace(path) || known == null || !path.StartsWith("/", StringComparison.Ordinal))
                return false;

            string full;
            try { full = Normalize(path); }
            catch (Exception) { return false; }
            if (full == "/") return false;

            foreach (string big in known.BigFolders.Concat(known.PersonalFolders))
                if (IsSameOrInside(big, full, known.CaseSensitive)) return false; // it IS one, or contains one

            foreach (string personal in known.PersonalFolders)
                if (IsSameOrInside(full, personal, known.CaseSensitive)) return false;

            return true;
        }

        /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or somewhere inside it.</summary>
        public static bool IsSameOrInside(string path, string folder, bool caseSensitive)
        {
            var cmp = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            string p = Normalize(path);
            string f = Normalize(folder);
            if (string.Equals(p, f, cmp)) return true;
            string prefix = f.EndsWith("/", StringComparison.Ordinal) ? f : f + "/";
            return p.StartsWith(prefix, cmp);
        }

        public static string Normalize(string path)
        {
            string full = Path.GetFullPath(path);
            return full.Length > 1 ? full.TrimEnd('/') : full;
        }
    }

    /// <summary>A folder to clean and which files in it count.</summary>
    public sealed class FolderTarget
    {
        public string Path { get; }
        public string Pattern { get; }
        public bool Recursive { get; }
        /// <summary>Names of sub-folders to leave alone, e.g. "thumbnails" inside ~/.cache.</summary>
        public IReadOnlyCollection<string> ExcludeDirs { get; }

        public FolderTarget(string path, string pattern = "*", bool recursive = true, IEnumerable<string> excludeDirs = null)
        {
            Path = path;
            Pattern = pattern;
            Recursive = recursive;
            ExcludeDirs = (excludeDirs ?? Array.Empty<string>()).ToList();
        }

        public override string ToString() => Path;
    }

    public sealed class CleanResult
    {
        public long BytesFreed { get; set; }
        public int FilesDeleted { get; set; }
        public int FilesSkipped { get; set; }
        public List<string> Notes { get; } = new();

        public void Add(CleanResult other)
        {
            if (other == null) return;
            BytesFreed += other.BytesFreed;
            FilesDeleted += other.FilesDeleted;
            FilesSkipped += other.FilesSkipped;
            Notes.AddRange(other.Notes);
        }
    }

    /// <summary>Measures and deletes files inside a folder without ever following links out of it.</summary>
    public static class FileCleaner
    {
        public static long Measure(FolderTarget target, TimeSpan minAge)
        {
            long total = 0;
            foreach (FileInfo f in EligibleFiles(target, DateTime.UtcNow - minAge, null))
            {
                try { total += f.Length; }
                catch (Exception) { /* vanished */ }
            }
            return total;
        }

        /// <summary>True if the folder exists but this app isn't allowed to look inside (e.g. Mac's Trash without Full Disk Access).</summary>
        public static bool IsBlockedByPermissions(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return false;
                using var e = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
                e.MoveNext();
                return false;
            }
            catch (UnauthorizedAccessException) { return true; }
            catch (IOException) { return true; }
        }

        public static CleanResult Clean(FolderTarget target, TimeSpan minAge, UnixPaths known)
        {
            if (!SafePath.IsSafeToClean(target.Path, known))
                throw new InvalidOperationException("Refusing to clean a protected folder: " + target.Path);

            var result = new CleanResult();
            var folders = new List<DirectoryInfo>();

            foreach (FileInfo f in EligibleFiles(target, DateTime.UtcNow - minAge, folders))
            {
                long size;
                try { size = f.Length; }
                catch (Exception) { continue; }

                try
                {
                    f.Delete();
                    result.BytesFreed += size;
                    result.FilesDeleted++;
                }
                catch (Exception)
                {
                    result.FilesSkipped++;
                }
            }

            // Deepest first; never the target itself.
            for (int i = folders.Count - 1; i >= 0; i--)
            {
                DirectoryInfo d = folders[i];
                if (SafePath.IsSameOrInside(target.Path, d.FullName, known.CaseSensitive)) continue;
                try
                {
                    d.Refresh();
                    if (d.Exists && !d.EnumerateFileSystemInfos().Any()) d.Delete(false);
                }
                catch (Exception) { /* in use or not allowed */ }
            }
            return result;
        }

        private static bool IsLink(FileSystemInfo info)
        {
            try
            {
                return (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LinkTarget != null;
            }
            catch (Exception)
            {
                return true; // can't tell: treat as a link and leave it alone
            }
        }

        private static IEnumerable<FileInfo> EligibleFiles(FolderTarget target, DateTime cutoffUtc, List<DirectoryInfo> visited)
        {
            DirectoryInfo root = OpenRoot(target.Path);
            if (root == null) yield break;

            var exclude = new HashSet<string>(target.ExcludeDirs, StringComparer.Ordinal);
            var pending = new Stack<DirectoryInfo>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                DirectoryInfo dir = pending.Pop();
                visited?.Add(dir);

                FileInfo[] files;
                try { files = dir.GetFiles(target.Pattern, SearchOption.TopDirectoryOnly); }
                catch (Exception) { files = Array.Empty<FileInfo>(); }

                foreach (FileInfo f in files)
                {
                    bool eligible;
                    try { eligible = !IsLink(f) && f.LastWriteTimeUtc <= cutoffUtc; }
                    catch (Exception) { eligible = false; }
                    if (eligible) yield return f;
                }

                if (!target.Recursive) continue;

                DirectoryInfo[] subdirs;
                try { subdirs = dir.GetDirectories(); }
                catch (Exception) { subdirs = Array.Empty<DirectoryInfo>(); }

                foreach (DirectoryInfo sub in subdirs)
                {
                    if (exclude.Contains(sub.Name) && dir.FullName == root.FullName) continue;
                    if (!IsLink(sub)) pending.Push(sub);
                }
            }
        }

        private static DirectoryInfo OpenRoot(string path)
        {
            try
            {
                var root = new DirectoryInfo(path);
                return root.Exists && !IsLink(root) ? root : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
