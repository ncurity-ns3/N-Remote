using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

internal sealed class RemoteFolderWindow : Window
{
    private readonly SftpSession _sftp;
    private readonly TextBlock _pathLabel;
    private readonly WrapPanel _crumbs;
    private readonly ListBox _list;
    private readonly TextBlock _error;
    private string _current;
    private bool _ready;

    public string? SelectedPath { get; private set; }

    public RemoteFolderWindow(SftpSession sftp, string start)
    {
        _sftp = sftp;
        _current = string.IsNullOrWhiteSpace(start) ? "/" : start;
        Title = "원격 폴더 선택";
        Width = 520;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)Application.Current.FindResource("UiPanelBrush");
        System.Windows.Automation.AutomationProperties.SetName(this, "원격 폴더 선택");

        _pathLabel = new TextBlock
        {
            Text = "현재 경로",
            Margin = new Thickness(12, 12, 12, 4),
            Foreground = (Brush)Application.Current.FindResource("UiMutedBrush")
        };
        _crumbs = new WrapPanel { Margin = new Thickness(12, 0, 12, 8) };
        System.Windows.Automation.AutomationProperties.SetName(_crumbs, "원격 경로");
        _list = new ListBox { Margin = new Thickness(12, 0, 12, 8) };
        System.Windows.Automation.AutomationProperties.SetName(_list, "원격 폴더 목록");
        _list.MouseDoubleClick += async (_, _) => await OpenSelectedAsync();
        _error = new TextBlock
        {
            Margin = new Thickness(12, 0, 12, 6),
            Foreground = (Brush)Application.Current.FindResource("UiTextBrush"),
            TextWrapping = TextWrapping.Wrap
        };

        var up = new Button { Content = "위로", Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Content = "이 폴더 선택", Width = 110, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "취소", Width = 80, IsCancel = true };
        System.Windows.Automation.AutomationProperties.SetName(up, "위로");
        System.Windows.Automation.AutomationProperties.SetName(ok, "이 폴더 선택");
        System.Windows.Automation.AutomationProperties.SetName(cancel, "취소");
        up.Click += async (_, _) => await GoAsync(SftpSession.Parent(_current));
        ok.Click += (_, _) =>
        {
            SelectedPath = _current;
            DialogResult = true;
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12)
        };
        buttons.Children.Add(up);
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var top = new StackPanel();
        top.Children.Add(_pathLabel);
        top.Children.Add(_crumbs);
        top.Children.Add(_error);

        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(top);
        panel.Children.Add(buttons);
        panel.Children.Add(_list);
        Content = panel;
        Loaded += async (_, _) => await LoadStartAsync();
    }

    private async Task LoadStartAsync()
    {
        try
        {
            var resolved = await _sftp.RealPathAsync(_current);
            if (!string.IsNullOrWhiteSpace(resolved)) _current = resolved;
            await ReloadAsync();
            _ready = true;
        }
        catch (Exception ex)
        {
            _error.Text = "원격 폴더를 열지 못했습니다: " + ex.Message;
        }
    }

    private async Task ReloadAsync()
    {
        _error.Text = "";
        BuildCrumbs();
        var entries = await _sftp.ListAsync(_current);
        var items = new List<FolderItem>();
        if (!string.Equals(_current, "/", StringComparison.Ordinal) && SftpSession.Parent(_current) != _current)
            items.Add(new FolderItem("..", SftpSession.Parent(_current), true));
        foreach (var entry in entries.Where(item => item.IsDirectory))
        {
            var name = SftpSession.LeafName(entry.Name);
            items.Add(new FolderItem(name, SftpSession.Combine(_current, name), false));
        }
        _list.ItemsSource = items;
        _list.DisplayMemberPath = nameof(FolderItem.Name);
    }

    private void BuildCrumbs()
    {
        _crumbs.Children.Clear();
        var segments = SftpSession.Segments(_current);
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (i > 0)
            {
                _crumbs.Children.Add(new TextBlock
                {
                    Text = "/",
                    Margin = new Thickness(2, 4, 2, 0),
                    Foreground = (Brush)Application.Current.FindResource("UiMutedBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            var button = new Button
            {
                Content = segment.Label,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 0, 4),
                Tag = segment.Path
            };
            System.Windows.Automation.AutomationProperties.SetName(button, "경로 " + segment.Path);
            button.Click += async (_, _) =>
            {
                if (button.Tag is string path) await GoAsync(path);
            };
            _crumbs.Children.Add(button);
        }
    }

    private async Task OpenSelectedAsync()
    {
        if (!_ready || _list.SelectedItem is not FolderItem item) return;
        await GoAsync(item.Path);
    }

    private async Task GoAsync(string path)
    {
        try
        {
            var resolved = await _sftp.RealPathAsync(path);
            _current = string.IsNullOrWhiteSpace(resolved) ? path : resolved;
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            _error.Text = "원격 폴더를 열지 못했습니다: " + ex.Message;
        }
    }

    private sealed record FolderItem(string Name, string Path, bool IsParent)
    {
        public override string ToString() => Name;
    }
}
