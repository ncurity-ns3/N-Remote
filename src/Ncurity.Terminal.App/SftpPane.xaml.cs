using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ncurity.Terminal;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

public partial class SftpPane : UserControl
{
    private readonly SftpSession _sftp;
    private readonly SessionProfile _profile;
    private readonly SshShellConnection? _ssh;
    private string _localPath;
    private string _remotePath = ".";
    private Point _dragStart;
    private FileItem? _dragItem;
    private bool _dragMoved;

    public event EventHandler? BackToTerminalRequested;
    public bool ShowTerminalBackButton
    {
        get => true;
        set { }
    }

    public SftpPane(SftpSession sftp, string localPath, bool allowBackToTerminal, SessionProfile profile, SshShellConnection? ssh = null)
    {
        InitializeComponent();
        _sftp = sftp;
        _profile = profile;
        _ssh = ssh;
        _localPath = localPath;
        SessionIdentityText.Text = profile.Name + "    " + profile.Username + "@" + profile.Host + ":" + profile.Port;
        Loaded += async (_, _) => await RefreshAsync();
        ApplySessionPalette(TerminalTheme.PaletteForSession(profile.Theme));
        if (!allowBackToTerminal)
        {
            // Keep the button but it still returns to the start/terminal surface of this session.
        }
    }

    internal void ApplySessionPalette(TerminalPalette palette)
    {
        var background = new System.Windows.Media.SolidColorBrush(palette.BackgroundColor);
        var foreground = new System.Windows.Media.SolidColorBrush(palette.ForegroundColor);
        Background = background;
        SessionIdentityText.Foreground = foreground;
    }

    public SftpSession Session => _sftp;

    private void BackToTerminal_Click(object sender, RoutedEventArgs e) => BackToTerminalRequested?.Invoke(this, EventArgs.Empty);

