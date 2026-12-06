using System;
using System.Threading;
using System.Windows.Forms;
using TidyPC.UI;

namespace TidyPC
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            Application.Run(new MainForm());
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            ShowError(e.Exception);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            ShowError(e.ExceptionObject as Exception);
        }

        private static void ShowError(Exception ex)
        {
            string details = ex == null ? "Unknown error." : ex.GetType().Name + ": " + ex.Message;
            MessageBox.Show(
                "Sorry, TidyPC ran into a problem.\n\n" + details,
                "TidyPC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
