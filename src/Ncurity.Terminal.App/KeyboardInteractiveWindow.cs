using System.Windows;
using System.Windows.Controls;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

internal static class KeyboardInteractiveWindow
{
    public static IReadOnlyList<string>? Ask(Window owner, KeyboardInteractiveChallenge challenge)
    {
        var dialog = new Window
        {
            Title = string.IsNullOrWhiteSpace(challenge.Name) ? "Keyboard Interactive" : challenge.Name,
            Width = 420,
            Height = 220 + Math.Max(0, challenge.Fields.Count - 1) * 56,
            MinHeight = 220,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush")
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, "Keyboard Interactive");

        var panel = new StackPanel { Margin = new Thickness(16) };
        if (!string.IsNullOrWhiteSpace(challenge.Instruction))
        {
            panel.Children.Add(new TextBlock
            {
                Text = challenge.Instruction,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
            });
        }

        var boxes = new List<Control>();
        foreach (var field in challenge.Fields)
        {
            panel.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(field.Prompt) ? "입력" : field.Prompt,
                Margin = new Thickness(0, 6, 0, 4),
                Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
            });
            if (field.Echo)
            {
                var box = new TextBox();
                System.Windows.Automation.AutomationProperties.SetName(box, "Keyboard Interactive 입력");
                panel.Children.Add(box);
                boxes.Add(box);
            }
            else
            {
                var box = new PasswordBox();
                System.Windows.Automation.AutomationProperties.SetName(box, "Keyboard Interactive 비밀번호");
                panel.Children.Add(box);
                boxes.Add(box);
            }
        }

        IReadOnlyList<string>? result = null;
        var ok = new Button { Content = "확인", Width = 80, Margin = new Thickness(0, 12, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "취소", Width = 80, Margin = new Thickness(0, 12, 0, 0), IsCancel = true };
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
        return dialog.ShowDialog() == true ? result : null;
    }
}
