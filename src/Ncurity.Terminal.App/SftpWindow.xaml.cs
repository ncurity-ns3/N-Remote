using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

public partial class SftpWindow : Window
{
    private readonly SftpSession _sftp;
    private string _localPath;
    private string _remotePath = ".";
    private Point _dragStart;
    private FileItem? _dragItem;

    public SftpWindow(SftpSession sftp, string localPath)
    {
        InitializeComponent();
        _sftp = sftp;
        _localPath = localPath;
        Loaded += async (_, _) => await RefreshAsync();
        Closed += async (_, _) => await _sftp.DisposeAsync();
    }

    private async Task RefreshAsync()
    {
        LocalPathText.Text = _localPath;
        RemotePathText.Text = _remotePath;
        LocalList.ItemsSource = ListLocal(_localPath);
        RemoteList.ItemsSource = (await _sftp.ListAsync(_remotePath)).Select(e => new FileItem
        {
            Name = e.IsDirectory ? e.Name + "/" : e.Name,
            Path = e.Path,
            IsDirectory = e.IsDirectory,
            IsRemote = true
        }).ToList();
        StatusText.Text = "드래그하면 이동합니다.";
    }

    private static List<FileItem> ListLocal(string path)
    {
        var items = new List<FileItem>();
        foreach (var dir in Directory.GetDirectories(path))
        {
            items.Add(new FileItem { Name = Path.GetFileName(dir) + "/", Path = dir, IsDirectory = true, IsRemote = false });
        }
        foreach (var file in Directory.GetFiles(path))
        {
            items.Add(new FileItem { Name = Path.GetFileName(file), Path = file, IsDirectory = false, IsRemote = false });
        }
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

    private async void LocalList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LocalList.SelectedItem is FileItem { IsDirectory: true } item)
        {
            _localPath = item.Path;
            await RefreshAsync();
        }
    }

    private async void RemoteList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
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
        var targetDir = TargetDirectory(LocalList, e, _localPath, remote: false);
        await MoveAsync(item, targetDir, targetRemote: false);
    }

    private async void RemoteList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(FileItem)) is not FileItem item) return;
        var targetDir = TargetDirectory(RemoteList, e, _remotePath, remote: true);
        await MoveAsync(item, targetDir, targetRemote: true);
    }

    private static string TargetDirectory(ListBox list, DragEventArgs e, string current, bool remote)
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
                if (File.Exists(item.Path))
                    throw new InvalidOperationException("원격 전송은 끝났지만 로컬 원본을 지우지 못했습니다.");
            }
            else
            {
                var dest = Path.Combine(targetDir, fileName);
                if (File.Exists(dest)) throw new InvalidOperationException("대상에 같은 이름의 파일이 있습니다.");
                await _sftp.DownloadAsync(item.Path, dest);
                if (!File.Exists(dest))
                    throw new InvalidOperationException("로컬에 파일이 도착하지 않아 원본을 지우지 않았습니다.");
                await _sftp.DeleteFileAsync(item.Path);
                if (await _sftp.ExistsAsync(item.Path))
                    throw new InvalidOperationException("로컬 전송은 끝났지만 원격 원본을 지우지 못했습니다.");
            }

            StatusText.Text = "이동했습니다: " + fileName;
            WriteEvidence(item, targetDir, targetRemote, fileName);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "이동 실패: " + ex.Message;
        }
    }

    private static void WriteEvidence(FileItem item, string targetDir, bool targetRemote, string fileName)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.EvidenceDirectory);
            File.WriteAllText(
                Path.Combine(AppPaths.EvidenceDirectory, "sftp-move.txt"),
                $"from={(item.IsRemote ? "remote" : "local")}:{item.Path}{Environment.NewLine}to={(targetRemote ? "remote" : "local")}:{targetDir}/{fileName}{Environment.NewLine}mode=move");
        }
        catch
        {
        }
    }

    public sealed class FileItem
    {
        public required string Name { get; init; }
        public required string Path { get; init; }
        public bool IsDirectory { get; init; }
        public bool IsRemote { get; init; }
        public override string ToString() => Name;
    }
}
