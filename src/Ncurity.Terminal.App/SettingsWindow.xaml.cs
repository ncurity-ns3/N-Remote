using System.Windows;

namespace Ncurity.Terminal.App;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        RefreshChromeText();
    }

    private void RefreshTheme_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.ApplySystemTheme();
        RefreshChromeText();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void RefreshChromeText()
    {
        ChromeThemeText.Text = ThemeManager.IsSystemLightTheme()
            ? "현재 Windows 앱 테마: 밝게"
            : "현재 Windows 앱 테마: 어둡게";
    }
}
