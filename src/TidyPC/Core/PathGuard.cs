using System;
using System.Collections.Generic;
using System.IO;

namespace TidyPC.Core
{
    /// <summary>
    /// Last line of defence: refuses to clean any folder that could hold important things,
    /// even if a bug elsewhere asks for it.
    /// </summary>
    public static class PathGuard
    {
        public static bool IsSafeToClean(string path, KnownPaths known)
        {
            if (string.IsNullOrWhiteSpace(path) || known == null) return false;

            string full;
            try
            {
                if (!Path.IsPathRooted(path)) return false;
                full = Normalize(path);
            }
            catch (Exception)
            {
                return false;
            }

            // Never a whole drive (C:\) or a network share root.
            string root = Normalize(Path.GetPathRoot(full));
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) return false;

            // Never one of these folders themselves, or anything that contains them.
            var bigFolders = new List<string>
            {
                known.UserProfile, known.LocalAppData, known.RoamingAppData, known.WindowsDir,
                known.ProgramData, known.ProgramFiles, known.ProgramFilesX86,
            };
            bigFolders.AddRange(known.PersonalFolders);
            foreach (string big in bigFolders)
            {
                if (string.IsNullOrWhiteSpace(big)) continue;
                if (IsSameOrInside(Normalize(big), full)) return false;
            }

            // Never anything inside the user's own files.
            foreach (string personal in known.PersonalFolders)
            {
                if (string.IsNullOrWhiteSpace(personal)) continue;
                if (IsSameOrInside(full, Normalize(personal))) return false;
            }

            return true;
        }

        /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or somewhere inside it.</summary>
        public static bool IsSameOrInside(string path, string folder)
        {
            string p = Normalize(path);
            string f = Normalize(folder);
            if (string.Equals(p, f, StringComparison.OrdinalIgnoreCase)) return true;
            string prefix = f.EndsWith("\\", StringComparison.Ordinal) ? f : f + "\\";
            return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static string Normalize(string path)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full);
            // Keep "C:\" as is; strip trailing slashes from everything else.
            if (full.Length > root.Length) full = full.TrimEnd('\\', '/');
            return full;
        }
    }
}
