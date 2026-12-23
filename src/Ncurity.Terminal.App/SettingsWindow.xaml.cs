using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ncurity.Terminal.App;

public partial class SettingsWindow : Window
{
    private bool _ready;
    private string? _capturingAction;

    public SettingsWindow()
    {
        InitializeComponent();
        RefreshChromeText();
        SelectTerminalTheme();
        RefreshTerminalPreview();
        ReloadShortcuts();
        LanguageCombo.SelectedIndex = UiLang.English ? 1 : 0;
        PrivacyCheck.IsChecked = AppSettings.Current.PrivacyMode;
        ShortcutList.SelectionChanged += (_, _) =>
        {
            if (ShortcutList.SelectedItem is ShortcutRow row)
                _capturingAction = row.Id;
        };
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

    private void ResetShortcuts_Click(object sender, RoutedEventArgs e)
    {
        ShortcutMap.Reset();
        _capturingAction = null;
        ReloadShortcuts();
    }

    private void Settings_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_capturingAction is null) return;
        var chord = ShortcutMap.Format(e);
        if (chord is null) return;
        e.Handled = true;
        foreach (var action in ShortcutMap.Actions)
        {
            if (action.Id != _capturingAction &&
                string.Equals(ShortcutMap.Normalize(ShortcutMap.ChordFor(action.Id)), ShortcutMap.Normalize(chord), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "같은 단축키를 다른 동작에 쓸 수 없습니다.", "단축키");
                return;
            }
        }
        ShortcutMap.Save(_capturingAction, chord);
        ReloadShortcuts();
    }

    private void ReloadShortcuts()
    {
        ShortcutList.ItemsSource = ShortcutMap.Actions
            .Select(action => new ShortcutRow(action.Id, action.Title + "    " + ShortcutMap.Display(ShortcutMap.ChordFor(action.Id))))
            .ToList();
    }

    private sealed record ShortcutRow(string Id, string Title)
    {
        public override string ToString() => Title;
    }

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

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (LanguageCombo.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        var settings = AppSettings.Current;
        settings.Language = tag;
        AppSettings.Save(settings);
    }

    private void Privacy_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var settings = AppSettings.Current;
        settings.PrivacyMode = PrivacyCheck.IsChecked == true;
        AppSettings.Save(settings);
    }
}
