using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace Ncurity.Terminal.App;

public partial class MainWindow
{
    private void EnsureLayout()
    {
        if (_layoutRoot is not null) return;
        var pane = CreatePane();
        pane.AddStartTab();
        _layoutRoot = new LeafNode { View = pane };
        _focusedPane = pane;
        RenderLayout();
    }

    private SessionPaneView CreatePane()
    {
        var pane = new SessionPaneView();
        pane.PaneFocused += (_, _) =>
        {
            _focusedPane = pane;
            _activeSession = pane.ActiveSession;
            RefreshLiveSessionUi();
        };
        pane.AddTabRequested += (_, _) => AddStartTab(pane);
        pane.TabActivated += async (_, tabId) => await ActivatePaneTabAsync(pane, tabId);
        pane.TabCloseRequested += async (_, tabId) => await ClosePaneTabAsync(pane, tabId);
        pane.UndockRequested += async (_, tabId) => await UndockTabAsync(pane, tabId);
        pane.CommandRequested += async (_, _) =>
        {
            _commandPane = pane;
            _focusedPane = pane;
            await RunStartCommandAsync();
        };
        pane.TabDropped += async (_, drop) => await DropTabAsync(pane, drop);
        pane.CloseAllRequested += async (_, _) => await ClosePaneAsync(pane);
        pane.SplitRequested += async (_, vertical) =>
        {
            _focusedPane = pane;
            await SplitFocusedAsync(vertical);
        };
        pane.TabDragStarted += (_, _) =>
        {
            foreach (var item in AllPanes()) item.SetDragShield(true);
            pane.ShowDropPreview(pane.PointToScreen(System.Windows.Input.Mouse.GetPosition(pane)));
        };
        pane.TabDragMoved += (_, screen) => PreviewTabDrag(screen);
        pane.TabDragCompleted += async (_, end) => await CompleteTabDragAsync(end);
        pane.TabDragEnded += (_, _) =>
        {
            foreach (var item in AllPanes())
            {
                item.SetDragShield(false);
                item.ClearDropHint();
            }
        };
        if (_webEnv is not null)
            _ = pane.EnsureTerminalAsync(_webEnv, TerminalView_WebMessageReceived, TerminalView_KeyDown);
        ApplyPaneTheme(pane);
        return pane;
    }

    private async Task UndockTabAsync(SessionPaneView source, string tabId)
    {
        var tab = source.FindTab(tabId);
        if (tab?.Session is null)
        {
            StatusText.Text = "연결된 탭만 창으로 분리할 수 있습니다.";
            return;
        }

        source.TakeTab(tabId);
        if (source.Tabs.Count == 0)
        {
            if (AllPanes().Count() == 1) source.AddStartTab();
            else RemovePane(source);
        }
        RenderLayout();

        var host = CreatePane();
        host.InsertTab(tab);
        var window = new Window
        {
            Title = tab.Title + " — NCURITY Terminal",
            Width = 900,
            Height = 620,
            Owner = this,
            Content = host,
            Background = Background
        };
        _undockedPanes.Add((window, host));
        window.Closed += async (_, _) =>
        {
            _undockedPanes.RemoveAll(item => ReferenceEquals(item.Window, window));
            var moved = host.TakeTab(tab.Id);
            if (moved is null) return;
            var target = FocusedPane() ?? AllPanes().FirstOrDefault();
            if (target is null)
            {
                EnsureLayout();
                target = FocusedPane();
            }
            if (target is null) return;
            target.InsertTab(moved);
            RenderLayout();
            await ShowPaneAsync(target);
        };
        window.Show();
        if (_webEnv is not null)
            await host.EnsureTerminalAsync(_webEnv, TerminalView_WebMessageReceived, TerminalView_KeyDown);
        await ShowPaneAsync(host);
        StatusText.Text = "탭을 창으로 분리했습니다. 연결은 유지됩니다.";
    }

