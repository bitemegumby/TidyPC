using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TidyPC.Core.Drivers
{
    /// <summary>Where TidyPC keeps HP Image Assistant and downloaded installers.</summary>
    public static class Storage
    {
        /// <summary>
        /// C:\Program Files\TidyPC: only administrators can change files there. (ProgramData would let any user
        /// plant a fake installer that TidyPC, running as administrator, might then run.)
        /// </summary>
        public static string Root
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TidyPC"); }
        }

        public static string Downloads
        {
            get { return Path.Combine(Root, "Downloads"); }
        }
    }

    /// <summary>The only place TidyPC talks to the internet: HP's and NVIDIA's own servers, for driver and BIOS checks.</summary>
    public static class Web
    {
        private static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            // .NET Framework may default to old TLS versions on some PCs; HP and NVIDIA require TLS 1.2+.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; // 12288 = TLS 1.3
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) TidyPC/1.0");
            return client;
        }

        public static string GetText(string url, int timeoutSeconds = 60)
        {
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds)))
            using (HttpResponseMessage response = Client.GetAsync(url, cts.Token).GetAwaiter().GetResult())
            {
                response.EnsureSuccessStatusCode();
                return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
        }

        /// <summary>Downloads to <paramref name="path"/> (via a temporary file, so a broken download never looks finished).</summary>
        public static void Download(string url, string path, IProgress<string> progress = null, int timeoutMinutes = 60)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string partial = path + ".part";
            try
            {
                DownloadTo(url, partial, progress, timeoutMinutes);
            }
            catch (Exception)
            {
                try { if (File.Exists(partial)) File.Delete(partial); } catch (Exception) { /* ignore */ }
                throw;
            }

            if (File.Exists(path)) File.Delete(path);
            File.Move(partial, path);
        }

        private static void DownloadTo(string url, string partial, IProgress<string> progress, int timeoutMinutes)
        {
            using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(timeoutMinutes)))
            using (HttpResponseMessage response = Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                       .GetAwaiter().GetResult())
            {
                response.EnsureSuccessStatusCode();
                long? total = response.Content.Headers.ContentLength;
                using (Stream input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[81920];
                    long done = 0;
                    int lastPercent = -1;
                    int read;
                    while ((read = ReadWithTimeout(input, buffer, cts.Token)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        done += read;
                        if (progress != null && total.HasValue && total.Value > 0)
                        {
                            int percent = (int)(100 * done / total.Value);
                            if (percent != lastPercent)
                            {
                                lastPercent = percent;
                                progress.Report(percent + "% of " + ByteFormat.Format(total.Value));
                            }
                        }
                    }
                    if (total.HasValue && done != total.Value)
                        throw new IOException("The download was cut off. Please try again.");
                }
            }
        }

        private static int ReadWithTimeout(Stream input, byte[] buffer, CancellationToken token)
        {
            Task<int> read = input.ReadAsync(buffer, 0, buffer.Length, token);
            return read.GetAwaiter().GetResult();
        }

        /// <summary>
        /// Opens a web page in the default browser. Goes through Explorer so the browser runs as the normal user,
        /// not with TidyPC's administrator rights. Only https links are opened.
        /// </summary>
        public static void Open(string url)
        {
            if (url == null || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Only https links are opened.");
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(explorer, "\"" + url + "\"") { UseShellExecute = false });
        }
    }
}
