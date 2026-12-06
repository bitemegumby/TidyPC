using System;
using System.Collections.Generic;
using System.IO;

namespace TidyPC.Core
{
    /// <summary>A folder to clean, and which files in it count.</summary>
    public sealed class FolderTarget
    {
        public string Path { get; private set; }
        public string Pattern { get; private set; }
        public bool Recursive { get; private set; }

        public FolderTarget(string path, string pattern = "*", bool recursive = true)
        {
            Path = path;
            Pattern = pattern;
            Recursive = recursive;
        }

        public override string ToString()
        {
            return Path + (Pattern == "*" ? "" : "\\" + Pattern);
        }
    }

    /// <summary>What a clean-up did.</summary>
    public sealed class CleanResult
    {
        public long BytesFreed { get; set; }
        public int FilesDeleted { get; set; }
        public int FilesSkipped { get; set; }
        public List<string> Notes { get; private set; }

        public CleanResult()
        {
            Notes = new List<string>();
        }

        public void Add(CleanResult other)
        {
            if (other == null) return;
            BytesFreed += other.BytesFreed;
            FilesDeleted += other.FilesDeleted;
            FilesSkipped += other.FilesSkipped;
            Notes.AddRange(other.Notes);
        }
    }

    /// <summary>Measures and deletes files inside a folder, carefully.</summary>
    public static class FileCleaner
    {
        /// <summary>Total size of the files that <see cref="Clean"/> would try to delete.</summary>
        public static long Measure(FolderTarget target, TimeSpan minAge)
        {
            long total = 0;
            DateTime cutoff = DateTime.UtcNow - minAge;
            foreach (FileInfo f in EligibleFiles(target, cutoff, null))
            {
                try { total += f.Length; }
                catch (Exception) { /* vanished or unreadable: ignore */ }
            }
            return total;
        }

        /// <summary>
        /// Deletes eligible files, then removes sub-folders left empty. The target folder itself is kept.
        /// Files that are in use or protected are skipped. Links (junctions/symlinks) are never followed.
        /// </summary>
        public static CleanResult Clean(FolderTarget target, TimeSpan minAge, KnownPaths known)
        {
            if (!PathGuard.IsSafeToClean(target.Path, known))
                throw new InvalidOperationException("Refusing to clean a protected folder: " + target.Path);

            var result = new CleanResult();
            DateTime cutoff = DateTime.UtcNow - minAge;
            var folders = new List<DirectoryInfo>();

            foreach (FileInfo f in EligibleFiles(target, cutoff, folders))
            {
                long size;
                try { size = f.Length; }
                catch (Exception) { continue; }

                try
                {
                    if ((f.Attributes & FileAttributes.ReadOnly) != 0)
                        f.Attributes &= ~FileAttributes.ReadOnly;
                    f.Delete();
                    result.BytesFreed += size;
                    result.FilesDeleted++;
                }
                catch (Exception)
                {
                    result.FilesSkipped++;
                }
            }

            // Children were discovered after their parents, so walk backwards to remove the deepest first.
            for (int i = folders.Count - 1; i >= 0; i--)
            {
                DirectoryInfo d = folders[i];
                if (PathGuard.IsSameOrInside(target.Path, d.FullName)) continue; // never the target itself
                try
                {
                    d.Refresh();
                    if (d.Exists && IsEmpty(d)) d.Delete(false);
                }
                catch (Exception)
                {
                    // In use or not allowed: leave it.
                }
            }

            return result;
        }

        private static bool IsEmpty(DirectoryInfo d)
        {
            using (IEnumerator<FileSystemInfo> e = d.EnumerateFileSystemInfos().GetEnumerator())
                return !e.MoveNext();
        }

        /// <summary>The target folder, or null if it is missing, unreadable or itself a link.</summary>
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

        private static bool IsLink(FileSystemInfo info)
        {
            return (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }

        /// <summary>
        /// Walks the target without following links. If <paramref name="visited"/> is given, every real
        /// folder walked is added to it in discovery order (parents before children).
        /// </summary>
        private static IEnumerable<FileInfo> EligibleFiles(FolderTarget target, DateTime cutoffUtc, List<DirectoryInfo> visited)
        {
            DirectoryInfo root = OpenRoot(target.Path);
            if (root == null) yield break;

            var pending = new Stack<DirectoryInfo>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                DirectoryInfo dir = pending.Pop();
                if (visited != null) visited.Add(dir);

                FileInfo[] files;
                try { files = dir.GetFiles(target.Pattern, SearchOption.TopDirectoryOnly); }
                catch (Exception) { files = new FileInfo[0]; }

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
                catch (Exception) { subdirs = new DirectoryInfo[0]; }

                foreach (DirectoryInfo sub in subdirs)
                {
                    bool link;
                    try { link = IsLink(sub); }
                    catch (Exception) { link = true; }
                    if (!link) pending.Push(sub);
                }
            }
        }
    }
}
