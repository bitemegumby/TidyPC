using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using TidyPC.Desktop.UI;

[assembly: AvaloniaTestApplication(typeof(TidyPC.Desktop.Tests.HeadlessApp))]
// These tests only run on macOS and Linux.
[assembly: System.Runtime.Versioning.UnsupportedOSPlatform("windows")]

namespace TidyPC.Desktop.Tests
{
    public static class HeadlessApp
    {
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    /// <summary>Opens the real window off-screen and visits every tab, to catch crashes in the window code.</summary>
    public class WindowTests
    {
        private static void Pump(int milliseconds)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < milliseconds)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(50);
            }
        }

        [AvaloniaTest]
        public void MainWindowOpensAndEveryTabLoads()
        {
            var window = new MainWindow();
            window.Show();
            Pump(500);

            StringAssert.StartsWith("TidyPC ", window.Title);
            Assert.IsNotNull(window.Icon, "the TidyPC icon is embedded and loaded");
            var tabs = window.GetVisualDescendants().OfType<TabControl>().Single();
            StringAssert.StartsWith("Version ", window.GetVisualDescendants().OfType<TextBlock>()
                .Select(t => t.Text).First(t => t != null && t.StartsWith("Version ")));
            Assert.AreEqual(3, tabs.ItemCount);

            for (int i = 0; i < 3; i++)
            {
                tabs.SelectedIndex = i;
                Pump(3000);
            }

            // The Clean tab finished its first scan and filled in its table and banner.
            tabs.SelectedIndex = 0;
            Pump(500);
            var clean = window.GetVisualDescendants().OfType<CleanView>().Single();
            var table = clean.GetVisualDescendants().OfType<SimpleTable>().Single();
            var waited = Stopwatch.StartNew();
            while (waited.Elapsed < TimeSpan.FromSeconds(90) && (table.Rows.Count == 0 || table.Rows.Any(r => r.Cells[1].Text == "...")))
                Pump(500);
            Assert.IsNotEmpty(table.Rows, "clean-up categories listed");
            Assert.IsTrue(table.Rows.All(r => r.Cells[1].Text != "..."), "every category was measured");

            window.Close();
        }

        [AvaloniaTest]
        public void TableTicksAndCountsRows()
        {
            var table = new SimpleTable(true, ("A", 100, false), ("B", 0, true));
            int changes = 0;
            table.CheckedChanged += () => changes++;

            TableRow row = table.Add("tag", "one", "two");
            row.IsChecked = true;
            Assert.AreEqual(1, changes);

            table.Quiet = true;
            row.IsChecked = false;
            Assert.AreEqual(1, changes, "quiet mode doesn't report");

            table.Clear();
            Assert.IsEmpty(table.Rows);
        }
    }
}
