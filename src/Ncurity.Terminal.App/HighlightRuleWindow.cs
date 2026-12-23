using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

internal sealed class HighlightRuleWindow : Window
{
    private readonly TextBox _keywordBox;
    private readonly TextBox _descriptionBox;
    private readonly TextBox _colorBox;
    private readonly CheckBox _enableBox;
    private readonly CheckBox _regexBox;
    private readonly CheckBox _caseBox;
    private readonly TextBlock _error;
    private readonly int _number;

    public HighlightRule? Rule { get; private set; }

    public HighlightRuleWindow(HighlightRule? existing, int number)
    {
        _number = existing?.Number ?? number;
        Title = existing is null ? "하이라이트 규칙 추가" : "하이라이트 규칙 편집";
        Width = 420;
        Height = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (Brush)Application.Current.FindResource("UiPanelBrush");
        System.Windows.Automation.AutomationProperties.SetName(this, Title);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(Label("키워드"));
        _keywordBox = Field(existing?.Keyword ?? "");
        System.Windows.Automation.AutomationProperties.SetName(_keywordBox, "하이라이트 키워드");
        panel.Children.Add(_keywordBox);

        panel.Children.Add(Label("설명"));
        _descriptionBox = Field(existing?.Description ?? "");
        System.Windows.Automation.AutomationProperties.SetName(_descriptionBox, "하이라이트 설명");
        panel.Children.Add(_descriptionBox);

        panel.Children.Add(Label("색"));
        var colorRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var pick = new Button { Content = "색 고르기", Width = 88, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(pick, "하이라이트 색 고르기");
        pick.Click += (_, _) => PickColor();
        DockPanel.SetDock(pick, Dock.Right);
        _colorBox = Field(HighlightEngine.TryHexColor(existing?.TextColorIndex, out var hex) ? hex : "#55FFFF");
        _colorBox.Margin = new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(_colorBox, "하이라이트 색");
        colorRow.Children.Add(pick);
        colorRow.Children.Add(_colorBox);
        panel.Children.Add(colorRow);

        _enableBox = Check("사용", existing is null || existing.Enable == "1", "하이라이트 사용");
        _regexBox = Check("정규식", existing?.UseRegex == "1", "하이라이트 정규식");
        _caseBox = Check("대소문자 구분", existing?.CaseSens == "1", "하이라이트 대소문자");
        panel.Children.Add(_enableBox);
        panel.Children.Add(_regexBox);
        panel.Children.Add(_caseBox);

        _error = new TextBlock
        {
            Foreground = (Brush)Application.Current.FindResource("UiTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 8)
        };
        panel.Children.Add(_error);

        var ok = new Button
        {
            Width = 80,
            Margin = new Thickness(0, 0, 8, 0),
            IsDefault = true,
            Foreground = (Brush)Application.Current.FindResource("UiTextBrush"),
            Background = (Brush)Application.Current.FindResource("UiElevatedBrush"),
            Content = new TextBlock { Text = "확인", Foreground = (Brush)Application.Current.FindResource("UiTextBrush") }
        };
        var cancel = new Button
        {
            Width = 80,
            IsCancel = true,
            Foreground = (Brush)Application.Current.FindResource("UiTextBrush"),
            Background = (Brush)Application.Current.FindResource("UiElevatedBrush"),
            Content = new TextBlock { Text = "취소", Foreground = (Brush)Application.Current.FindResource("UiTextBrush") }
        };
        System.Windows.Automation.AutomationProperties.SetName(ok, "하이라이트 규칙 확인");
        System.Windows.Automation.AutomationProperties.SetName(cancel, "하이라이트 규칙 취소");
        ok.Click += (_, _) => Accept();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => _keywordBox.Focus();
    }

    private void Accept()
    {
        var keyword = _keywordBox.Text;
        if (string.IsNullOrWhiteSpace(keyword))
        {
            _error.Text = "키워드를 입력하십시오.";
            return;
        }
        if (!HighlightEngine.TryHexColor(_colorBox.Text, out var hex))
        {
            _error.Text = "색은 #RRGGBB 형식으로 입력하십시오.";
            return;
        }

        Rule = new HighlightRule
        {
            Number = _number,
            Keyword = keyword,
            Description = _descriptionBox.Text ?? "",
            Enable = _enableBox.IsChecked == true ? "1" : "0",
            UseRegex = _regexBox.IsChecked == true ? "1" : "0",
            CaseSens = _caseBox.IsChecked == true ? "1" : "0",
            TermBackColor = "1",
            TextColorIndex = hex,
            BackColorIndex = "0",
            Bold = "0",
            Italic = "0",
            Underline = "0",
            Strikeout = "0"
        };
        DialogResult = true;
    }

    private void PickColor()
    {
        var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true };
        if (HighlightEngine.TryHexColor(_colorBox.Text, out var hex))
        {
            var color = (Color)ColorConverter.ConvertFromString(hex)!;
            dialog.Color = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
        }
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        _colorBox.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 0, 0, 4),
        Foreground = (Brush)Application.Current.FindResource("UiTextBrush")
    };

    private static TextBox Field(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 0, 0, 8)
    };

    private static CheckBox Check(string text, bool value, string automationName)
    {
        var box = new CheckBox
        {
            Content = text,
            IsChecked = value,
            Margin = new Thickness(0, 0, 0, 6),
            Foreground = (Brush)Application.Current.FindResource("UiTextBrush")
        };
        System.Windows.Automation.AutomationProperties.SetName(box, automationName);
        return box;
    }
}
