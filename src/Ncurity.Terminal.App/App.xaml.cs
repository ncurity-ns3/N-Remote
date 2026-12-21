using System.Globalization;
using System.Windows;

namespace Ncurity.Terminal.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var korean = new CultureInfo("ko-KR");
        CultureInfo.DefaultThreadCurrentCulture = korean;
        CultureInfo.DefaultThreadCurrentUICulture = korean;
        ThemeManager.LoadSavedMode();
        TerminalTheme.LoadSavedMode();
        ThemeManager.ApplySystemTheme();
        base.OnStartup(e);
    }
}
