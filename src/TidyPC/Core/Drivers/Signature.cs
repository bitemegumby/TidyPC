using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace TidyPC.Core.Drivers
{
    /// <summary>
    /// Checks a downloaded installer's digital signature before TidyPC ever runs it:
    /// Windows must confirm the file is intact and signed, and the signer must be the expected company.
    /// </summary>
    public static class Signature
    {
        public const string HP = "HP Inc.";
        public const string Nvidia = "NVIDIA Corporation";

        /// <summary>True only if Windows trusts the file's embedded signature and it was signed by <paramref name="organization"/>.</summary>
        public static bool IsSignedBy(string path, string organization, out string problem)
        {
            problem = null;
            int result = VerifyEmbeddedSignature(path);
            if (result != 0)
            {
                problem = "the file's digital signature is missing or invalid (code 0x" + result.ToString("X8") + ")";
                return false;
            }

            string signer = SignerOrganization(path);
            if (!string.Equals(signer, organization, StringComparison.OrdinalIgnoreCase))
            {
                problem = "the file is signed by \"" + (signer ?? "unknown") + "\", not " + organization;
                return false;
            }
            return true;
        }

        /// <summary>The O= (organization) part of the signing certificate, e.g. "HP Inc.".</summary>
        public static string SignerOrganization(string path)
        {
            try
            {
                X509Certificate cert = X509Certificate.CreateFromSignedFile(path);
                using (var cert2 = new X509Certificate2(cert))
                    return OrganizationOf(cert2.Subject);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Reads O= from a certificate subject such as <c>CN=HP Inc., O=HP Inc., L=Palo Alto, S=California, C=US</c>.</summary>
        public static string OrganizationOf(string subject)
        {
            if (string.IsNullOrEmpty(subject)) return null;
            int i = 0;
            while (i < subject.Length)
            {
                // Skip separators and spaces.
                while (i < subject.Length && (subject[i] == ',' || subject[i] == ' ' || subject[i] == '+')) i++;
                int eq = subject.IndexOf('=', i);
                if (eq < 0) break;
                string key = subject.Substring(i, eq - i).Trim();
                i = eq + 1;

                string value;
                if (i < subject.Length && subject[i] == '"')
                {
                    // Quoted value; "" inside means a literal quote.
                    var sb = new System.Text.StringBuilder();
                    i++;
                    while (i < subject.Length)
                    {
                        if (subject[i] == '"')
                        {
                            if (i + 1 < subject.Length && subject[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                            i++;
                            break;
                        }
                        sb.Append(subject[i]);
                        i++;
                    }
                    value = sb.ToString();
                    int comma = subject.IndexOf(',', i);
                    i = comma < 0 ? subject.Length : comma;
                }
                else
                {
                    int comma = subject.IndexOf(',', i);
                    // A value like "HP Inc., O=..." – commas followed by "KEY=" end the value; others belong to it.
                    while (comma >= 0 && !StartsNewKey(subject, comma + 1)) comma = subject.IndexOf(',', comma + 1);
                    value = (comma < 0 ? subject.Substring(i) : subject.Substring(i, comma - i)).Trim();
                    i = comma < 0 ? subject.Length : comma;
                }

                if (string.Equals(key, "O", StringComparison.OrdinalIgnoreCase)) return value;
            }
            return null;
        }

        private static bool StartsNewKey(string s, int start)
        {
            int i = start;
            while (i < s.Length && s[i] == ' ') i++;
            int j = i;
            while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '.')) j++;
            return j > i && j < s.Length && s[j] == '=';
        }

        // ---------------------------------------------------------------- WinVerifyTrust

        private static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        private const uint WTD_UI_NONE = 2;
        private const uint WTD_REVOKE_NONE = 0;
        private const uint WTD_CHOICE_FILE = 1;
        private const uint WTD_STATEACTION_VERIFY = 1;
        private const uint WTD_STATEACTION_CLOSE = 2;

        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, IntPtr data);

        /// <summary>0 when the embedded Authenticode signature is valid and trusted; otherwise a Windows error code.</summary>
        public static int VerifyEmbeddedSignature(string path)
        {
            var file = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
                pcwszFilePath = path,
            };
            IntPtr filePtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            IntPtr dataPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_DATA)));
            try
            {
                Marshal.StructureToPtr(file, filePtr, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = WTD_UI_NONE,
                    fdwRevocationChecks = WTD_REVOKE_NONE,
                    dwUnionChoice = WTD_CHOICE_FILE,
                    pFile = filePtr,
                    dwStateAction = WTD_STATEACTION_VERIFY,
                };
                Marshal.StructureToPtr(data, dataPtr, false);
                int result = WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, dataPtr);

                // Release the state Windows kept for this check.
                data = (WINTRUST_DATA)Marshal.PtrToStructure(dataPtr, typeof(WINTRUST_DATA));
                data.dwStateAction = WTD_STATEACTION_CLOSE;
                Marshal.StructureToPtr(data, dataPtr, true);
                WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, dataPtr);
                return result;
            }
            finally
            {
                Marshal.DestroyStructure(filePtr, typeof(WINTRUST_FILE_INFO));
                Marshal.FreeHGlobal(filePtr);
                Marshal.FreeHGlobal(dataPtr);
            }
        }
    }
}
