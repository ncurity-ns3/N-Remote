using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

internal static class KeyboardInteractiveWindow
{
    public static IReadOnlyList<string>? Ask(Window owner, KeyboardInteractiveChallenge challenge)
    {
        var fieldCount = challenge.Fields.Count;
        var dialog = new Window
        {
            Title = string.IsNullOrWhiteSpace(challenge.Name) ? "추가 인증" : challenge.Name,
            Width = 440,
            Height = 210 + Math.Max(0, fieldCount - 1) * 62 + (string.IsNullOrWhiteSpace(challenge.Instruction) ? 0 : 36),
            MinHeight = 210,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)Application.Current.FindResource("UiPanelBrush"),
            ShowInTaskbar = false
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, "Keyboard Interactive");

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(challenge.Name) ? "서버가 추가 인증을 요청했습니다." : challenge.Name,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.FindResource("UiTextBrush"),
            Margin = new Thickness(0, 0, 0, 8)
        });

        var instruction = challenge.Instruction?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(instruction) && fieldCount == 0)
            instruction = "서버가 입력 없이 확인을 요청했습니다. 계속하려면 확인을 누르십시오.";
        if (!string.IsNullOrWhiteSpace(instruction))
        {
            panel.Children.Add(new TextBlock
            {
                Text = instruction,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
                Foreground = (Brush)Application.Current.FindResource("UiMutedBrush")
            });
        }

        var boxes = new List<Control>();
        foreach (var field in challenge.Fields)
        {
            panel.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(field.Prompt) ? "입력" : field.Prompt.Trim(),
                Margin = new Thickness(0, 6, 0, 4),
                Foreground = (Brush)Application.Current.FindResource("UiTextBrush")
            });
            if (field.Echo)
            {
                var box = new TextBox { MinHeight = 34 };
                System.Windows.Automation.AutomationProperties.SetName(box, "Keyboard Interactive 입력");
                panel.Children.Add(box);
                boxes.Add(box);
            }
            else
            {
                var box = new PasswordBox { MinHeight = 34, Padding = new Thickness(10, 6, 10, 6) };
                System.Windows.Automation.AutomationProperties.SetName(box, "Keyboard Interactive 비밀번호");
                panel.Children.Add(box);
                boxes.Add(box);
            }
        }

        IReadOnlyList<string>? result = null;
        var ok = new Button { Content = "확인", Style = (Style)Application.Current.FindResource("PrimaryButton"), MinWidth = 88, Margin = new Thickness(0, 16, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "취소", MinWidth = 88, Margin = new Thickness(0, 16, 0, 0), IsCancel = true };
        ok.Click += (_, _) =>
        {
            result = boxes.Select(box => box is PasswordBox password ? password.Password : ((TextBox)box).Text).ToList();
            dialog.DialogResult = true;
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        if (boxes.Count > 0) dialog.Loaded += (_, _) => boxes[0].Focus();
        else dialog.Loaded += (_, _) => ok.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }
}
