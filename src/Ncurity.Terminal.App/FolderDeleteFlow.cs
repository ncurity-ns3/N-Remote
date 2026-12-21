using System.Windows;
using System.Windows.Controls;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

internal sealed class FolderDeletePlan
{
    public required string Folder { get; init; }
    public string? MoveTo { get; init; }
    public bool DeleteSessions { get; init; }
    public IReadOnlyList<string> SessionIds { get; init; } = [];
}

internal static class FolderDeleteFlow
{
    public static FolderDeletePlan? Confirm(Window owner, SqliteTerminalStore store, string folder)
    {
        var name = SqliteTerminalStore.DisplayFolderName(folder);
        var sessions = store.ListSessionsInFolder(name);
        if (sessions.Count == 0)
        {
            var emptyAnswer = MessageBox.Show(
                owner,
                name + " 폴더를 삭제할까요?",
                "폴더 삭제",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (emptyAnswer != MessageBoxResult.Yes) return null;
            return new FolderDeletePlan { Folder = name };
        }

        var notice = MessageBox.Show(
            owner,
            name + " 폴더에 세션이 " + sessions.Count + "개 있습니다." + Environment.NewLine
            + "폴더를 삭제하려면 세션을 다른 폴더로 옮기거나 세션과 함께 삭제해야 합니다.",
            "폴더 삭제",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);
        if (notice != MessageBoxResult.OK) return null;

        var choice = AskSessionAction(owner, name, sessions.Count);
        if (choice == FolderSessionAction.Cancel) return null;
        if (choice == FolderSessionAction.Move)
        {
            var destination = AskDestination(owner, store, name);
            if (string.IsNullOrWhiteSpace(destination)) return null;
            var moveAnswer = MessageBox.Show(
                owner,
                name + " 폴더의 세션 " + sessions.Count + "개를 " + destination.Trim() + " 폴더로 옮긴 뒤 폴더를 삭제할까요?",
                "폴더 삭제",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (moveAnswer != MessageBoxResult.Yes) return null;
            return new FolderDeletePlan
            {
                Folder = name,
                MoveTo = destination.Trim(),
                SessionIds = sessions.Select(s => s.Id).ToList()
            };
        }

        var deleteAnswer = MessageBox.Show(
            owner,
            name + " 폴더와 세션 " + sessions.Count + "개를 함께 삭제할까요?",
            "폴더 삭제",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (deleteAnswer != MessageBoxResult.Yes) return null;
        return new FolderDeletePlan
        {
            Folder = name,
            DeleteSessions = true,
            SessionIds = sessions.Select(s => s.Id).ToList()
        };
    }

    private static FolderSessionAction AskSessionAction(Window owner, string folder, int count)
    {
        var dialog = new Window
        {
            Title = "폴더 삭제",
            Width = 420,
            Height = 200,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush")
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, "폴더 삭제 선택");
        var text = new TextBlock
        {
            Text = folder + " 폴더의 세션 " + count + "개를 어떻게 할까요?",
            Margin = new Thickness(16),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
        };
        var move = new Button { Content = "다른 폴더로 옮기기", Margin = new Thickness(0, 0, 8, 16), Padding = new Thickness(10, 4, 10, 4), IsDefault = true };
        var delete = new Button { Content = "세션과 함께 삭제", Margin = new Thickness(0, 0, 8, 16), Padding = new Thickness(10, 4, 10, 4) };
        var cancel = new Button { Content = "취소", Width = 80, Margin = new Thickness(0, 0, 16, 16), IsCancel = true };
        var result = FolderSessionAction.Cancel;
        move.Click += (_, _) => { result = FolderSessionAction.Move; dialog.DialogResult = true; };
        delete.Click += (_, _) => { result = FolderSessionAction.Delete; dialog.DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(move);
        buttons.Children.Add(delete);
        buttons.Children.Add(cancel);
        var panel = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(text);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : FolderSessionAction.Cancel;
    }

    private static string? AskDestination(Window owner, SqliteTerminalStore store, string folder)
    {
        var choices = store.ListFolders()
            .Where(name => !string.Equals(SqliteTerminalStore.DisplayFolderName(name), folder, StringComparison.CurrentCulture))
            .ToList();
        var initial = choices.FirstOrDefault() ?? (string.Equals(folder, "기본", StringComparison.CurrentCulture) ? "시험" : "기본");
        var dialog = new Window
        {
            Title = "세션 이동",
            Width = 380,
            Height = 180,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush")
        };
        var combo = new ComboBox { Margin = new Thickness(16, 8, 16, 8), IsEditable = true };
        System.Windows.Automation.AutomationProperties.SetName(combo, "대상 폴더");
        foreach (var choice in choices) combo.Items.Add(choice);
        combo.Text = initial;
        var label = new TextBlock
        {
            Text = "세션을 옮길 폴더",
            Margin = new Thickness(16, 16, 16, 0),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
        };
        var ok = new Button { Content = "이동", Width = 80, Margin = new Thickness(0, 0, 8, 16), IsDefault = true };
        var cancel = new Button { Content = "취소", Width = 80, Margin = new Thickness(0, 0, 16, 16), IsCancel = true };
        string? result = null;
        ok.Click += (_, _) => { result = combo.Text; dialog.DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new DockPanel();
        DockPanel.SetDock(label, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(label);
        panel.Children.Add(buttons);
        panel.Children.Add(combo);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : null;
    }

    private enum FolderSessionAction
    {
        Cancel,
        Move,
        Delete
    }
}
