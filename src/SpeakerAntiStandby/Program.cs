using SpeakerAntiStandby.Services;

namespace SpeakerAntiStandby;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var logger = new AppLogger();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, eventArgs) => logger.Error("Unerwarteter UI-Fehler", eventArgs.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            logger.Error("Unerwarteter Anwendungsfehler", eventArgs.ExceptionObject as Exception);

        using var mutex = new Mutex(true, @"Local\SpeakerAntiStandby.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        var startMinimized = args.Any(argument => argument.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        Application.Run(new MainForm(startMinimized));
    }
}