    private async void ScpUpload_Click(object sender, RoutedEventArgs e)
    {
        if (_ssh is null)
        {
            StatusText.Text = "SCP는 SSH 연결에서만 사용할 수 있습니다.";
            return;
        }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "SCP로 보낼 파일", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var remote = SftpSession.Combine(_remotePath, Path.GetFileName(dialog.FileName));
            await ScpTransfer.UploadAsync(_ssh, dialog.FileName, remote);
            StatusText.Text = "SCP로 보냈습니다: " + Path.GetFileName(dialog.FileName);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "SCP 보내기 실패: " + ex.Message;
        }
    }

    private async void ScpDownload_Click(object sender, RoutedEventArgs e)
    {
        if (_ssh is null)
        {
            StatusText.Text = "SCP는 SSH 연결에서만 사용할 수 있습니다.";
            return;
        }
        if (RemoteList.SelectedItem is not FileItem { IsDirectory: false, IsRemote: true } item)
        {
            StatusText.Text = "받을 원격 파일을 선택하십시오.";
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "SCP로 받을 위치",
            FileName = Path.GetFileName(item.Path.TrimEnd('/'))
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            await ScpTransfer.DownloadAsync(_ssh, item.Path, dialog.FileName);
            StatusText.Text = "SCP로 받았습니다: " + Path.GetFileName(dialog.FileName);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "SCP 받기 실패: " + ex.Message;
        }
    }

    private async Task RefreshAsync()
    {
        try
        {
            var resolved = await _sftp.RealPathAsync(_remotePath);
            if (!string.IsNullOrWhiteSpace(resolved)) _remotePath = resolved;
        }
        catch
        {
        }

        if (!LocalPathBox.IsKeyboardFocused) LocalPathBox.Text = _localPath;
        if (!RemotePathBox.IsKeyboardFocused) RemotePathBox.Text = _remotePath;
        LocalList.ItemsSource = ListLocal(_localPath);
        var remote = new List<FileItem>();
        if (!string.IsNullOrWhiteSpace(_remotePath))
        {
            remote.Add(new FileItem
            {
                Name = "..",
                Path = SftpSession.Parent(_remotePath),
                IsDirectory = true,
                IsRemote = true
            });
        }
        remote.AddRange((await _sftp.ListAsync(_remotePath)).Select(e => new FileItem
        {
            Name = e.IsDirectory ? e.Name + "/" : e.Name,
            Path = e.Path,
            IsDirectory = e.IsDirectory,
            IsRemote = true
        }));
        RemoteList.ItemsSource = remote;
        StatusText.Text = "원격 경로 " + _remotePath + "  경로를 직접 입력한 뒤 Enter를 누르면 이동합니다.";
    }

    private async void LocalPathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await GoLocalAsync(LocalPathBox.Text);
    }

    private async void LocalPathBox_LostFocus(object sender, RoutedEventArgs e) => await GoLocalAsync(LocalPathBox.Text);

    private async void RemotePathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await GoRemoteAsync(RemotePathBox.Text);
    }

    private async void RemotePathBox_LostFocus(object sender, RoutedEventArgs e) => await GoRemoteAsync(RemotePathBox.Text);

    private async Task GoLocalAsync(string path)
    {
        var next = path.Trim();
        if (string.IsNullOrWhiteSpace(next) || string.Equals(next, _localPath, StringComparison.OrdinalIgnoreCase)) return;
        if (!Directory.Exists(next))
        {
            StatusText.Text = "로컬 경로를 찾지 못했습니다: " + next;
            LocalPathBox.Text = _localPath;
            return;
        }
        _localPath = next;
        await RefreshAsync();
    }

    private async Task GoRemoteAsync(string path)
    {
        var next = path.Trim();
        if (string.IsNullOrWhiteSpace(next) || string.Equals(next, _remotePath, StringComparison.Ordinal)) return;
        try
        {
            var resolved = await _sftp.RealPathAsync(next);
            _ = await _sftp.ListAsync(resolved);
            _remotePath = resolved;
            RemotePathBox.Text = resolved;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "원격 경로를 열지 못했습니다: " + ex.Message;
            RemotePathBox.Text = _remotePath;
        }
    }

    private static List<FileItem> ListLocal(string path)
    {
        var items = new List<FileItem>();
        var parent = Directory.GetParent(path);
        if (parent is not null)
            items.Add(new FileItem { Name = "..", Path = parent.FullName, IsDirectory = true, IsRemote = false });
        foreach (var dir in Directory.GetDirectories(path))
            items.Add(new FileItem { Name = Path.GetFileName(dir) + "/", Path = dir, IsDirectory = true, IsRemote = false });
        foreach (var file in Directory.GetFiles(path))
            items.Add(new FileItem { Name = Path.GetFileName(file), Path = file, IsDirectory = false, IsRemote = false });
        return items;
    }

    private async void LocalFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "로컬 폴더 선택",
            InitialDirectory = Directory.Exists(_localPath) ? _localPath : ""
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        _localPath = dialog.FolderName;
        await RefreshAsync();
    }

    private async void RemoteFolder_Click(object sender, RoutedEventArgs e)
    {
        var chosen = await PickRemoteFolderAsync(_remotePath);
        if (string.IsNullOrWhiteSpace(chosen)) return;
        _remotePath = chosen;
        await RefreshAsync();
    }

    private async Task<string?> PickRemoteFolderAsync(string start)
    {
        var current = start;
        var dialog = new Window
        {
            Title = "원격 폴더 선택",
            Width = 460,
            Height = 420,
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, "원격 폴더 선택");
        var pathText = new TextBlock { Margin = new Thickness(12, 12, 12, 6), TextWrapping = TextWrapping.Wrap };
        var list = new ListBox { Margin = new Thickness(12, 0, 12, 8) };
        var up = new Button { Content = "위로", Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Content = "이 폴더 선택", Width = 110, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "취소", Width = 80, IsCancel = true };
        string? result = null;

        async Task ReloadAsync()
        {
            pathText.Text = current;
            var entries = await _sftp.ListAsync(current);
            list.ItemsSource = entries.Where(item => item.IsDirectory).Select(item => item.Name).ToList();
        }

        up.Click += async (_, _) =>
        {
            current = SftpSession.Parent(current);
            await ReloadAsync();
        };
        list.MouseDoubleClick += async (_, _) =>
        {
            if (list.SelectedItem is not string name) return;
            current = SftpSession.Combine(current, name);
            await ReloadAsync();
        };
        ok.Click += (_, _) => { result = current; dialog.DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
        buttons.Children.Add(up);
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new DockPanel();
        DockPanel.SetDock(pathText, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(pathText);
        panel.Children.Add(buttons);
        panel.Children.Add(list);
        dialog.Content = panel;
        try
        {
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "원격 폴더를 열지 못했습니다: " + ex.Message;
            return null;
        }
        return dialog.ShowDialog() == true ? result : null;
    }

    private async void LocalUp_Click(object sender, RoutedEventArgs e)
    {
        var parent = Directory.GetParent(_localPath);
        if (parent is null) return;
        _localPath = parent.FullName;
        await RefreshAsync();
    }

    private async void RemoteUp_Click(object sender, RoutedEventArgs e)
    {
        _remotePath = SftpSession.Parent(_remotePath);
        await RefreshAsync();
    }

    private async void LocalList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => await OpenLocalFolderAsync();

    private async void RemoteList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => await OpenRemoteFolderAsync();

    private async void LocalList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragMoved)
        {
            _dragMoved = false;
            return;
        }
        await OpenLocalFolderAsync();
    }

    private async void RemoteList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragMoved)
        {
            _dragMoved = false;
            return;
        }
        await OpenRemoteFolderAsync();
    }

    private async Task OpenLocalFolderAsync()
    {
        if (LocalList.SelectedItem is FileItem { IsDirectory: true } item)
        {
            _localPath = item.Path;
            await RefreshAsync();
        }
    }

    private async Task OpenRemoteFolderAsync()
    {
        if (RemoteList.SelectedItem is FileItem { IsDirectory: true } item)
        {
            _remotePath = item.Path;
            await RefreshAsync();
        }
    }

    private void LocalList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => CaptureDragStart(LocalList, e);
    private void RemoteList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => CaptureDragStart(RemoteList, e);
    private void LocalList_PreviewMouseMove(object sender, MouseEventArgs e) => StartDrag(LocalList, e);
    private void RemoteList_PreviewMouseMove(object sender, MouseEventArgs e) => StartDrag(RemoteList, e);

    private void CaptureDragStart(ListBox list, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragItem = ItemFromPoint(list, e.GetPosition(list)) ?? list.SelectedItem as FileItem;
    }

    private void StartDrag(ListBox list, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < 6 && Math.Abs(pos.Y - _dragStart.Y) < 6) return;
        if (_dragItem is null || _dragItem.IsDirectory) return;
        var item = _dragItem;
        _dragItem = null;
        _dragMoved = true;
        DragDrop.DoDragDrop(list, item, DragDropEffects.Move);
    }

    private static FileItem? ItemFromPoint(ListBox list, Point point)
    {
        var element = list.InputHitTest(point) as DependencyObject;
        while (element is not null && element is not ListBoxItem)
            element = System.Windows.Media.VisualTreeHelper.GetParent(element);
        return (element as ListBoxItem)?.DataContext as FileItem;
    }

    private void List_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(FileItem)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private async void LocalList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(FileItem)) is not FileItem item) return;
        await MoveAsync(item, TargetDirectory(LocalList, e, _localPath), targetRemote: false);
    }

    private async void RemoteList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(FileItem)) is not FileItem item) return;
        await MoveAsync(item, TargetDirectory(RemoteList, e, _remotePath), targetRemote: true);
    }

    private static string TargetDirectory(ListBox list, DragEventArgs e, string current)
    {
        var element = list.InputHitTest(e.GetPosition(list)) as DependencyObject;
        while (element is not null && element is not ListBoxItem)
            element = System.Windows.Media.VisualTreeHelper.GetParent(element);
        if (element is ListBoxItem { DataContext: FileItem { IsDirectory: true } folder })
            return folder.Path;
        return current;
    }

    public async Task MoveAsync(FileItem item, string targetDir, bool targetRemote)
    {
        var fileName = Path.GetFileName(item.Path.TrimEnd('/'));
        try
        {
            if (!item.IsRemote && !targetRemote)
            {
                var dest = Path.Combine(targetDir, fileName);
                if (string.Equals(item.Path, dest, StringComparison.OrdinalIgnoreCase)) return;
                if (File.Exists(dest)) throw new InvalidOperationException("대상에 같은 이름의 파일이 있습니다.");
                File.Move(item.Path, dest);
            }
            else if (item.IsRemote && targetRemote)
            {
                var dest = SftpSession.Combine(targetDir, fileName);
                if (string.Equals(item.Path, dest, StringComparison.Ordinal)) return;
                if (await _sftp.ExistsAsync(dest)) throw new InvalidOperationException("대상에 같은 이름의 파일이 있습니다.");
                await _sftp.RenameAsync(item.Path, dest);
                if (await _sftp.ExistsAsync(item.Path) || !await _sftp.ExistsAsync(dest))
                    throw new InvalidOperationException("원격 이동이 끝나지 않았습니다.");
            }
            else if (!item.IsRemote && targetRemote)
            {
                var dest = SftpSession.Combine(targetDir, fileName);
                if (await _sftp.ExistsAsync(dest)) throw new InvalidOperationException("대상에 같은 이름의 파일이 있습니다.");
                await _sftp.UploadAsync(item.Path, dest);
                if (!await _sftp.ExistsAsync(dest))
                    throw new InvalidOperationException("원격에 파일이 도착하지 않아 원본을 지우지 않았습니다.");
                File.Delete(item.Path);
            }
            else
            {
                var dest = Path.Combine(targetDir, fileName);
                if (File.Exists(dest)) throw new InvalidOperationException("대상에 같은 이름의 파일이 있습니다.");
                await _sftp.DownloadAsync(item.Path, dest);
                if (!File.Exists(dest))
                    throw new InvalidOperationException("로컬에 파일이 도착하지 않아 원본을 지우지 않았습니다.");
                await _sftp.DeleteFileAsync(item.Path);
            }

            StatusText.Text = "이동했습니다: " + fileName;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "이동 실패: " + ex.Message;
        }
    }

    public sealed class FileItem
    {
        public required string Name { get; init; }
        public required string Path { get; init; }
        public bool IsDirectory { get; init; }
        public bool IsRemote { get; init; }
        public string Kind => IsDirectory ? "폴더" : "파일";
        public override string ToString() => Name;
    }
}
