using Avalonia;
using Avalonia.Controls;
using TidyPC.Desktop.Core;

namespace TidyPC.Desktop.UI
{
    internal sealed class MainWindow : Window
    {
        public MainWindow()
        {
            string version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "";
            Title = "TidyPC " + version + (Os.Current == OsKind.Linux ? " (beta)" : "");
            Width = 940;
            Height = 640;
            MinWidth = 720;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("TidyPC.icon.png"))
                if (icon != null) Icon = new WindowIcon(icon);

            var tabs = new TabControl { Margin = new Thickness(8, 4, 8, 8) };
            tabs.Items.Add(Tab("Clean up storage", new CleanView()));
            tabs.Items.Add(Tab("Memory", new MemoryView()));
            tabs.Items.Add(Tab("Updates", new UpdatesView()));
            var footer = new TextBlock
            {
                Text = TidyPC.Core.BuildInfo.Describe(typeof(MainWindow).Assembly),
                Foreground = Ui.Gray,
                FontSize = 11,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 14, 6),
            };
            var root = new DockPanel();
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);
            root.Children.Add(tabs);
            Content = root;
        }

        private static TabItem Tab(string title, Control content) =>
            new() { Header = new TextBlock { Text = title, FontSize = 15 }, Content = content };
    }
}