    private void AddStartTab(SessionPaneView pane)
    {
        _focusedPane = pane;
        pane.AddStartTab();
        pane.ShowStart();
        ApplyPaneTheme(pane);
        pane.FocusCommand();
        _activeSession = null;
        RefreshLiveSessionUi();
        StatusText.Text = "새 탭에서 명령을 입력하십시오.";
    }

    private async Task SplitFocusedAsync(bool vertical)
    {
        EnsureLayout();
        var source = FocusedPane();
        if (source is null) return;
        var created = CreatePane();
        created.AddStartTab();
        SplitPane(source, created, vertical, placeAfter: true);
        _focusedPane = created;
        _activeSession = null;
        RenderLayout();
        if (_webEnv is not null)
            await created.EnsureTerminalAsync(_webEnv, TerminalView_WebMessageReceived, TerminalView_KeyDown);
        created.ShowStart();
        ApplyPaneTheme(created);
        created.FocusCommand();
        StatusText.Text = vertical ? "세로로 새 탭을 열었습니다." : "가로로 새 탭을 열었습니다.";
    }

    private void PreviewTabDrag(Point screen)
    {
        var hit = false;
        foreach (var pane in AllPanes())
        {
            if (pane.ContainsScreenPoint(screen))
            {
                pane.ShowDropPreview(screen);
                hit = true;
            }
            else pane.ClearDropHint();
        }
        if (!hit)
        {
            var fallback = FocusedPane();
            fallback?.ShowDropPreview(screen);
        }
    }

    private async Task CompleteTabDragAsync(TabDragEnd end)
    {
        var target = AllPanes().FirstOrDefault(pane => pane.ContainsScreenPoint(end.ScreenPoint));
        if (target is null) return;
        await DropTabAsync(target, new TabDropInfo { TabId = end.TabId, Zone = target.ZoneAtScreen(end.ScreenPoint) });
    }

    private async Task DropTabAsync(SessionPaneView target, TabDropInfo drop)
    {
        var source = PaneContaining(drop.TabId);
        if (source is null) return;
        var tab = source.FindTab(drop.TabId);
        if (tab is null) return;

        if (drop.Zone == "center")
        {
            if (ReferenceEquals(source, target)) return;
            source.TakeTab(drop.TabId);
            target.InsertTab(tab);
            if (source.Tabs.Count == 0) RemovePane(source);
            _focusedPane = target;
            await ShowPaneAsync(target);
            RenderLayout();
            return;
        }

        var vertical = drop.Zone is "left" or "right";
        var placeAfter = drop.Zone is "right" or "bottom";
        source.TakeTab(drop.TabId);
        var created = CreatePane();
        created.InsertTab(tab);
        if (source.Tabs.Count == 0) RemovePane(source);
        SplitPane(target, created, vertical, placeAfter);
        _focusedPane = created;
        RenderLayout();
        if (_webEnv is not null)
            await created.EnsureTerminalAsync(_webEnv, TerminalView_WebMessageReceived, TerminalView_KeyDown);
        await ShowPaneAsync(source);
        await ShowPaneAsync(created);
        StatusText.Text = vertical ? "탭을 세로로 나눴습니다." : "탭을 가로로 나눴습니다.";
    }

    private void SplitPane(SessionPaneView target, SessionPaneView created, bool vertical, bool placeAfter)
    {
        var leaf = FindLeaf(_layoutRoot, target);
        if (leaf is null || _layoutRoot is null) return;
        var split = new SplitNode
        {
            Vertical = vertical,
            First = placeAfter ? leaf : new LeafNode { View = created },
            Second = placeAfter ? new LeafNode { View = created } : leaf
        };
        _layoutRoot = ReplaceNode(_layoutRoot, leaf, split);
    }

