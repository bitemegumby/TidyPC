using System.Drawing;
using System.Windows.Forms;

namespace TidyPC.UI
{
    internal sealed class MainForm : Form
    {
        public MainForm()
        {
            Text = "TidyPC " + typeof(MainForm).Assembly.GetName().Version.ToString(3);
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Dpi.S(880), Dpi.S(580));
            MinimumSize = new Size(Dpi.S(640), Dpi.S(440));

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (System.Exception)
            {
                // Keep the default icon.
            }

            var tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Padding = new Point(Dpi.S(14), Dpi.S(5)),
            };

            tabs.TabPages.Add(MakePage("Clean up storage", new CleanTab()));
            tabs.TabPages.Add(MakePage("Memory", new MemoryTab()));
            tabs.TabPages.Add(MakePage("Updates", new UpdatesTab()));
            tabs.TabPages.Add(MakePage("Drivers and BIOS (beta)", new DriversTab()));

            var footer = new Label
            {
                Dock = DockStyle.Bottom,
                AutoSize = false,
                Height = Dpi.S(22),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = SystemColors.GrayText,
                Text = TidyPC.Core.BuildInfo.Describe(typeof(MainForm).Assembly),
                Padding = new Padding(0, 0, Dpi.S(6), 0),
            };

            Padding = new Padding(Dpi.S(6));
            Controls.Add(tabs);
            Controls.Add(footer);
        }

        private static TabPage MakePage(string title, Control content)
        {
            var page = new TabPage(title)
            {
                Padding = new Padding(Dpi.S(12)),
                UseVisualStyleBackColor = true,
            };
            content.Dock = DockStyle.Fill;
            page.Controls.Add(content);
            return page;
        }
    }
}
