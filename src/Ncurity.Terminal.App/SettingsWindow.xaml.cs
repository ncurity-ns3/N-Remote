using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ncurity.Terminal.App;

public partial class SettingsWindow : Window
{
    private bool _ready;
    private bool _saved;
    private string? _capturingAction;
    private readonly ChromeThemeMode _originalChrome;
    private readonly TerminalThemeMode _originalSession;
    private readonly string _originalLanguage;
    private readonly bool _originalPrivacy;

    public SettingsWindow()
    {
        InitializeComponent();
        _originalChrome = ThemeManager.Mode;
        _originalSession = TerminalTheme.Mode;
        _originalLanguage = AppSettings.Current.Language;
        _originalPrivacy = AppSettings.Current.PrivacyMode;
        SelectChromeTheme();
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

    private void ChromeThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (ChromeThemeCombo.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse<ChromeThemeMode>(tag, out var mode))
        {
            ThemeManager.PreviewMode(mode);
            RefreshChromeText();
            RefreshTerminalPreview();
        }
    }

    private void TerminalThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (TerminalThemeCombo.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse<TerminalThemeMode>(tag, out var mode))
        {
            TerminalTheme.PreviewMode(mode);
            RefreshTerminalPreview();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var chrome = SelectedChromeTheme();
        var session = SelectedSessionTheme();
        var language = LanguageCombo.SelectedItem is ComboBoxItem { Tag: string tag } ? tag : "ko";
        var settings = AppSettings.Current;
        settings.Language = language;
        settings.PrivacyMode = PrivacyCheck.IsChecked == true;
        settings.ChromeTheme = chrome.ToString();
        settings.SessionTheme = session.ToString();
        AppSettings.Save(settings);
        ThemeManager.SetMode(chrome);
        TerminalTheme.SetMode(session);
        _saved = true;
        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Settings_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_saved) return;
        ThemeManager.PreviewMode(_originalChrome);
        TerminalTheme.PreviewMode(_originalSession);
        var settings = AppSettings.Current;
        settings.Language = _originalLanguage;
        settings.PrivacyMode = _originalPrivacy;
    }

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
            ChromeThemeMode.Light => "밝게로 고정",
            ChromeThemeMode.Dark => "어둡게로 고정",
            _ => "Windows 시스템 설정을 따름"
        };
        var chrome = ThemeManager.IsChromeLight() ? "밝게" : "어둡게";
        ChromeThemeText.Text = "현재 앱 테마: " + chrome + " (" + mode + ")";
    }

    private void SelectChromeTheme()
    {
        foreach (ComboBoxItem item in ChromeThemeCombo.Items)
        {
            if (item.Tag as string == ThemeManager.Mode.ToString())
            {
                ChromeThemeCombo.SelectedItem = item;
                return;
            }
        }
        ChromeThemeCombo.SelectedIndex = 0;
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
        TerminalThemeCombo.SelectedIndex = 0;
    }

    private ChromeThemeMode SelectedChromeTheme()
    {
        if (ChromeThemeCombo.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse<ChromeThemeMode>(tag, out var mode))
        {
            return mode;
        }
        return ThemeManager.Mode;
    }

    private TerminalThemeMode SelectedSessionTheme()
    {
        if (TerminalThemeCombo.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse<TerminalThemeMode>(tag, out var mode))
        {
            return mode;
        }
        return TerminalTheme.Mode;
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
    }

    private void Privacy_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
    }
}
