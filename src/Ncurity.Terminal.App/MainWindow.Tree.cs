using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

public partial class MainWindow
{
    private Point _treeDragStart;
    private SessionTreeNode? _treeDragNode;

    private void SessionTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _treeDragStart = e.GetPosition(SessionTree);
        _treeDragNode = NodeFromSource(e.OriginalSource as DependencyObject);
    }

    private void SessionTree_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _treeDragNode is null) return;
        var position = e.GetPosition(SessionTree);
        if (Math.Abs(position.X - _treeDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _treeDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var node = _treeDragNode;
        _treeDragNode = null;
        try
        {
            DragDrop.DoDragDrop(SessionTree, node, DragDropEffects.Move);
        }
        finally
        {
            ClearDropIndicators();
        }
    }

    private void SessionTree_DragOver(object sender, DragEventArgs e)
    {
        var source = DragNode(e);
        var hover = NodeFromPoint(e) ?? NodeFromSource(e.OriginalSource as DependencyObject);
        var target = DropTarget(e);
        ShowDropIndicators(e, source, hover, IndicatorTarget(source, hover) ?? target);
        e.Effects = target is null ? DragDropEffects.None : DragDropEffects.Move;
        e.Handled = true;
    }

    private void SessionTree_DragLeave(object sender, DragEventArgs e)
    {
        var position = e.GetPosition(SessionTree);
        if (position.X < 0 || position.Y < 0 ||
            position.X > SessionTree.ActualWidth || position.Y > SessionTree.ActualHeight)
            ClearDropIndicators();
    }

    private void SessionTree_Drop(object sender, DragEventArgs e)
    {
        ClearDropIndicators();
        if (_store is null) return;
        var source = DragNode(e);
        var target = DropTarget(e);
        if (source is null || target is null) return;

        try
        {
            if (source.IsFolder)
            {
                var folders = _store.ListFolders().ToList();
                var from = folders.FindIndex(name => string.Equals(name, source.Title, StringComparison.CurrentCulture));
                var to = folders.FindIndex(name => string.Equals(name, target.Title, StringComparison.CurrentCulture));
                if (from < 0 || to < 0 || from == to) return;
                _store.MoveFolder(source.Title, to);
                ReloadSessions();
                StatusText.Text = "폴더 순서를 바꿨습니다: " + string.Join(", ", _store.ListFolders());
                WriteEvidence("folder-order.txt", string.Join(",", _store.ListFolders()));
                return;
            }

            if (source.Session is null) return;
            var destination = SqliteTerminalStore.DisplayFolderName(target.Title);
            var current = SqliteTerminalStore.DisplayFolderName(source.Session.Folder);
            if (string.Equals(destination, current, StringComparison.CurrentCulture)) return;
            _store.MoveSessionToFolder(source.Session.Id, destination);
            ReloadSessions(source.Session.Id);
            StatusText.Text = "세션을 옮겼습니다: " + destination;
            WriteEvidence("session-drop.txt", source.Session.Name + " -> " + destination);
        }
        catch (Exception ex)
        {
            StatusText.Text = source.IsFolder
                ? "폴더 순서를 바꾸지 못했습니다: " + ex.Message
                : "세션을 옮기지 못했습니다: " + ex.Message;
        }
    }

    private void FolderMoveUp_Click(object sender, RoutedEventArgs e) => MoveSelectedFolder(-1);

    private void FolderMoveDown_Click(object sender, RoutedEventArgs e) => MoveSelectedFolder(1);

    private void MoveSelectedFolder(int delta)
    {
        if (_store is null) return;
        var folder = SelectedFolderName();
        if (folder is null || _selectedNode?.IsFolder != true)
        {
            StatusText.Text = "순서를 바꿀 폴더를 선택하십시오.";
            return;
        }

        var folders = _store.ListFolders().ToList();
        var index = folders.FindIndex(name => string.Equals(name, folder, StringComparison.CurrentCulture));
        if (index < 0) return;
        var next = index + delta;
        if (next < 0 || next >= folders.Count) return;
        try
        {
            _store.MoveFolder(folder, next);
            ReloadSessions();
            StatusText.Text = "폴더 순서를 바꿨습니다: " + string.Join(", ", _store.ListFolders());
            WriteEvidence("folder-order.txt", string.Join(",", _store.ListFolders()));
        }
        catch (Exception ex)
        {
            StatusText.Text = "폴더 순서를 바꾸지 못했습니다: " + ex.Message;
        }
    }

    private void ShowDropIndicators(DragEventArgs e, SessionTreeNode? source, SessionTreeNode? hover, SessionTreeNode? target)
    {
        ClearDropIndicators();
        if (source is null || target is null) return;

        target.IsDropTarget = true;
        if (source.IsFolder)
        {
            var folders = SessionTree.Items.OfType<SessionTreeNode>().Where(item => item.IsFolder).ToList();
            var from = folders.FindIndex(item => string.Equals(item.Title, source.Title, StringComparison.CurrentCulture));
            var to = folders.FindIndex(item => string.Equals(item.Title, target.Title, StringComparison.CurrentCulture));
            if (from < 0 || to < 0 || from == to) return;
            if (from < to) target.ShowInsertAfter = true;
            else target.ShowInsertBefore = true;
            return;
        }

        if (hover is null || hover.IsFolder)
        {
            target.ShowInsertInto = true;
            return;
        }

        var item = ContainerFromNode(hover);
        if (item is null)
        {
            target.ShowInsertInto = true;
            return;
        }

        var position = e.GetPosition(item);
        var children = target.Children;
        var index = children.IndexOf(hover);
        if (position.Y < item.ActualHeight / 2)
        {
            if (index <= 0) target.ShowInsertInto = true;
            else hover.ShowInsertBefore = true;
        }
        else
        {
            hover.ShowInsertAfter = true;
        }
    }

    private void ClearDropIndicators()
    {
        foreach (var folder in SessionTree.Items.OfType<SessionTreeNode>())
        {
            folder.IsDropTarget = false;
            folder.ShowInsertBefore = false;
            folder.ShowInsertAfter = false;
            folder.ShowInsertInto = false;
            foreach (var child in folder.Children)
            {
                child.IsDropTarget = false;
                child.ShowInsertBefore = false;
                child.ShowInsertAfter = false;
                child.ShowInsertInto = false;
            }
        }
    }

    private TreeViewItem? ContainerFromNode(SessionTreeNode node)
    {
        if (node.IsFolder)
            return SessionTree.ItemContainerGenerator.ContainerFromItem(node) as TreeViewItem;

        foreach (var folder in SessionTree.Items.OfType<SessionTreeNode>())
        {
            var folderItem = SessionTree.ItemContainerGenerator.ContainerFromItem(folder) as TreeViewItem;
            if (folderItem is null) continue;
            if (folderItem.ItemContainerGenerator.ContainerFromItem(node) is TreeViewItem child)
                return child;
        }

        return null;
    }

    private SessionTreeNode? IndicatorTarget(SessionTreeNode? source, SessionTreeNode? hover)
    {
        if (source is null || hover is null) return null;
        if (source.IsFolder)
        {
            var folder = hover.IsFolder ? hover : FolderNodeFor(hover);
            return folder is { IsFolder: true } && !string.Equals(folder.Title, source.Title, StringComparison.CurrentCulture)
                ? folder
                : null;
        }

        if (source.Session is null) return null;
        var destination = hover.IsFolder ? hover : FolderNodeFor(hover);
        return destination is { IsFolder: true } ? destination : null;
    }

    private SessionTreeNode? DropTarget(DragEventArgs e)
    {
        var source = DragNode(e);
        var node = NodeFromPoint(e) ?? NodeFromSource(e.OriginalSource as DependencyObject);
        if (source is null || node is null) return null;
        if (source.IsFolder)
        {
            var folder = node.IsFolder ? node : FolderNodeFor(node);
            return folder is { IsFolder: true } && !string.Equals(folder.Title, source.Title, StringComparison.CurrentCulture)
                ? folder
                : null;
        }

        if (source.Session is null) return null;
        var destination = node.IsFolder ? node : FolderNodeFor(node);
        if (destination is not { IsFolder: true }) return null;
        var current = SqliteTerminalStore.DisplayFolderName(source.Session.Folder);
        return string.Equals(destination.Title, current, StringComparison.CurrentCulture) ? null : destination;
    }

    private SessionTreeNode? FolderNodeFor(SessionTreeNode node)
    {
        if (node.IsFolder) return node;
        var folder = SqliteTerminalStore.DisplayFolderName(node.Session?.Folder);
        return SessionTree.Items.OfType<SessionTreeNode>()
            .FirstOrDefault(item => item.IsFolder && string.Equals(item.Title, folder, StringComparison.CurrentCulture));
    }

    private static SessionTreeNode? DragNode(DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(SessionTreeNode)))
            return e.Data.GetData(typeof(SessionTreeNode)) as SessionTreeNode;
        return e.Data.GetData(typeof(SessionTreeNode).FullName ?? nameof(SessionTreeNode)) as SessionTreeNode;
    }

    private SessionTreeNode? NodeFromPoint(DragEventArgs e)
    {
        var point = e.GetPosition(SessionTree);
        var hit = SessionTree.InputHitTest(point) as DependencyObject;
        return NodeFromSource(hit);
    }

    private static SessionTreeNode? NodeFromSource(DependencyObject? source)
    {
        while (source is not null && source is not TreeViewItem)
            source = VisualTreeHelper.GetParent(source);
        return (source as TreeViewItem)?.DataContext as SessionTreeNode;
    }
}
