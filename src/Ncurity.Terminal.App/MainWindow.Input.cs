using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Ncurity.Terminal.App;

public partial class MainWindow
{
    private bool _closingConfirmed;

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (IsScreenshotKey(e)) return;
        var shortcut = ShortcutFromKey(e);
        if (shortcut is null) return;
        e.Handled = true;
        _ = HandleAppShortcutAsync(shortcut);
    }

    private void TerminalView_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (IsScreenshotKey(e))
        {
            e.Handled = false;
            return;
        }
        var shortcut = ShortcutFromKey(e);
        if (shortcut is null) return;
        e.Handled = true;
        _ = HandleAppShortcutAsync(shortcut);
    }

    private static bool IsScreenshotKey(System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        return key is Key.Snapshot or Key.PrintScreen;
    }

    private static string? ShortcutFromKey(System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        if (ctrl && !alt && !shift && key == Key.OemOpenBrackets) return "toggle-session-pane";
        if (ctrl && !alt && !shift && key == Key.N) return "new-tab";
        if (ctrl && shift && !alt && key == Key.N) return "split-vertical";
        if (alt && shift && !ctrl && key == Key.N) return "split-horizontal";
        return null;
    }

    private async Task HandleAppShortcutAsync(string shortcut)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastShortcutUtc).TotalMilliseconds < 250) return;
        _lastShortcutUtc = now;

        switch (shortcut)
        {
            case "toggle-session-pane":
                SetSessionPaneVisible(_sessionPaneCollapsed);
                StatusText.Text = _sessionPaneCollapsed ? "세션 창을 접었습니다." : "세션 창을 펼쳤습니다.";
                break;
            case "new-tab":
                await OpenConnectedTabAsync(forceNew: true);
                break;
            case "split-vertical":
                await OpenSplitTabAsync(vertical: true);
                break;
            case "split-horizontal":
                await OpenSplitTabAsync(vertical: false);
                break;
        }
    }

    private async Task OpenConnectedTabAsync(bool forceNew)
    {
        var session = _selectedSession ?? PickSessionFromManager();
        if (session is null)
        {
            StatusText.Text = "연결할 세션을 선택하십시오.";
            return;
        }
        _selectedSession = session;
        await ConnectSessionAsync(session, openSftp: session.Protocol == SessionProtocol.Sftp, forceNew: forceNew);
    }

    private async Task OpenSplitTabAsync(bool vertical)
    {
        if (_activeSession is null)
        {
            StatusText.Text = "분할하려면 먼저 연결된 세션이 있어야 합니다.";
            return;
        }

        var keep = _activeSession;
        var session = PickSessionFromManager() ?? _selectedSession;
        if (session is null)
        {
            StatusText.Text = "분할 탭에 연결할 세션을 선택하십시오.";
            return;
        }

        _selectedSession = session;
        await ConnectSessionAsync(session, openSftp: session.Protocol == SessionProtocol.Sftp, forceNew: true);
        if (_activeSession is null || ReferenceEquals(_activeSession, keep) && _liveSessions.Count < 2)
        {
            StatusText.Text = "분할 탭을 연결하지 못했습니다.";
            return;
        }

        _primarySession = keep;
        _secondarySession = _activeSession;
        _secondaryFocused = true;
        ApplySplit(vertical);
        await ActivateSessionAsync(_activeSession);
        StatusText.Text = vertical
            ? "세로 분할 탭을 열었습니다."
            : "가로 분할 탭을 열었습니다.";
    }

    private SessionProfile? PickSessionFromManager()
    {
        if (_store is null) return null;
        var manager = new SessionManagerWindow(_store, startNewSession: false) { Owner = this };
        var connect = manager.ShowDialog() == true;
        if (manager.SessionsChanged) ReloadSessions();
        if (!connect || manager.SessionToConnect is null) return null;
        ReloadSessions(manager.SessionToConnect.Id);
        return manager.SessionToConnect;
    }

    private void ApplySplit(bool vertical)
    {
        _splitActive = true;
        _splitVertical = vertical;
        SecondaryPane.Visibility = Visibility.Visible;
        PaneSplitter.Visibility = Visibility.Visible;
        Grid.SetColumn(PrimaryPane, 0);
        Grid.SetRow(PrimaryPane, 0);
        Grid.SetColumnSpan(PrimaryPane, 1);
        Grid.SetRowSpan(PrimaryPane, 1);
        if (vertical)
        {
            SplitColumn.Width = new GridLength(4);
            SplitSecondColumn.Width = new GridLength(1, GridUnitType.Star);
            SplitRow.Height = new GridLength(0);
            SplitSecondRow.Height = new GridLength(0);
            Grid.SetColumn(PaneSplitter, 1);
            Grid.SetRow(PaneSplitter, 0);
            Grid.SetColumnSpan(PaneSplitter, 1);
            Grid.SetRowSpan(PaneSplitter, 3);
            PaneSplitter.ResizeDirection = GridResizeDirection.Columns;
            Grid.SetColumn(SecondaryPane, 2);
            Grid.SetRow(SecondaryPane, 0);
            Grid.SetColumnSpan(SecondaryPane, 1);
            Grid.SetRowSpan(SecondaryPane, 3);
        }
        else
        {
            SplitColumn.Width = new GridLength(0);
            SplitSecondColumn.Width = new GridLength(0);
            SplitRow.Height = new GridLength(4);
            SplitSecondRow.Height = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(PaneSplitter, 0);
            Grid.SetRow(PaneSplitter, 1);
            Grid.SetColumnSpan(PaneSplitter, 3);
            Grid.SetRowSpan(PaneSplitter, 1);
            PaneSplitter.ResizeDirection = GridResizeDirection.Rows;
            Grid.SetColumn(SecondaryPane, 0);
            Grid.SetRow(SecondaryPane, 2);
            Grid.SetColumnSpan(SecondaryPane, 3);
            Grid.SetRowSpan(SecondaryPane, 1);
        }
    }

    private void CollapseSplit()
    {
        _splitActive = false;
        _secondaryFocused = false;
        _secondarySession = null;
        SecondaryPane.Visibility = Visibility.Collapsed;
        PaneSplitter.Visibility = Visibility.Collapsed;
        SplitColumn.Width = new GridLength(0);
        SplitSecondColumn.Width = new GridLength(0);
        SplitRow.Height = new GridLength(0);
        SplitSecondRow.Height = new GridLength(0);
        Grid.SetColumn(PrimaryPane, 0);
        Grid.SetRow(PrimaryPane, 0);
        Grid.SetColumnSpan(PrimaryPane, 3);
        Grid.SetRowSpan(PrimaryPane, 3);
    }

    private void PrimaryPane_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _secondaryFocused = false;
        if (_primarySession is not null) _activeSession = _primarySession;
    }

    private void SecondaryPane_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _secondaryFocused = true;
        if (_secondarySession is not null) _activeSession = _secondarySession;
    }

    private async Task InitializeSecondaryTerminalAsync(CoreWebView2Environment env)
    {
        await SecondaryTerminalView.EnsureCoreWebView2Async(env);
        SecondaryTerminalView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
        SecondaryTerminalView.CoreWebView2.Settings.AreDevToolsEnabled = false;
        SecondaryTerminalView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
        SecondaryTerminalView.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "ncurity.terminal",
            AppPaths.TerminalAssetDirectory,
            CoreWebView2HostResourceAccessKind.Allow);
        SecondaryTerminalView.CoreWebView2.WebMessageReceived += TerminalView_WebMessageReceived;
        SecondaryTerminalView.CoreWebView2.Navigate("https://ncurity.terminal/terminal.html");
        SecondaryTerminalView.KeyDown += TerminalView_KeyDown;
    }

    private async Task ApplyThemeToViewAsync(WebView2 view)
    {
        if (view.CoreWebView2 is null) return;
        var palette = TerminalTheme.CurrentPalette();
        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            background = palette.Background,
            foreground = palette.Foreground,
            cursor = palette.Cursor,
            cursorAccent = palette.CursorAccent,
            selectionBackground = palette.SelectionBackground,
            black = palette.Black,
            red = palette.Red,
            green = palette.Green,
            yellow = palette.Yellow,
            blue = palette.Blue,
            magenta = palette.Magenta,
            cyan = palette.Cyan,
            white = palette.White,
            brightBlack = palette.BrightBlack,
            brightRed = palette.BrightRed,
            brightGreen = palette.BrightGreen,
            brightYellow = palette.BrightYellow,
            brightBlue = palette.BrightBlue,
            brightMagenta = palette.BrightMagenta,
            brightCyan = palette.BrightCyan,
            brightWhite = palette.BrightWhite
        });
        await view.CoreWebView2.ExecuteScriptAsync($"window.ncuritySetTheme({payload})");
    }

    private async Task ShowSessionInPaneAsync(ILiveTerminalSession live, bool secondary)
    {
        if (live is LiveRdpSession rdp)
        {
            ShowRdpSurface(rdp.Pane, secondary);
            return;
        }

        if (live.Profile.Protocol == SessionProtocol.Sftp)
        {
            await OpenSftpForSessionAsync(live, secondary);
            return;
        }

        if (_sftpPanes.TryGetValue(live.Id, out var pane) &&
            ((secondary && ReferenceEquals(SecondarySftpHost.Content, pane)) ||
             (!secondary && ReferenceEquals(SftpHost.Content, pane))))
        {
            ShowSftpSurface(pane, secondary);
            return;
        }

        ShowTerminalSurface(secondary);
        var view = secondary ? SecondaryTerminalView : TerminalView;
        if (view.CoreWebView2 is null) return;
        await view.CoreWebView2.ExecuteScriptAsync("window.ncurityClear()");
        if (live.Output.Length > 0)
            await WriteTerminalAsync(live, System.Text.Encoding.UTF8.GetBytes(live.Output.ToString()));
        await ApplyHighlightsAsync(live);
    }

    private void ShowTerminalSurface(bool secondary)
    {
        if (secondary)
        {
            SecondaryTerminalView.Visibility = Visibility.Visible;
            SecondarySftpHost.Visibility = Visibility.Collapsed;
            SecondaryRdpHost.Visibility = Visibility.Collapsed;
            SecondarySftpHost.Content = null;
            SecondaryRdpHost.Content = null;
            return;
        }

        StartPage.Visibility = Visibility.Collapsed;
        TerminalView.Visibility = Visibility.Visible;
        SftpHost.Visibility = Visibility.Collapsed;
        RdpHost.Visibility = Visibility.Collapsed;
        SftpHost.Content = null;
        RdpHost.Content = null;
    }

    private void ShowSftpSurface(SftpPane pane, bool secondary)
    {
        if (secondary)
        {
            SecondaryTerminalView.Visibility = Visibility.Collapsed;
            SecondaryRdpHost.Visibility = Visibility.Collapsed;
            SecondaryRdpHost.Content = null;
            SecondarySftpHost.Content = pane;
            SecondarySftpHost.Visibility = Visibility.Visible;
            return;
        }

        StartPage.Visibility = Visibility.Collapsed;
        TerminalView.Visibility = Visibility.Collapsed;
        RdpHost.Visibility = Visibility.Collapsed;
        RdpHost.Content = null;
        SftpHost.Content = pane;
        SftpHost.Visibility = Visibility.Visible;
    }

    private void ShowRdpSurface(RdpPane pane, bool secondary)
    {
        if (secondary)
        {
            SecondaryTerminalView.Visibility = Visibility.Collapsed;
            SecondarySftpHost.Visibility = Visibility.Collapsed;
            SecondarySftpHost.Content = null;
            SecondaryRdpHost.Content = pane;
            SecondaryRdpHost.Visibility = Visibility.Visible;
            return;
        }

        StartPage.Visibility = Visibility.Collapsed;
        TerminalView.Visibility = Visibility.Collapsed;
        SftpHost.Visibility = Visibility.Collapsed;
        SftpHost.Content = null;
        RdpHost.Content = pane;
        RdpHost.Visibility = Visibility.Visible;
    }

    private async Task OpenSftpForSessionAsync(ILiveTerminalSession live, bool secondary)
    {
        if (!live.SupportsSftp || live.Ssh is null) return;
        var local = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "ncurity-windows-lab",
            "sftp-local");
        System.IO.Directory.CreateDirectory(local);
        if (!_sftpPanes.TryGetValue(live.Id, out var pane))
        {
            var sftp = await live.Ssh.OpenSftpAsync();
            pane = new SftpPane(sftp, local, allowBackToTerminal: live.Profile.Protocol != SessionProtocol.Sftp);
            pane.BackToTerminalRequested += (_, _) => ShowTerminalSurface(secondary);
            _sftpPanes[live.Id] = pane;
        }
        ShowSftpSurface(pane, secondary);
    }

    private bool IsSessionVisible(ILiveTerminalSession live) =>
        ReferenceEquals(_activeSession, live) ||
        ReferenceEquals(_primarySession, live) ||
        ReferenceEquals(_secondarySession, live);

    private WebView2? ViewFor(ILiveTerminalSession live)
    {
        if (_splitActive && ReferenceEquals(_secondarySession, live)) return SecondaryTerminalView;
        return TerminalView;
    }

    private bool IsViewReady(WebView2 view) =>
        ReferenceEquals(view, SecondaryTerminalView) ? _secondaryTerminalReady : _terminalReady;

    private ILiveTerminalSession? SessionForSender(object? sender)
    {
        if (ReferenceEquals(sender, SecondaryTerminalView.CoreWebView2)) return _secondarySession;
        if (_splitActive) return _primarySession ?? _activeSession;
        return _activeSession;
    }

    private void SessionTreeMenu_Opened(object sender, RoutedEventArgs e)
    {
        SessionDisconnectMenuItem.IsEnabled = FindLiveForSelectedSession() is not null;
    }

    private async void SessionDisconnect_Click(object sender, RoutedEventArgs e)
    {
        var live = FindLiveForSelectedSession();
        if (live is null)
        {
            StatusText.Text = "끊을 연결 세션이 없습니다.";
            return;
        }
        await DisconnectLiveAsync(live);
        StatusText.Text = live.Title + " 세션 연결을 끊었습니다.";
    }

    private ILiveTerminalSession? FindLiveForSelectedSession()
    {
        if (_selectedSession is null) return null;
        return _liveSessions.FirstOrDefault(s => s.Profile.Id == _selectedSession.Id);
    }

    private async void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_closingConfirmed) return;
        if (_liveSessions.Count == 0)
        {
            _closingConfirmed = true;
            return;
        }

        e.Cancel = true;
        var answer = System.Windows.MessageBox.Show(
            this,
            "연결된 세션이 모두 종료됩니다. 창을 닫을까요?",
            "NCURITY Terminal 닫기",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        await DisconnectAllAsync();
        _closingConfirmed = true;
        Close();
    }
}
