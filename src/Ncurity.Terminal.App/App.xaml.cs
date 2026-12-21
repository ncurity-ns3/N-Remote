using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Ncurity.Terminal.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var korean = new CultureInfo("ko-KR");
        CultureInfo.DefaultThreadCurrentCulture = korean;
        CultureInfo.DefaultThreadCurrentUICulture = korean;
        System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (_, args) => WriteCrashEvidence("winforms-thread-exception.txt", args.Exception);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        ThemeManager.LoadSavedMode();
        TerminalTheme.LoadSavedMode();
        ThemeManager.ApplySystemTheme();
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashEvidence("dispatcher-exception.txt", e.Exception);
        e.Handled = true;
    }

    private static void WriteCrashEvidence(string fileName, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.EvidenceDirectory);
            File.WriteAllText(Path.Combine(AppPaths.EvidenceDirectory, fileName), ex.ToString());
        }
        catch
        {
        }
    }
}
