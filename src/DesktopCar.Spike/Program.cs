using System;
using System.Windows.Forms;

namespace DesktopCar.Spike
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            Application.ThreadException += (_, args) => ReportUnhandledException("UIThreadException", args.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                ReportUnhandledException("UnhandledDomainException", args.ExceptionObject as Exception);

            Application.Run(new PetForm());
        }

        internal static void ReportUnhandledException(string source, Exception exception, string logDirectory = null)
        {
            try
            {
                using var logs = new LogService(logDirectory);
                logs.WriteError(source, exception);
            }
            catch
            {
            }
        }
    }
}
