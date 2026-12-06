using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace TidyPC.Core
{
    /// <summary>The Windows folders TidyPC needs to know about, for this user.</summary>
    public sealed class KnownPaths
    {
        public string UserProfile { get; set; }
        public string LocalAppData { get; set; }
        public string RoamingAppData { get; set; }
        public string Temp { get; set; }
        public string WindowsDir { get; set; }
        public string ProgramData { get; set; }
        public string ProgramFiles { get; set; }
        public string ProgramFilesX86 { get; set; }

        /// <summary>Folders holding the user's own files. Nothing inside these is ever cleaned.</summary>
        public List<string> PersonalFolders { get; set; }

        public KnownPaths()
        {
            PersonalFolders = new List<string>();
        }

        public static KnownPaths Current()
        {
            var k = new KnownPaths
            {
                UserProfile = Special(Environment.SpecialFolder.UserProfile),
                LocalAppData = Special(Environment.SpecialFolder.LocalApplicationData),
                RoamingAppData = Special(Environment.SpecialFolder.ApplicationData),
                Temp = Path.GetTempPath(),
                WindowsDir = Special(Environment.SpecialFolder.Windows),
                ProgramData = Special(Environment.SpecialFolder.CommonApplicationData),
                ProgramFiles = Special(Environment.SpecialFolder.ProgramFiles),
                ProgramFilesX86 = Special(Environment.SpecialFolder.ProgramFilesX86),
            };

            AddIfSet(k.PersonalFolders, Special(Environment.SpecialFolder.DesktopDirectory));
            AddIfSet(k.PersonalFolders, Special(Environment.SpecialFolder.MyDocuments));
            AddIfSet(k.PersonalFolders, Special(Environment.SpecialFolder.MyPictures));
            AddIfSet(k.PersonalFolders, Special(Environment.SpecialFolder.MyMusic));
            AddIfSet(k.PersonalFolders, Special(Environment.SpecialFolder.MyVideos));
            AddIfSet(k.PersonalFolders, Special(Environment.SpecialFolder.Favorites));
            AddIfSet(k.PersonalFolders, DownloadsFolder(k.UserProfile));
            AddIfSet(k.PersonalFolders, Environment.GetEnvironmentVariable("OneDrive"));
            AddIfSet(k.PersonalFolders, Environment.GetEnvironmentVariable("OneDriveConsumer"));
            AddIfSet(k.PersonalFolders, Environment.GetEnvironmentVariable("OneDriveCommercial"));
            return k;
        }

        private static string Special(Environment.SpecialFolder folder)
        {
            return Environment.GetFolderPath(folder);
        }

        private static void AddIfSet(List<string> list, string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && !list.Contains(path)) list.Add(path);
        }

        private static readonly Guid DownloadsId = new Guid("374DE290-123F-4565-9164-39C4925E467B");

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(
            [MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);

        private static string DownloadsFolder(string userProfile)
        {
            IntPtr p = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(DownloadsId, 0, IntPtr.Zero, out p) == 0)
                    return Marshal.PtrToStringUni(p);
            }
            catch (Exception)
            {
                // Fall through to the usual location.
            }
            finally
            {
                if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
            }
            return string.IsNullOrEmpty(userProfile) ? null : Path.Combine(userProfile, "Downloads");
        }
    }
}
