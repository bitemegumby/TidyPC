using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace TidyPC.Desktop.UI
{
    /// <summary>Small building blocks so all three tabs look the same.</summary>
    internal static class Ui
    {
        public static readonly IBrush Accent = new SolidColorBrush(Color.FromRgb(0, 90, 170));
        public static readonly IBrush Gray = new SolidColorBrush(Color.FromRgb(110, 110, 110));
        public static readonly IBrush Line = new SolidColorBrush(Color.FromRgb(220, 220, 220));
        public static readonly IBrush HeaderBack = new SolidColorBrush(Color.FromRgb(243, 243, 243));

        public static TextBlock Banner() => new()
        {
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            Foreground = Accent,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
        };

        public static TextBlock Text(string text, double size = 13) => new()
        {
            Text = text,
            FontSize = size,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };

        public static Button Button(string text, EventHandler<RoutedEventArgs> click)
        {
            var b = new Button { Content = text, Padding = new Thickness(14, 6), Margin = new Thickness(0, 0, 8, 0) };
            b.Click += click;
            return b;
        }

        public static ProgressBar Spinner() => new()
        {
            IsIndeterminate = true,
            Width = 110,
            MinWidth = 110,
            IsVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        };

        public static TextBlock Status() => new()
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
            Foreground = Gray,
        };

        public static StackPanel Bar(params Control[] items)
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            foreach (Control c in items) bar.Children.Add(c);
            return bar;
        }

        /// <summary>Standard tab layout: header on top, buttons at the bottom, table in the middle.</summary>
        public static void Layout(DockPanel panel, Control top, Control table, Control bottom)
        {
            panel.Margin = new Thickness(16);
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(bottom, Dock.Bottom);
            panel.Children.Add(top);
            panel.Children.Add(bottom);
            panel.Children.Add(table);
        }

        public static string Bullets(IEnumerable<string> lines) =>
            string.Join("\n", lines.Select(l => "   •  " + l));
    }

    /// <summary>Simple yes/no and OK message windows.</summary>
    internal static class Dialogs
    {
        public static async Task<bool> Ask(Visual from, string title, string message, string yes, string no, bool careful = false)
        {
            if (TopLevel.GetTopLevel(from) is not Window owner) return false;

            var dialog = new Window
            {
                Title = title,
                Width = 500,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
            };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
            if (no != null)
            {
                var noButton = new Button { Content = no, IsCancel = true, IsDefault = careful, Padding = new Thickness(14, 6) };
                noButton.Click += (_, _) => dialog.Close(false);
                buttons.Children.Add(noButton);
            }
            var yesButton = new Button { Content = yes, IsDefault = !careful, Padding = new Thickness(14, 6) };
            yesButton.Click += (_, _) => dialog.Close(true);
            buttons.Children.Add(yesButton);

            var panel = new StackPanel { Margin = new Thickness(24), Spacing = 18 };
            panel.Children.Add(new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13 });
            panel.Children.Add(buttons);
            dialog.Content = panel;

            return await dialog.ShowDialog<bool>(owner);
        }

        public static Task Tell(Visual from, string title, string message) => Ask(from, title, message, "OK", null);
    }

    internal sealed class TableRow
    {
        public object Tag { get; init; }
        public CheckBox Check { get; init; }
        public TextBlock[] Cells { get; init; }
        public Control Root { get; init; }

        public bool IsChecked
        {
            get => Check?.IsChecked == true;
            set { if (Check != null) Check.IsChecked = value; }
        }
    }

    /// <summary>A plain table with an optional tick box on each row.</summary>
    internal sealed class SimpleTable : Border
    {
        private readonly string _columns;
        private readonly bool _checks;
        private readonly bool[] _rightAligned;
        private readonly StackPanel _rows = new();

        public List<TableRow> Rows { get; } = new();
        public event Action CheckedChanged;
        /// <summary>Set while filling the table so tick changes don't trigger updates.</summary>
        public bool Quiet { get; set; }

        public SimpleTable(bool checks, params (string Header, double Width, bool Right)[] columns)
        {
            _checks = checks;
            _rightAligned = columns.Select(c => c.Right).ToArray();
            IEnumerable<string> widths = columns.Select(c => c.Width <= 0 ? "*" : c.Width.ToString(CultureInfo.InvariantCulture));
            _columns = (checks ? "40," : "8,") + string.Join(",", widths);

            var header = new Grid { ColumnDefinitions = new ColumnDefinitions(_columns), Background = Ui.HeaderBack, MinHeight = 30 };
            for (int i = 0; i < columns.Length; i++)
            {
                var t = Cell(columns[i].Header, i);
                t.FontWeight = FontWeight.SemiBold;
                Grid.SetColumn(t, i + 1);
                header.Children.Add(t);
            }

            var dock = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            dock.Children.Add(header);
            dock.Children.Add(new ScrollViewer { Content = _rows });

            BorderBrush = Ui.Line;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(4);
            Child = dock;
        }

        private TextBlock Cell(string text, int column) => new()
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = _rightAligned[column] ? TextAlignment.Right : TextAlignment.Left,
            Margin = new Thickness(6, 0, 10, 0),
        };

        public TableRow Add(object tag, params string[] cells)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(_columns), MinHeight = 32 };

            CheckBox check = null;
            if (_checks)
            {
                check = new CheckBox { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                check.IsCheckedChanged += (_, _) => { if (!Quiet) CheckedChanged?.Invoke(); };
                grid.Children.Add(check);
            }

            var blocks = new TextBlock[cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                blocks[i] = Cell(cells[i], i);
                Grid.SetColumn(blocks[i], i + 1);
                grid.Children.Add(blocks[i]);
            }

            var root = new Border { Child = grid, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
            _rows.Children.Add(root);

            var row = new TableRow { Tag = tag, Check = check, Cells = blocks, Root = root };
            Rows.Add(row);
            return row;
        }

        public void Clear()
        {
            _rows.Children.Clear();
            Rows.Clear();
        }
    }
}
