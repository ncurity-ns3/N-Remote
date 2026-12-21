using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

public partial class SftpPane : UserControl
{
    private readonly SftpSession _sftp;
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

    public SftpPane(SftpSession sftp, string localPath, bool allowBackToTerminal)
    {
        InitializeComponent();
        _sftp = sftp;
        _localPath = localPath;
        Loaded += async (_, _) => await RefreshAsync();
        if (!allowBackToTerminal)
        {
            // Keep the button but it still returns to the start/terminal surface of this session.
        }
    }

    public SftpSession Session => _sftp;

    private void BackToTerminal_Click(object sender, RoutedEventArgs e) => BackToTerminalRequested?.Invoke(this, EventArgs.Empty);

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
        RemoteList.ItemsSource = (await _sftp.ListAsync(_remotePath)).Select(e => new FileItem
        {
            Name = e.IsDirectory ? e.Name + "/" : e.Name,
            Path = e.Path,
            IsDirectory = e.IsDirectory,
            IsRemote = true
        }).ToList();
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
        foreach (var dir in Directory.GetDirectories(path))
            items.Add(new FileItem { Name = Path.GetFileName(dir) + "/", Path = dir, IsDirectory = true, IsRemote = false });
        foreach (var file in Directory.GetFiles(path))
            items.Add(new FileItem { Name = Path.GetFileName(file), Path = file, IsDirectory = false, IsRemote = false });
        return items;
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
