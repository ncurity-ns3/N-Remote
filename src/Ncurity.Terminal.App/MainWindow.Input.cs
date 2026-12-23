using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Ncurity.Terminal.App;

public partial class MainWindow
{
    private bool _closingConfirmed;
    private static IntPtr _screenshotHook;
    private static HookProc? _screenshotHookProc;
    private static DateTime _lastForwardedScreenshotUtc;

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    private void InstallScreenshotForwarder()
    {
        if (_screenshotHook != IntPtr.Zero) return;
        _screenshotHookProc = ScreenshotHook;
        _screenshotHook = SetWindowsHookEx(13, _screenshotHookProc, GetModuleHandle(null), 0);
        try
        {
            var dir = AppPaths.EvidenceDirectory;
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "screenshot-hook.txt"),
                _screenshotHook == IntPtr.Zero ? "hook-failed " + Marshal.GetLastWin32Error() : "hook-installed");
        }
        catch
        {
        }
    }

    private static void RemoveScreenshotForwarder()
    {
        if (_screenshotHook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_screenshotHook);
        _screenshotHook = IntPtr.Zero;
        _screenshotHookProc = null;
    }

    private static IntPtr ScreenshotHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == (IntPtr)0x0100)
        {
            var info = Marshal.PtrToStructure<KbdLlHook>(lParam);
            var keyUp = (info.flags & 0x80) != 0;
            var injected = (info.flags & 0x10) != 0;
            if (!keyUp && !injected && info.vkCode == 0x2C && (GetAsyncKeyState(0x10) & 0x8000) != 0 && OurWindowIsForeground())
            {
                var now = DateTime.UtcNow;
                if ((now - _lastForwardedScreenshotUtc).TotalMilliseconds > 400 && ForwardShiftPrintScreenToPicPick())
                {
                    _lastForwardedScreenshotUtc = now;
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(_screenshotHook, nCode, wParam, lParam);
    }

    private static bool OurWindowIsForeground()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        return pid == (uint)Environment.ProcessId;
    }

    private static bool ForwardShiftPrintScreenToPicPick()
    {
        var posted = false;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("picpick"))
        {
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var pid);
                if (pid == (uint)process.Id)
                {
                    PostMessage(hwnd, 0x0312, (IntPtr)203, (IntPtr)((0x2C << 16) | 0x0004));
                    posted = true;
                }
                return true;
            }, IntPtr.Zero);
        }
        return posted;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHook
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public UIntPtr extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (IsScreenshotKey(e)) return;
        var shortcut = ShortcutMap.ActionFor(e);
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
        var shortcut = ShortcutMap.ActionFor(e);
        if (shortcut is null) return;
        e.Handled = true;
        _ = HandleAppShortcutAsync(shortcut);
    }

    private static bool IsScreenshotKey(System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        return key is Key.Snapshot or Key.PrintScreen;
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
                var pane = FocusedPane();
                if (pane is not null) AddStartTab(pane);
                break;
            case "split-vertical":
                await SplitFocusedAsync(vertical: true);
                break;
            case "split-horizontal":
                await SplitFocusedAsync(vertical: false);
                break;
            case "send-to-all":
                BroadcastMenu_Click(this, new RoutedEventArgs());
                break;
        }
    }


    private async Task ApplyThemeToViewAsync(WebView2 view, TerminalPalette? palette = null)
    {
        if (view.CoreWebView2 is null) return;
        palette ??= TerminalTheme.CurrentPalette();
        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            background = palette.Background,
            foreground = palette.Foreground,
            boldForeground = palette.BoldForeground,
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
            brightWhite = palette.BrightWhite,
            fontFamily = palette.FontFamily,
            fontSize = palette.FontSize
        });
        await view.CoreWebView2.ExecuteScriptAsync($"window.ncuritySetTheme({payload})");
    }

    private async Task ShowSessionInPaneAsync(ILiveTerminalSession live, SessionPaneView pane)
    {
        ApplyPaneTheme(pane);
        if (live is LiveRdpSession rdp)
        {
            pane.ShowRdp(rdp.Pane);
            return;
        }

        if (live.Profile.Protocol == SessionProtocol.Sftp)
        {
            await OpenSftpForSessionAsync(live, pane);
            ApplyPaneTheme(pane);
            return;
        }

        if (_sftpPanes.TryGetValue(live.Id, out var sftp) && ReferenceEquals(pane.SftpSurface.Content, sftp))
        {
            pane.ShowSftp(sftp);
            return;
        }

        pane.ShowTerminal();
        ApplyPaneTheme(pane);
        await ApplyThemeToViewAsync(pane.TerminalView, PaletteForPane(pane));
        pane.DisplayedSessionId = live.Id;
        var view = pane.TerminalView;
        if (view.CoreWebView2 is null) return;
        var tokenJson = await view.CoreWebView2.ExecuteScriptAsync("window.ncurityClear()");
        if (int.TryParse(tokenJson.Trim('"'), out var token)) pane.DisplayToken = token;
        if (!string.Equals(pane.DisplayedSessionId, live.Id, StringComparison.Ordinal)) return;
        if (live.Output.Length > 0)
            await WriteTerminalAsync(live, System.Text.Encoding.UTF8.GetBytes(live.Output.ToString()));
        await ApplyHighlightsAsync(live);
    }

    private async Task OpenSftpForSessionAsync(ILiveTerminalSession live, SessionPaneView host)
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
            pane = new SftpPane(sftp, local, allowBackToTerminal: live.Profile.Protocol != SessionProtocol.Sftp, live.Profile);
            var sessionId = live.Id;
            pane.BackToTerminalRequested += (_, _) =>
            {
                var target = AllPanes().FirstOrDefault(p => p.Contains(sessionId));
                target?.ShowTerminal();
            };
            _sftpPanes[live.Id] = pane;
        }
        host.ShowSftp(pane);
    }

    private bool IsSessionVisible(ILiveTerminalSession live) =>
        AllPanes().Any(p => ReferenceEquals(p.ActiveSession, live));

    private WebView2? ViewFor(ILiveTerminalSession? live)
    {
        if (live is null) return null;
        return AllPanes().FirstOrDefault(p => ReferenceEquals(p.ActiveSession, live))?.TerminalView;
    }

    private bool IsViewReady(WebView2 view) =>
        AllPanes().FirstOrDefault(p => ReferenceEquals(p.TerminalView, view))?.TerminalReady == true;

    private ILiveTerminalSession? SessionForSender(object? sender) =>
        PaneForSender(sender)?.ActiveSession;

    private void SessionTreeMenu_Opened(object sender, RoutedEventArgs e)
    {
        SessionDisconnectMenuItem.IsEnabled = FindLiveForSelectedSession() is not null;
        var folderSelected = _selectedNode?.IsFolder == true;
        FolderMoveUpMenuItem.IsEnabled = folderSelected;
        FolderMoveDownMenuItem.IsEnabled = folderSelected;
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

    private async void SessionDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSession is null || _store is null)
        {
            StatusText.Text = "삭제할 세션을 선택하십시오.";
            return;
        }

        var session = _selectedSession;
        var answer = MessageBox.Show(
            this,
            session.Name + " 세션을 삭제할까요?",
            "세션 삭제",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        foreach (var live in _liveSessions.Where(s => s.Profile.Id == session.Id).ToList())
            await DisconnectLiveAsync(live);

        _store.DeleteSession(session.Id);
        CredentialVault.Delete(session.Id);
        _selectedSession = null;
        ReloadSessions();
        StatusText.Text = session.Name + " 세션을 삭제했습니다.";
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
        try
        {
            await DisconnectAllAsync();
        }
        catch (Exception ex)
        {
            WriteEvidence("close-error.txt", ex.ToString());
        }
        _closingConfirmed = true;
        _ = Dispatcher.BeginInvoke(() =>
        {
            try
            {
                Close();
            }
            catch (Exception ex)
            {
                WriteEvidence("close-error.txt", ex.ToString());
                Application.Current.Shutdown();
            }
        });
    }
}