    private void RemovePane(SessionPaneView pane)
    {
        if (_layoutRoot is LeafNode only && ReferenceEquals(only.View, pane))
        {
            if (pane.Tabs.Count == 0) pane.AddStartTab();
            return;
        }
        if (_layoutRoot is null) return;
        _layoutRoot = RemoveLeaf(_layoutRoot, pane) ?? _layoutRoot;
        if (_focusedPane is null || ReferenceEquals(_focusedPane, pane))
            _focusedPane = AllPanes().FirstOrDefault();
    }

    private async Task ActivatePaneTabAsync(SessionPaneView pane, string tabId)
    {
        _focusedPane = pane;
        pane.Select(tabId);
        var tab = pane.FindTab(tabId);
        _activeSession = tab?.Session;
        await ShowPaneAsync(pane);
        RefreshLiveSessionUi();
    }

    private async Task ClosePaneTabAsync(SessionPaneView pane, string tabId)
    {
        _focusedPane = pane;
        var tab = pane.FindTab(tabId);
        if (tab is null) return;
        if (tab.Session is null)
        {
            pane.TakeTab(tabId);
            if (pane.Tabs.Count == 0)
            {
                if (AllPanes().Count() == 1) pane.AddStartTab();
                else RemovePane(pane);
            }
            RenderLayout();
            var next = FocusedPane();
            if (next is not null) await ShowPaneAsync(next);
            return;
        }

        var answer = MessageBox.Show(
            this,
            tab.Title + " 세션을 닫을까요?",
            "세션 닫기",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        await DisconnectLiveAsync(tab.Session);
        StatusText.Text = tab.Title + " 세션 연결을 끊었습니다.";
    }

    private async Task ClosePaneAsync(SessionPaneView pane)
    {
        _focusedPane = pane;
        var sessions = pane.Tabs.Select(tab => tab.Session).Where(session => session is not null).Cast<ILiveTerminalSession>().ToList();
        if (sessions.Count > 0)
        {
            var answer = MessageBox.Show(
                this,
                "이 창의 세션만 닫을까요? 다른 창의 세션은 그대로 둡니다.",
                "이 창 닫기",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
        }

        foreach (var live in sessions)
            await DisconnectLiveAsync(live);

        foreach (var tab in pane.Tabs.ToList())
            pane.TakeTab(tab.Id);

        if (pane.Tabs.Count == 0)
        {
            if (AllPanes().Count() == 1) pane.AddStartTab();
            else RemovePane(pane);
        }

        RenderLayout();
        var next = FocusedPane();
        if (next is not null) await ShowPaneAsync(next);
        RefreshLiveSessionUi();
        StatusText.Text = "이 창을 닫았습니다.";
    }

    private async Task ShowPaneAsync(SessionPaneView pane)
    {
        var session = pane.ActiveSession;
        if (session is null)
        {
            pane.ShowStart();
            ApplyPaneTheme(pane);
            return;
        }
        await ShowSessionInPaneAsync(session, pane);
    }

    private void AttachSessionToFocusedPane(ILiveTerminalSession live)
    {
        var pane = _commandPane ?? FocusedPane();
        _commandPane = null;
        if (pane is null)
        {
            EnsureLayout();
            pane = FocusedPane();
        }
        if (pane is null) return;
        _focusedPane = pane;
        if (pane.ActiveTab?.Session is null) pane.BindActiveStartTab(live);
        else pane.AddSessionTab(live);
    }

    private void RemoveSessionTab(ILiveTerminalSession live)
    {
        var pane = PaneFor(live);
        if (pane is null) return;
        pane.TakeTab(live.Id);
        if (pane.Tabs.Count == 0)
        {
            var undocked = _undockedPanes.FirstOrDefault(item => ReferenceEquals(item.Pane, pane));
            if (undocked.Window is not null)
            {
                _undockedPanes.Remove(undocked);
                undocked.Window.Close();
            }
            else if (AllPanes().Count() == 1) pane.AddStartTab();
            else RemovePane(pane);
        }
        RenderLayout();
    }

    private SessionPaneView? FocusedPane() => _focusedPane ?? AllPanes().FirstOrDefault();

    private IEnumerable<SessionPaneView> LayoutAndUndockedPanes() =>
        AllPanes().Concat(_undockedPanes.Select(item => item.Pane));

    private SessionPaneView? PaneFor(ILiveTerminalSession live) =>
        LayoutAndUndockedPanes().FirstOrDefault(p => p.Contains(live));

    private SessionPaneView? PaneContaining(string tabId) =>
        LayoutAndUndockedPanes().FirstOrDefault(p => p.Contains(tabId));

    private SessionPaneView? PaneForSender(object? sender) =>
        LayoutAndUndockedPanes().FirstOrDefault(p => ReferenceEquals(p.TerminalView.CoreWebView2, sender));

    private IEnumerable<SessionPaneView> AllPanes() => Walk(_layoutRoot);

    private static IEnumerable<SessionPaneView> Walk(LayoutNode? node)
    {
        if (node is LeafNode leaf) yield return leaf.View;
        if (node is SplitNode split)
        {
            foreach (var pane in Walk(split.First)) yield return pane;
            foreach (var pane in Walk(split.Second)) yield return pane;
        }
    }

    private void RenderLayout()
    {
        if (_layoutRoot is null) return;
        DetachViews(_layoutRoot);
        LayoutHost.Children.Clear();
        LayoutHost.Children.Add(BuildVisual(_layoutRoot));
    }

    private static void DetachViews(LayoutNode node)
    {
        if (node is LeafNode leaf && leaf.View.Parent is Panel panel)
            panel.Children.Remove(leaf.View);
        if (node is SplitNode split)
        {
            DetachViews(split.First);
            DetachViews(split.Second);
        }
    }

    private UIElement BuildVisual(LayoutNode node)
    {
        if (node is LeafNode leaf) return leaf.View;
        var split = (SplitNode)node;
        var grid = new Grid();
        var first = BuildVisual(split.First);
        var second = BuildVisual(split.Second);
        var splitter = new GridSplitter
        {
            Background = (System.Windows.Media.Brush)FindResource("UiBorderBrush"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        if (split.Vertical)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(first, 0);
            Grid.SetColumn(splitter, 1);
            Grid.SetColumn(second, 2);
            splitter.ResizeDirection = GridResizeDirection.Columns;
        }
        else
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(first, 0);
            Grid.SetRow(splitter, 1);
            Grid.SetRow(second, 2);
            splitter.ResizeDirection = GridResizeDirection.Rows;
        }
        grid.Children.Add(first);
        grid.Children.Add(splitter);
        grid.Children.Add(second);
        return grid;
    }

    private static LeafNode? FindLeaf(LayoutNode? node, SessionPaneView view)
    {
        if (node is LeafNode leaf && ReferenceEquals(leaf.View, view)) return leaf;
        if (node is SplitNode split)
            return FindLeaf(split.First, view) ?? FindLeaf(split.Second, view);
        return null;
    }

    private static LayoutNode ReplaceNode(LayoutNode root, LayoutNode target, LayoutNode replacement)
    {
        if (ReferenceEquals(root, target)) return replacement;
        if (root is SplitNode split)
        {
            split.First = ReplaceNode(split.First, target, replacement);
            split.Second = ReplaceNode(split.Second, target, replacement);
        }
        return root;
    }

    private static LayoutNode? RemoveLeaf(LayoutNode node, SessionPaneView view)
    {
        if (node is LeafNode leaf) return ReferenceEquals(leaf.View, view) ? null : leaf;
        if (node is not SplitNode split) return node;
        var first = RemoveLeaf(split.First, view);
        var second = RemoveLeaf(split.Second, view);
        if (first is null) return second;
        if (second is null) return first;
        split.First = first;
        split.Second = second;
        return split;
    }
}
