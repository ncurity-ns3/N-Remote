using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ncurity.Terminal;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

public partial class SettingsWindow : Window
{
    private bool _ready;
    private bool _saved;
    private string? _capturingAction;
    private readonly SqliteTerminalStore? _store;
    private readonly ChromeThemeMode _originalChrome;
    private readonly TerminalThemeMode _originalSession;
    private readonly CustomSessionTheme _originalCustom;
    private readonly string _originalLanguage;
    private readonly bool _originalPrivacy;
    private readonly string _originalHighlightId;
    private readonly List<HighlightRule> _userRules = [];
    private bool _editingUserRules;
    private string _highlightColors = "";

    public SettingsWindow(SqliteTerminalStore? store = null)
    {
        InitializeComponent();
        _store = store;
        _originalChrome = ThemeManager.Mode;
        _originalSession = TerminalTheme.Mode;
        _originalCustom = (AppSettings.Current.CustomSession ?? new CustomSessionTheme()).Clone();
        _originalLanguage = AppSettings.Current.Language;
        _originalPrivacy = AppSettings.Current.PrivacyMode;
        _originalHighlightId = HighlightProfileLoader.LoadActiveId();
        SelectChromeTheme();
        RefreshChromeText();
        SelectTerminalTheme();
        LoadCustomTheme(_originalCustom);
        RefreshCustomPanel();
        RefreshTerminalPreview();
        LoadHighlights();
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
            RefreshCustomPanel();
            RefreshTerminalPreview();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var chrome = SelectedChromeTheme();
        var session = SelectedSessionTheme();
        var language = LanguageCombo.SelectedItem is ComboBoxItem { Tag: string tag } ? tag : "ko";
        var custom = ReadCustomTheme();
        var settings = AppSettings.Current;
        settings.Language = language;
        settings.PrivacyMode = PrivacyCheck.IsChecked == true;
        settings.ChromeTheme = chrome.ToString();
        settings.SessionTheme = session.ToString();
        settings.CustomSession = custom;
        AppSettings.Save(settings);
        ThemeManager.SetMode(chrome);
        TerminalTheme.SetMode(session);
        SaveHighlights();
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
        settings.CustomSession = _originalCustom.Clone();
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
        TerminalPreviewBold.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette.BoldForeground)!);
        TerminalPreviewText.FontFamily = new FontFamily(palette.FontFamily);
        TerminalPreviewText.FontSize = palette.FontSize;
    }

    private void RefreshCustomPanel()
    {
        CustomThemePanel.Visibility = SelectedSessionTheme() == TerminalThemeMode.Custom
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void LoadCustomTheme(CustomSessionTheme theme)
    {
        CustomBackgroundBox.Text = theme.Background;
        CustomForegroundBox.Text = theme.Foreground;
        CustomBoldForegroundBox.Text = string.IsNullOrWhiteSpace(theme.BoldForeground) ? theme.Foreground : theme.BoldForeground;
        CustomCursorBox.Text = theme.Cursor;
        CustomSelectionBox.Text = theme.SelectionBackground;
        CustomBlackBox.Text = theme.Black;
        CustomRedBox.Text = theme.Red;
        CustomGreenBox.Text = theme.Green;
        CustomYellowBox.Text = theme.Yellow;
        CustomBlueBox.Text = theme.Blue;
        CustomMagentaBox.Text = theme.Magenta;
        CustomCyanBox.Text = theme.Cyan;
        CustomWhiteBox.Text = theme.White;
        CustomBrightBlackBox.Text = theme.BrightBlack;
        CustomBrightRedBox.Text = theme.BrightRed;
        CustomBrightGreenBox.Text = theme.BrightGreen;
        CustomBrightYellowBox.Text = theme.BrightYellow;
        CustomBrightBlueBox.Text = theme.BrightBlue;
        CustomBrightMagentaBox.Text = theme.BrightMagenta;
        CustomBrightCyanBox.Text = theme.BrightCyan;
        CustomBrightWhiteBox.Text = theme.BrightWhite;
        SelectCombo(CustomFontCombo, theme.FontFamily);
        SelectCombo(CustomFontSizeCombo, ((int)theme.FontSize).ToString());
        RefreshColorSwatches();
    }

    private CustomSessionTheme ReadCustomTheme()
    {
        var theme = (AppSettings.Current.CustomSession ?? new CustomSessionTheme()).Clone();
        theme.Background = ReadHex(CustomBackgroundBox.Text, theme.Background);
        theme.Foreground = ReadHex(CustomForegroundBox.Text, theme.Foreground);
        theme.BoldForeground = ReadHex(CustomBoldForegroundBox.Text, string.IsNullOrWhiteSpace(theme.BoldForeground) ? theme.Foreground : theme.BoldForeground);
        theme.Cursor = ReadHex(CustomCursorBox.Text, theme.Cursor);
        theme.CursorAccent = theme.Background;
        theme.SelectionBackground = ReadHex(CustomSelectionBox.Text, theme.SelectionBackground);
        theme.Black = ReadHex(CustomBlackBox.Text, theme.Black);
        theme.Red = ReadHex(CustomRedBox.Text, theme.Red);
        theme.Green = ReadHex(CustomGreenBox.Text, theme.Green);
        theme.Yellow = ReadHex(CustomYellowBox.Text, theme.Yellow);
        theme.Blue = ReadHex(CustomBlueBox.Text, theme.Blue);
        theme.Magenta = ReadHex(CustomMagentaBox.Text, theme.Magenta);
        theme.Cyan = ReadHex(CustomCyanBox.Text, theme.Cyan);
        theme.White = ReadHex(CustomWhiteBox.Text, theme.White);
        theme.BrightBlack = ReadHex(CustomBrightBlackBox.Text, theme.BrightBlack);
        theme.BrightRed = ReadHex(CustomBrightRedBox.Text, theme.BrightRed);
        theme.BrightGreen = ReadHex(CustomBrightGreenBox.Text, theme.BrightGreen);
        theme.BrightYellow = ReadHex(CustomBrightYellowBox.Text, theme.BrightYellow);
        theme.BrightBlue = ReadHex(CustomBrightBlueBox.Text, theme.BrightBlue);
        theme.BrightMagenta = ReadHex(CustomBrightMagentaBox.Text, theme.BrightMagenta);
        theme.BrightCyan = ReadHex(CustomBrightCyanBox.Text, theme.BrightCyan);
        theme.BrightWhite = ReadHex(CustomBrightWhiteBox.Text, theme.BrightWhite);
        theme.FontFamily = CustomFontCombo.SelectedItem is ComboBoxItem { Tag: string font } ? font : theme.FontFamily;
        theme.FontSize = CustomFontSizeCombo.SelectedItem is ComboBoxItem { Tag: string size } && double.TryParse(size, out var parsed)
            ? parsed
            : theme.FontSize;
        return theme;
    }

    private void CustomTheme_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        if (SelectedSessionTheme() != TerminalThemeMode.Custom) return;
        TerminalTheme.PreviewCustom(ReadCustomTheme());
        RefreshColorSwatches();
        RefreshTerminalPreview();
    }

    private void PickBackground_Click(object sender, RoutedEventArgs e) => PickColor(CustomBackgroundBox);

    private void PickForeground_Click(object sender, RoutedEventArgs e) => PickColor(CustomForegroundBox);

    private void PickBoldForeground_Click(object sender, RoutedEventArgs e) => PickColor(CustomBoldForegroundBox);

    private void PickColor(TextBox box)
    {
        var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true };
        if (CustomSessionTheme.TryNormalize(box.Text, out var hex))
        {
            var color = (Color)ColorConverter.ConvertFromString(hex)!;
            dialog.Color = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
        }
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        box.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        RefreshColorSwatches();
    }

    private void RefreshColorSwatches()
    {
        PaintSwatch(BackgroundSwatch, CustomBackgroundBox.Text, "#10243A");
        PaintSwatch(ForegroundSwatch, CustomForegroundBox.Text, "#F4F7FB");
        PaintSwatch(BoldForegroundSwatch, CustomBoldForegroundBox.Text, "#FFFFFF");
    }

    private static void PaintSwatch(Button swatch, string? text, string fallback)
    {
        var hex = CustomSessionTheme.TryNormalize(text, out var normalized) ? normalized : fallback;
        swatch.Tag = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
    }

    private static string ReadHex(string? text, string fallback) =>
        CustomSessionTheme.TryNormalize(text, out var hex) ? hex : fallback;

    private static void SelectCombo(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        combo.SelectedIndex = 0;
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
    }

    private void Privacy_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
    }

    private void LoadHighlights()
    {
        HighlightProfileCombo.Items.Clear();
        if (_store is null)
        {
            HighlightSummaryText.Text = "하이라이트 저장소를 열 수 없습니다.";
            SetHighlightButtons(false);
            return;
        }

        HighlightProfileLoader.EnsureOriginals(_store);
        foreach (var profile in _store.ListHighlightProfiles())
            HighlightProfileCombo.Items.Add(new HighlightProfileChoice(profile.Id, profile.Name));

        LoadUserRules();
        var selected = HighlightProfileCombo.Items.OfType<HighlightProfileChoice>()
            .FirstOrDefault(item => item.Id == _originalHighlightId)
            ?? HighlightProfileCombo.Items.OfType<HighlightProfileChoice>().FirstOrDefault();
        HighlightProfileCombo.SelectedItem = selected;
        ShowHighlightSelection();
    }

    private void LoadUserRules()
    {
        _userRules.Clear();
        if (_store is null) return;
        if (_store.ListHighlightProfiles().Any(p => p.Id == HighlightProfiles.UserProfileId))
            _userRules.AddRange(_store.LoadHighlightProfile(HighlightProfiles.UserProfileId).Rules);
    }

    private void HighlightProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => ShowHighlightSelection();

    private void ShowHighlightSelection()
    {
        if (_store is null || HighlightProfileCombo.SelectedItem is not HighlightProfileChoice choice)
        {
            HighlightRuleList.ItemsSource = null;
            SetHighlightButtons(false);
            return;
        }

        _editingUserRules = choice.Id == HighlightProfiles.UserProfileId;
        if (_editingUserRules)
        {
            HighlightSummaryText.Text = "사용자 지정  규칙 " + _userRules.Count + "개";
            _highlightColors = "";
            HighlightRuleList.ItemsSource = _userRules.Select(rule => HighlightRuleRow.From(rule, "")).ToList();
            SetHighlightButtons(true);
            DuplicateHighlightRuleButton.IsEnabled = _userRules.Count > 0;
            return;
        }

        var profile = _store.LoadHighlightProfile(choice.Id);
        _highlightColors = profile.Colors;
        HighlightSummaryText.Text = profile.Name + "  규칙 " + profile.Rules.Count + "개  미리 정의된 하이라이트";
        HighlightRuleList.ItemsSource = profile.Rules.Select(rule => HighlightRuleRow.From(rule, profile.Colors)).ToList();
        SetHighlightButtons(false);
        DuplicateHighlightRuleButton.IsEnabled = profile.Rules.Count > 0;
    }

    private void SetHighlightButtons(bool enabled)
    {
        AddHighlightRuleButton.IsEnabled = enabled;
        EditHighlightRuleButton.IsEnabled = enabled;
        DeleteHighlightRuleButton.IsEnabled = enabled;
        DuplicateHighlightRuleButton.IsEnabled = enabled;
    }

    private void AddHighlightRule_Click(object sender, RoutedEventArgs e)
    {
        if (!_editingUserRules) return;
        var dialog = new HighlightRuleWindow(null, _userRules.Count + 1) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Rule is null) return;
        _userRules.Add(dialog.Rule);
        ShowHighlightSelection();
    }

    private void EditHighlightRule_Click(object sender, RoutedEventArgs e)
    {
        if (!_editingUserRules) return;
        if (HighlightRuleList.SelectedItem is not HighlightRuleRow row) return;
        var current = _userRules.FirstOrDefault(rule => rule.Number == row.Number);
        if (current is null) return;
        var dialog = new HighlightRuleWindow(current, current.Number) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Rule is null) return;
        var index = _userRules.FindIndex(rule => rule.Number == current.Number);
        if (index >= 0) _userRules[index] = dialog.Rule;
        ShowHighlightSelection();
    }

    private void DuplicateHighlightRule_Click(object sender, RoutedEventArgs e)
    {
        var source = SelectedHighlightRule();
        if (source is null) return;
        var copy = CloneRule(source, _userRules.Count + 1, _highlightColors);
        _userRules.Add(copy);
        var userChoice = HighlightProfileCombo.Items.OfType<HighlightProfileChoice>()
            .FirstOrDefault(item => item.Id == HighlightProfiles.UserProfileId);
        if (userChoice is not null)
            HighlightProfileCombo.SelectedItem = userChoice;
        else
            ShowHighlightSelection();
        HighlightRuleList.SelectedItem = HighlightRuleList.Items.OfType<HighlightRuleRow>()
            .FirstOrDefault(row => row.Number == copy.Number);
    }

    private HighlightRule? SelectedHighlightRule()
    {
        if (HighlightRuleList.SelectedItem is not HighlightRuleRow row) return null;
        if (_editingUserRules)
            return _userRules.FirstOrDefault(rule => rule.Number == row.Number);
        if (_store is null || HighlightProfileCombo.SelectedItem is not HighlightProfileChoice choice)
            return null;
        return _store.LoadHighlightProfile(choice.Id).Rules.FirstOrDefault(rule => rule.Number == row.Number);
    }

    private static HighlightRule CloneRule(HighlightRule rule, int number, string colors) => new()
    {
        Number = number,
        Keyword = rule.Keyword,
        Description = rule.Description,
        Enable = rule.Enable,
        UseRegex = rule.UseRegex,
        CaseSens = rule.CaseSens,
        TermBackColor = rule.TermBackColor,
        TextColorIndex = HighlightEngine.ResolveColor(rule.TextColorIndex, colors),
        BackColorIndex = rule.BackColorIndex,
        Bold = rule.Bold,
        Italic = rule.Italic,
        Underline = rule.Underline,
        Strikeout = rule.Strikeout
    };

    private void DeleteHighlightRule_Click(object sender, RoutedEventArgs e)
    {
        if (!_editingUserRules) return;
        if (HighlightRuleList.SelectedItem is not HighlightRuleRow row) return;
        _userRules.RemoveAll(rule => rule.Number == row.Number);
        for (var i = 0; i < _userRules.Count; i++)
        {
            var rule = _userRules[i];
            _userRules[i] = new HighlightRule
            {
                Number = i + 1,
                Keyword = rule.Keyword,
                Description = rule.Description,
                Enable = rule.Enable,
                UseRegex = rule.UseRegex,
                CaseSens = rule.CaseSens,
                TermBackColor = rule.TermBackColor,
                TextColorIndex = rule.TextColorIndex,
                BackColorIndex = rule.BackColorIndex,
                Bold = rule.Bold,
                Italic = rule.Italic,
                Underline = rule.Underline,
                Strikeout = rule.Strikeout
            };
        }
        ShowHighlightSelection();
    }

    private void SaveHighlights()
    {
        if (_store is null) return;
        HighlightProfileLoader.EnsureOriginals(_store);
        _store.SaveHighlightProfile(HighlightProfiles.UserCustom(_userRules));
        if (HighlightProfileCombo.SelectedItem is HighlightProfileChoice choice)
            HighlightProfileLoader.SaveActiveId(choice.Id);
    }

    private sealed record HighlightProfileChoice(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed class HighlightRuleRow
    {
        public int Number { get; init; }
        public string Title { get; init; } = "";
        public Brush Swatch { get; init; } = Brushes.Transparent;
        public override string ToString() => Title;

        public static HighlightRuleRow From(HighlightRule rule, string colors)
        {
            var color = HighlightEngine.ResolveColor(rule.TextColorIndex, colors);
            var flags = (rule.Enable == "1" ? "사용" : "끔") +
                        (rule.UseRegex == "1" ? "  정규식" : "") +
                        (rule.CaseSens == "1" ? "  대소문자" : "");
            var brush = Brushes.Transparent;
            if (HighlightEngine.TryHexColor(color, out var hex))
            {
                brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
                brush.Freeze();
            }
            return new HighlightRuleRow
            {
                Number = rule.Number,
                Title = rule.Number + "  " + rule.Keyword + "  " + color + "  " + flags,
                Swatch = brush
            };
        }
    }
}
