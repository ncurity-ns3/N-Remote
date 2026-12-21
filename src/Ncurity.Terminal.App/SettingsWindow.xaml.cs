using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ncurity.Terminal.App;

public partial class SettingsWindow : Window
{
    private bool _ready;

    public SettingsWindow()
    {
        InitializeComponent();
        RefreshChromeText();
        SelectTerminalTheme();
        RefreshTerminalPreview();
        _ready = true;
    }

    private void RefreshTheme_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.ApplySystemTheme();
        RefreshChromeText();
        RefreshTerminalPreview();
    }

    private void TerminalThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (TerminalThemeCombo.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse<TerminalThemeMode>(tag, out var mode))
        {
            TerminalTheme.SetMode(mode);
            RefreshTerminalPreview();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void RefreshChromeText()
    {
        var mode = ThemeManager.Mode switch
        {
            ChromeThemeMode.Light => "보기 메뉴에서 밝게로 고정",
            ChromeThemeMode.Dark => "보기 메뉴에서 어둡게로 고정",
            _ => "Windows 시스템 설정을 따름"
        };
        var chrome = ThemeManager.IsChromeLight() ? "밝게" : "어둡게";
        ChromeThemeText.Text = "현재 앱 크롬: " + chrome + " (" + mode + ")";
    }

    private void SelectTerminalTheme()
    {
        foreach (ComboBoxItem item in TerminalThemeCombo.Items)
        {
            if (item.Tag as string == TerminalTheme.Mode.ToString())
            {
                TerminalThemeCombo.SelectedItem = item;
                return;
            }
        }
        TerminalThemeCombo.SelectedIndex = 2;
    }

    private void RefreshTerminalPreview()
    {
        var palette = TerminalTheme.CurrentPalette();
        TerminalThemeName.Text = palette.Name;
        TerminalPreviewBorder.Background = new SolidColorBrush(palette.BackgroundColor);
        TerminalPreviewText.Foreground = new SolidColorBrush(palette.ForegroundColor);
    }
}
