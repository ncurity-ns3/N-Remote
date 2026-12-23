using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Ncurity.Terminal;
using Ncurity.Terminal.Ssh;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

public partial class MainWindow : Window
{
    private SqliteTerminalStore? _store;
    private readonly List<ILiveTerminalSession> _liveSessions = [];
    private ILiveTerminalSession? _activeSession;
    private double _sessionPaneWidth = 240;
    private bool _sessionPaneCollapsed;
    private SessionProfile? _selectedSession;
    private SessionTreeNode? _selectedNode;
    private HighlightEngine? _highlightEngine;
    private readonly Dictionary<string, SftpPane> _sftpPanes = [];
    private readonly HashSet<string> _endingSessions = [];
    private readonly List<(Window Window, SessionPaneView Pane)> _undockedPanes = [];
    private bool _broadcastOn;
    private LayoutNode? _layoutRoot;
    private SessionPaneView? _focusedPane;
    private SessionPaneView? _commandPane;
    private CoreWebView2Environment? _webEnv;
    private DateTime _lastShortcutUtc;

    public MainWindow()
    {
        InitializeComponent();
        DisconnectButton.IsEnabled = false;
        SyncThemeMenuChecks();
        ApplyTerminalChrome();
    }

    private void ExitMenu_Click(object sender, RoutedEventArgs e) => Close();

    private void AboutMenu_Click(object sender, RoutedEventArgs e)
    {
        var about = new AboutWindow { Owner = this };
        about.ShowDialog();
    }

    private void SettingsMenu_Click(object sender, RoutedEventArgs e)
    {
        var settings = new SettingsWindow(_store) { Owner = this };
        var saved = settings.ShowDialog() == true;
        ApplyTitleBarTheme();
        SyncThemeMenuChecks();
        ApplyTerminalChrome();
        ApplyBroadcastIndicators();
        _ = ApplyTerminalThemeAsync();
        if (saved && _store is not null)
        {
            HighlightProfileLoader.EnsureOriginals(_store);
            ApplyHighlightProfile(LoadActiveHighlightProfile(_store));
            _ = ApplyHighlightsAsync();
        }
        StatusText.Text = saved ? "설정을 반영했습니다." : "설정을 닫았습니다.";
    }

    private void AddSessionToolbar_Click(object sender, RoutedEventArgs e) => OpenSessionManager(startNewSession: true);

    private void SessionManagerMenu_Click(object sender, RoutedEventArgs e) => OpenSessionManager(startNewSession: false);

    private void OpenSessionManager(bool startNewSession)
    {
        if (_store is null) return;
        var manager = new SessionManagerWindow(_store, startNewSession) { Owner = this };
        var connect = manager.ShowDialog() == true;
        if (manager.SessionsChanged) ReloadSessions();
        if (connect && manager.SessionToConnect is not null)
        {
            ReloadSessions(manager.SessionToConnect.Id);
            _selectedSession = manager.SessionToConnect;
            _ = ConnectSelectedSessionAsync();
        }
    }

    private void HighlightMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        try
        {
            HighlightProfileLoader.EnsureOriginals(_store);
            var window = new HighlightProfileWindow(_store, HighlightProfileLoader.LoadActiveId()) { Owner = this };
            if (window.ShowDialog() == true && window.AppliedProfile is not null)
                ApplyHighlightProfile(window.AppliedProfile);
        }
        catch (Exception ex)
        {
            StatusText.Text = "하이라이트 프로필을 열지 못했습니다: " + ex.Message;
        }
    }

    private void ThemeSystem_Click(object sender, RoutedEventArgs e) => ApplyChromeMode(ChromeThemeMode.System);

    private void ThemeLight_Click(object sender, RoutedEventArgs e) => ApplyChromeMode(ChromeThemeMode.Light);

    private void ThemeDark_Click(object sender, RoutedEventArgs e) => ApplyChromeMode(ChromeThemeMode.Dark);

    private void TerminalFollow_Click(object sender, RoutedEventArgs e) => ApplyTerminalMode(TerminalThemeMode.FollowChrome);

    private void TerminalLight_Click(object sender, RoutedEventArgs e) => ApplyTerminalMode(TerminalThemeMode.Light);

    private void TerminalDark_Click(object sender, RoutedEventArgs e) => ApplyTerminalMode(TerminalThemeMode.Dark);

    private void TerminalSjong_Click(object sender, RoutedEventArgs e) => ApplyTerminalMode(TerminalThemeMode.SjongBlack);

    private void TerminalCustom_Click(object sender, RoutedEventArgs e) => ApplyTerminalMode(TerminalThemeMode.Custom);

    private void ApplyChromeMode(ChromeThemeMode mode)
    {
        ThemeManager.SetMode(mode);
        ApplyTitleBarTheme();
        SyncThemeMenuChecks();
        ApplyTerminalChrome();
        ApplyBroadcastIndicators();
        _ = ApplyTerminalThemeAsync();
        StatusText.Text = mode switch
        {
            ChromeThemeMode.Light => "앱 테마를 밝게로 바꿨습니다.",
            ChromeThemeMode.Dark => "앱 테마를 어둡게로 바꿨습니다.",
            _ => "앱 테마가 Windows 시스템 설정을 따릅니다."
        };
    }

    private void ApplyTerminalMode(TerminalThemeMode mode)
    {
        TerminalTheme.SetMode(mode);
        SyncThemeMenuChecks();
        ApplyTerminalChrome();
        ApplyBroadcastIndicators();
        _ = ApplyTerminalThemeAsync();
        StatusText.Text = "세션 탭 테마: " + TerminalTheme.CurrentPalette().Name;
    }

    private void SyncThemeMenuChecks()
    {
        ThemeSystemMenuItem.IsChecked = ThemeManager.Mode == ChromeThemeMode.System;
        ThemeLightMenuItem.IsChecked = ThemeManager.Mode == ChromeThemeMode.Light;
        ThemeDarkMenuItem.IsChecked = ThemeManager.Mode == ChromeThemeMode.Dark;
        TerminalFollowMenuItem.IsChecked = TerminalTheme.Mode == TerminalThemeMode.FollowChrome;
        TerminalLightMenuItem.IsChecked = TerminalTheme.Mode == TerminalThemeMode.Light;
        TerminalDarkMenuItem.IsChecked = TerminalTheme.Mode == TerminalThemeMode.Dark;
        TerminalSjongMenuItem.IsChecked = TerminalTheme.Mode == TerminalThemeMode.SjongBlack;
        TerminalCustomMenuItem.IsChecked = TerminalTheme.Mode == TerminalThemeMode.Custom;
    }

    private void ApplyTerminalChrome()
    {
        var palette = TerminalTheme.CurrentPalette();
        var background = new System.Windows.Media.SolidColorBrush(palette.BackgroundColor);
        TerminalHost.Background = background;
        ShellWell.Background = background;
        foreach (var pane in AllPanes())
            ApplyPaneTheme(pane);
    }

    private TerminalPalette PaletteForPane(SessionPaneView pane) =>
        TerminalTheme.PaletteForSession(pane.ActiveSession?.Profile.Theme);

    private void ApplyPaneTheme(SessionPaneView pane)
    {
        var palette = PaletteForPane(pane);
        pane.ApplySessionPalette(palette);
        pane.SetBroadcastOn(_broadcastOn);
        if (pane.SftpSurface.Content is SftpPane sftp)
            sftp.ApplySessionPalette(palette);
    }

    private async Task ApplyTerminalThemeAsync()
    {
        var ready = AllPanes().FirstOrDefault(p => p.TerminalView.CoreWebView2 is not null);
        if (ready is null)
        {
            WriteEvidence("theme-apply.txt", "webview-not-ready mode=" + TerminalTheme.Mode + " chromeLight=" + ThemeManager.IsChromeLight());
            return;
        }
        foreach (var pane in AllPanes())
        {
            ApplyPaneTheme(pane);
            await ApplyThemeToViewAsync(pane.TerminalView, PaletteForPane(pane));
        }
        var palette = TerminalTheme.CurrentPalette();
        WriteEvidence("theme-apply.txt", TerminalTheme.Mode + " " + palette.Name + " " + palette.Background + " chrome=" + ThemeManager.Mode + " chromeLight=" + ThemeManager.IsChromeLight());
        var payload = JsonSerializer.Serialize(new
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
        var result = await ready.TerminalView.CoreWebView2.ExecuteScriptAsync($"window.ncuritySetTheme({payload})");
        WriteEvidence("theme-apply-result.txt", result);
        foreach (var live in _liveSessions)
        {
            if (IsSessionVisible(live))
                await ApplyHighlightsAsync(live);
        }
    }

    private void StatusBarMenu_Click(object sender, RoutedEventArgs e)
    {
        StatusBar.Visibility = StatusBarMenuItem.IsChecked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SessionTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        _selectedNode = e.NewValue as SessionTreeNode;
        _selectedSession = _selectedNode?.Session;
    }

    private void SessionTree_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as System.Windows.DependencyObject;
        while (source is not null && source is not System.Windows.Controls.TreeViewItem)
            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        if (source is System.Windows.Controls.TreeViewItem item)
            item.IsSelected = true;
    }

    private void NewFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        var name = PromptText(this, "새 폴더", "폴더 이름", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            _store.SaveFolder(name.Trim());
            ReloadSessions();
            StatusText.Text = "폴더를 만들었습니다: " + name.Trim();
            WriteEvidence("folder-create.txt", name.Trim());
        }
        catch (Exception ex)
        {
            StatusText.Text = "폴더를 만들지 못했습니다: " + ex.Message;
        }
    }

    private void RenameFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        var folder = SelectedFolderName();
        if (folder is null)
        {
            StatusText.Text = "이름을 바꿀 폴더를 선택하십시오.";
            return;
        }
        var name = PromptText(this, "폴더 이름 바꾸기", "새 이름", folder);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            _store.RenameFolder(folder, name.Trim());
            ReloadSessions();
            StatusText.Text = "폴더 이름을 바꿨습니다: " + folder + " → " + name.Trim();
            WriteEvidence("folder-rename.txt", folder + " -> " + name.Trim());
        }
        catch (Exception ex)
        {
            StatusText.Text = "폴더 이름을 바꾸지 못했습니다: " + ex.Message;
        }
    }

    private async void FolderDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        var folder = SelectedFolderName();
        if (folder is null)
        {
            StatusText.Text = "삭제할 폴더를 선택하십시오.";
            return;
        }

        var plan = FolderDeleteFlow.Confirm(this, _store, folder);
        if (plan is null) return;
        try
        {
            if (plan.DeleteSessions)
            {
                foreach (var live in _liveSessions.Where(s => plan.SessionIds.Contains(s.Profile.Id)).ToList())
                    await DisconnectLiveAsync(live);
            }
            _store.DeleteFolder(plan.Folder, plan.MoveTo, plan.DeleteSessions);
            _selectedSession = null;
            ReloadSessions();
            StatusText.Text = plan.DeleteSessions
                ? plan.Folder + " 폴더와 세션을 삭제했습니다."
                : plan.MoveTo is null
                    ? plan.Folder + " 폴더를 삭제했습니다."
                    : plan.Folder + " 폴더를 삭제하고 세션을 " + plan.MoveTo + " 폴더로 옮겼습니다.";
            WriteEvidence("folder-delete.txt", plan.Folder + " move=" + (plan.MoveTo ?? "") + " deleteSessions=" + plan.DeleteSessions);
        }
        catch (Exception ex)
        {
            StatusText.Text = "폴더를 삭제하지 못했습니다: " + ex.Message;
        }
    }

    private void MoveSession_Click(object sender, RoutedEventArgs e)
    {
        if (_store is null || _selectedSession is null)
        {
            StatusText.Text = "이동할 세션을 선택하십시오.";
            return;
        }
        var folders = _store.ListFolders();
        var name = PromptChoice(this, "세션 이동", "대상 폴더", folders, _selectedSession.Folder);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            _store.MoveSessionToFolder(_selectedSession.Id, name.Trim());
            ReloadSessions(_selectedSession.Id);
            StatusText.Text = "세션을 옮겼습니다: " + name.Trim();
            WriteEvidence("session-move.txt", _selectedSession.Id + " -> " + name.Trim());
        }
        catch (Exception ex)
        {
            StatusText.Text = "세션을 옮기지 못했습니다: " + ex.Message;
        }
    }

    private string? SelectedFolderName()
    {
        if (_selectedNode is null) return null;
        if (_selectedNode.IsFolder) return _selectedNode.Title;
        return _selectedNode.Session?.Folder;
    }

    private void SessionTree_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_selectedSession is not null) _ = ConnectSelectedSessionAsync();
    }

    private void EditSession(SessionProfile? existing)
    {
        if (_store is null) return;
        var dialog = new SessionEditWindow(existing) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.SavedSession is null) return;

        _store.SaveSession(dialog.SavedSession);
        SaveSessionPassword(dialog.SavedSession.Id, dialog.SavedPassword);
        AssertNoPasswordColumn(_store);
        ReloadSessions(dialog.SavedSession.Id);
        StatusText.Text = existing is null
            ? "세션을 저장했습니다. 시작 시 자동 연결하지 않습니다."
            : "세션을 수정했습니다. 시작 시 자동 연결하지 않습니다.";
        WriteEvidence("session-save.txt", dialog.SavedSession.Id + Environment.NewLine + dialog.SavedSession.Name + Environment.NewLine + dialog.SavedSession.Username + "@" + dialog.SavedSession.Host + ":" + dialog.SavedSession.Port);
    }

    private void SessionPaneMenu_Click(object sender, RoutedEventArgs e) => SetSessionPaneVisible(SessionPaneMenuItem.IsChecked);

    private void SessionPaneButton_Click(object sender, RoutedEventArgs e) => SetSessionPaneVisible(_sessionPaneCollapsed);

    private void SetSessionPaneVisible(bool visible)
    {
        if (visible)
        {
            SessionColumn.MinWidth = 160;
            SessionColumn.Width = new GridLength(_sessionPaneWidth);
            SplitterColumn.Width = new GridLength(4);
            SessionPane.Visibility = Visibility.Visible;
            SessionSplitter.Visibility = Visibility.Visible;
            _sessionPaneCollapsed = false;
        }
        else
        {
            if (SessionColumn.ActualWidth > 40) _sessionPaneWidth = SessionColumn.ActualWidth;
            SessionColumn.MinWidth = 0;
            SessionColumn.Width = new GridLength(0);
            SplitterColumn.Width = new GridLength(0);
            SessionPane.Visibility = Visibility.Collapsed;
            SessionSplitter.Visibility = Visibility.Collapsed;
            _sessionPaneCollapsed = true;
        }

        SessionPaneMenuItem.IsChecked = visible;
        SessionPaneButton.ToolTip = visible ? "세션 창 접기" : "세션 창 펼치기";
        SessionPaneButton.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, visible ? "세션 창" : "세션 창 펼치기");
    }

    private async void CopyMenu_Click(object sender, RoutedEventArgs e)
    {
        var copyView = ViewFor(_activeSession) ?? FocusedPane()?.TerminalView;
        if (copyView?.CoreWebView2 is null) return;
        var json = await copyView.CoreWebView2.ExecuteScriptAsync("window.ncurityGetSelection()");
        var text = JsonSerializer.Deserialize<string>(json) ?? "";
        if (string.IsNullOrEmpty(text))
        {
            StatusText.Text = "복사할 터미널 선택이 없습니다.";
            return;
        }
        Clipboard.SetText(text);
        StatusText.Text = "터미널 선택을 복사했습니다.";
        WriteEvidence("clipboard-copy.txt", text);
        await FocusTerminalAsync();
    }

    private async void PasteMenu_Click(object sender, RoutedEventArgs e)
    {
        if (!Clipboard.ContainsText())
        {
            StatusText.Text = "클립보드에 텍스트가 없습니다.";
            return;
        }
        await PasteToTerminalAsync(Clipboard.GetText());
        StatusText.Text = "클립보드 텍스트를 터미널에 붙여넣었습니다.";
        await FocusTerminalAsync();
    }

    private async void SelectAllMenu_Click(object sender, RoutedEventArgs e)
    {
        var selectView = ViewFor(_activeSession) ?? FocusedPane()?.TerminalView;
        if (selectView?.CoreWebView2 is null) return;
        await selectView.CoreWebView2.ExecuteScriptAsync("window.ncuritySelectAll()");
        StatusText.Text = "터미널 내용을 모두 선택했습니다.";
    }

    private HwndSource? _hwndSource;

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        ApplyTitleBarTheme();
        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
        InstallScreenshotForwarder();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int wmSettingChange = 0x001A;
        const int wmThemeChanged = 0x031A;
        if (msg is wmSettingChange or wmThemeChanged)
        {
            if (ThemeManager.Mode == ChromeThemeMode.System)
                ThemeManager.ApplySystemTheme();
            ApplyTitleBarTheme();
            ApplyTerminalChrome();
            _ = ApplyTerminalThemeAsync();
        }
        return IntPtr.Zero;
    }

    private void ApplyTitleBarTheme()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var dark = ThemeManager.IsChromeLight() ? 0 : 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        var round = 2;
        _ = DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppPaths.EvidenceDirectory);
        WriteEvidence("startup.txt", "auto-connect=false" + Environment.NewLine);

        _store = new SqliteTerminalStore(AppPaths.DatabasePath);
        EnsureLocalLabSession(_store);
        PersistKnownFolders(_store);
        HighlightProfileLoader.EnsureOriginals(_store);
        ApplyHighlightProfile(LoadActiveHighlightProfile(_store));
        ReloadSessions();
        AssertNoPasswordColumn(_store);

        StatusText.Text = "시작 시 자동 연결하지 않습니다. 세션을 연결하거나 시작 화면에 ssh / sftp / serial / rdp 명령을 입력하십시오.";
        EnsureLayout();
        ApplyTerminalChrome();
        FocusedPane()?.ShowStart();
        FocusedPane()?.FocusCommand();
        WriteEvidence("sessions.txt", string.Join(Environment.NewLine, _store.ListSessions().Select(s => s.Name + "  " + SessionDetail.Format(s))));

        try
        {
            var userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NCURITY Terminal",
                "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
            _webEnv = env;
            ApplyTerminalChrome();
            foreach (var pane in AllPanes())
                await pane.EnsureTerminalAsync(env, TerminalView_WebMessageReceived, TerminalView_KeyDown);
        }
        catch (Exception ex)
        {
            StatusText.Text = "터미널 엔진을 시작하지 못했습니다: " + ex.Message;
            WriteEvidence("webview-error.txt", ex.ToString());
        }
    }

    private async void Window_Closed(object? sender, EventArgs e)
    {
        RemoveScreenshotForwarder();
        await DisconnectAllAsync();
        _store?.Dispose();
    }

    private void ReloadSessions(string? selectId = null)
    {
        if (_store is null) return;
        var query = SessionSearchBox?.Text?.Trim() ?? "";
        var sessions = _store.ListSessions()
            .Where(session => MatchesSearch(session, query))
            .ToList();
        var folderNames = _store.ListFolders().ToList();
        foreach (var session in sessions)
        {
            var folder = string.IsNullOrWhiteSpace(session.Folder) ? "기본" : session.Folder;
            if (!folderNames.Contains(folder, StringComparer.CurrentCulture))
            {
                _store.SaveFolder(folder);
                folderNames.Add(folder);
            }
        }
        var folders = folderNames
            .Select(name =>
            {
                var folder = new SessionTreeNode { Title = name, IsFolder = true };
                foreach (var session in sessions
                    .Where(s => string.Equals(string.IsNullOrWhiteSpace(s.Folder) ? "기본" : s.Folder, name, StringComparison.CurrentCulture))
                    .OrderByDescending(s => s.Favorite)
                    .ThenBy(s => s.Name, StringComparer.CurrentCulture))
                {
                    folder.Children.Add(new SessionTreeNode
                    {
                        Title = session.Favorite ? "★ " + session.Name : session.Name,
                        Session = session,
                        IsLive = _liveSessions.Any(live => live.Profile.Id == session.Id)
                    });
                }
                return folder;
            })
            .ToList();

        SessionTree.ItemsSource = folders;
        SessionCountText.Text = sessions.Count + "개";
        _selectedSession = null;
        if (sessions.Count == 0) return;

        var targetId = selectId ?? sessions[0].Id;
        Dispatcher.BeginInvoke(() => SelectSessionNode(targetId), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void SelectSessionNode(string sessionId)
    {
        foreach (var folder in SessionTree.Items.OfType<SessionTreeNode>())
        {
            var folderItem = SessionTree.ItemContainerGenerator.ContainerFromItem(folder) as TreeViewItem;
            if (folderItem is null) continue;
            folderItem.IsExpanded = true;
            folderItem.UpdateLayout();
            foreach (var child in folder.Children)
            {
                if (child.Session?.Id != sessionId) continue;
                var childItem = folderItem.ItemContainerGenerator.ContainerFromItem(child) as TreeViewItem;
                if (childItem is null) continue;
                childItem.IsSelected = true;
                childItem.BringIntoView();
                _selectedSession = child.Session;
                return;
            }
        }
    }

    private static void EnsureLocalLabSession(SqliteTerminalStore store)
    {
        var key = AppPaths.LabPrivateKeyPath;
        if (key is null) return;
        if (store.ListSessions().Any(s => s.Id == "local-lab") &&
            store.ListSessions().Any(s => s.Id == "local-lab-2")) return;
        if (store.ListSessions().Any(s => s.Id == "local-lab"))
        {
            var existing = store.ListSessions().First(s => s.Id == "local-lab");
            if (!store.ListSessions().Any(s => s.Id == "local-lab-2"))
            {
                store.SaveSession(new SessionProfile
                {
                    Id = "local-lab-2",
                    Name = "로컬 시험 2",
                    Folder = existing.Folder,
                    Host = existing.Host,
                    Port = existing.Port,
                    Username = existing.Username,
                    AuthMethod = SessionAuthMethod.PublicKey,
                    PrivateKeyPath = existing.PrivateKeyPath,
                    CreatedUtc = DateTimeOffset.UtcNow,
                    UpdatedUtc = DateTimeOffset.UtcNow
                });
            }
            return;
        }

        var now = DateTimeOffset.UtcNow;
        store.SaveSession(new SessionProfile
        {
            Id = "local-lab",
            Name = "로컬 시험",
            Folder = "시험",
            Host = LocalTestPolicy.Host,
            Port = LocalTestPolicy.Port,
            Username = "ncuritytest",
            AuthMethod = SessionAuthMethod.PublicKey,
            PrivateKeyPath = key,
            CreatedUtc = now,
            UpdatedUtc = now
        });
        store.SaveSession(new SessionProfile
        {
            Id = "local-lab-2",
            Name = "로컬 시험 2",
            Folder = "시험",
            Host = LocalTestPolicy.Host,
            Port = LocalTestPolicy.Port,
            Username = "ncuritytest",
            AuthMethod = SessionAuthMethod.PublicKey,
            PrivateKeyPath = key,
            CreatedUtc = now,
            UpdatedUtc = now
        });
    }

    private static void PersistKnownFolders(SqliteTerminalStore store)
    {
        foreach (var folder in store.ListFolders())
            store.SaveFolder(folder);
    }

    private static HighlightProfile LoadActiveHighlightProfile(SqliteTerminalStore store)
    {
        var id = HighlightProfileLoader.LoadActiveId();
        if (store.ListHighlightProfiles().Any(p => p.Id == id))
            return store.LoadHighlightProfile(id);
        if (store.ListHighlightProfiles().Any(p => p.Id == "ejes-original"))
            return store.LoadHighlightProfile("ejes-original");
        return HighlightProfiles.Off();
    }

    private void ApplyHighlightProfile(HighlightProfile profile)
    {
        _highlightEngine = profile.Rules.Count == 0 ? null : new HighlightEngine(profile);
        HighlightProfileLoader.SaveActiveId(profile.Id);
        StatusText.Text = profile.Id == "highlight-off"
            ? "하이라이트를 껐습니다. 수신 데이터와 복사 텍스트는 바꾸지 않습니다."
            : "하이라이트 프로필: " + profile.Name;
        WriteEvidence("highlight-profile.txt", profile.Id + Environment.NewLine + profile.Name + Environment.NewLine + profile.Rules.Count);
    }

    private static void SaveSessionPassword(string sessionId, string password)
    {
        if (AppSettings.Current.PrivacyMode || string.IsNullOrEmpty(password)) return;
        CredentialVault.Save(sessionId, password);
    }

    private static void AssertNoPasswordColumn(SqliteTerminalStore store)
    {
        var columns = store.SessionColumnNames();
        if (columns.Any(c => c.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                             c.Contains("secret", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("SQLite sessions table must not store passwords.");
        }
    }

    private async Task ConnectSelectedSessionAsync()
    {
        if (_selectedSession is null)
        {
            StatusText.Text = "연결할 세션을 선택하십시오.";
            return;
        }

        await ConnectSessionAsync(_selectedSession, openSftp: false);
    }

    private async Task ConnectSessionAsync(SessionProfile session, bool openSftp, bool forceNew = false, string? password = null)
    {
        var existing = _liveSessions.FirstOrDefault(s => s.Profile.Id == session.Id);
        if (existing is not null && !forceNew)
        {
            await ActivateSessionAsync(existing);
            if (openSftp) await OpenSftpForActiveAsync();
            return;
        }

        try
        {
            StatusText.Text = "연결 중...";

            if (session.Protocol == SessionProtocol.Rdp)
            {
                if (openSftp)
                {
                    StatusText.Text = "SFTP는 SSH 연결 후에 열 수 있습니다.";
                    return;
                }
                var rdpPassword = password;
                if (string.IsNullOrEmpty(rdpPassword) && !AppSettings.Current.PrivacyMode)
                    rdpPassword = CredentialVault.TryRead(session.Id);
                var pane = new RdpPane(session.Host, session.Port, session.Username, rdpPassword);
                var rdpLive = new LiveRdpSession
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Profile = session,
                    Pane = pane
                };
                pane.StartCompleted += (ok, message) =>
                {
                    _ = Dispatcher.InvokeAsync(async () =>
                    {
                        StatusText.Text = message;
                        if (!ok && _liveSessions.Contains(rdpLive))
                            await DisconnectLiveAsync(rdpLive);
                    });
                };
                pane.SessionEnded += message =>
                {
                    _ = Dispatcher.InvokeAsync(async () =>
                        await EndRemoteSessionAsync(rdpLive, message));
                };
                rdpLive.LogPath = SessionLog.Start(session);
                _liveSessions.Add(rdpLive);
                await ActivateSessionAsync(rdpLive);
                RefreshLiveSessionUi();
                StatusText.Text = "RDP 연결 중  " + session.Host + ":" + session.Port;
                WriteEvidence("rdp-launch.txt", session.Host + ":" + session.Port + Environment.NewLine + "embedded");
                return;
            }

            if (session.Protocol == SessionProtocol.Serial)
            {
                if (openSftp)
                {
                    StatusText.Text = "SFTP는 SSH 연결 후에 열 수 있습니다.";
                    return;
                }
                var serial = new SerialConsoleConnection(session.SerialPort, session.BaudRate);
                serial.Open();
                var serialLive = new LiveSerialSession
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Profile = session,
                    Connection = serial
                };
                serialLive.LogPath = SessionLog.Start(session);
                _liveSessions.Add(serialLive);
                await ActivateSessionAsync(serialLive);
                RefreshLiveSessionUi();
                StatusText.Text = "연결됨  Serial  " + session.SerialPort + "  " + session.BaudRate;
                WriteEvidence("connected.txt", StatusText.Text);
                WriteEvidence("read-loop.txt", "started-serial");
                _ = ReadLoopAsync(serialLive);
                await FocusTerminalAsync();
                return;
            }

            if (session.Protocol is SessionProtocol.Ssh or SessionProtocol.Sftp)
            {
                var filled = PromptMissingLogin(session, password);
                if (filled is null)
                {
                    StatusText.Text = "연결을 취소했습니다.";
                    return;
                }
                session = filled.Value.Session;
                password = filled.Value.Password;
            }

            var trusted = _store!.GetKnownHostFingerprint(session.Host, session.Port);
            var savedPassword = AppSettings.Current.PrivacyMode ? null : CredentialVault.TryRead(session.Id);
            if (string.IsNullOrEmpty(savedPassword) && !string.IsNullOrEmpty(password))
                savedPassword = password;
            var savedPassphrase = AppSettings.Current.PrivacyMode ? null : CredentialVault.TryRead(session.Id + ":key");
            var connection = await SshShellConnection.ConnectAsync(new SshConnectRequest
            {
                Session = session,
                Password = savedPassword,
                Passphrase = savedPassphrase,
                TrustedFingerprintSha256 = trusted,
                AcceptUnknownHostKey = trusted is null,
                AskKeyboardInteractive = challenge =>
                {
                    if (challenge.Fields.Count == 0 &&
                        string.IsNullOrWhiteSpace(challenge.Instruction) &&
                        string.IsNullOrWhiteSpace(challenge.Name))
                        return Task.FromResult<IReadOnlyList<string>?>(Array.Empty<string>());
                    return Dispatcher.InvokeAsync(() => KeyboardInteractiveWindow.Ask(this, challenge)).Task;
                },
                AskPassword = () => Dispatcher.InvokeAsync(() => PromptPassword(this, session.Id)).Task,
                AskPassphrase = () => Dispatcher.InvokeAsync(() => PromptPassword(this, session.Id + ":key", "키 암호")).Task
            });

            if (trusted is null)
                _store.SaveKnownHost(session.Host, session.Port, connection.ServerFingerprintSha256);

            if (session.Protocol != SessionProtocol.Sftp)
                await connection.OpenShellAsync();
            await connection.StartConfiguredForwardsAsync(session);
            var live = new LiveSshSession
            {
                Id = Guid.NewGuid().ToString("N"),
                Profile = session,
                Connection = connection
            };
            live.LogPath = SessionLog.Start(session);
            _liveSessions.Add(live);
            await ActivateSessionAsync(live);
            RefreshLiveSessionUi();
            StatusText.Text = session.Protocol == SessionProtocol.Sftp
                ? $"SFTP 연결됨  {session.Username}@{session.Host}:{session.Port}"
                : $"연결됨  {session.Username}@{session.Host}:{session.Port}  지문 {connection.ServerFingerprintSha256}";
            WriteEvidence("connected.txt", StatusText.Text + Environment.NewLine + session.AuthMethod);
            if (session.Protocol != SessionProtocol.Sftp)
            {
                WriteEvidence("read-loop.txt", "started");
                _ = ReadLoopAsync(live);
            }
            else WriteEvidence("read-loop.txt", "watch-sftp");
            _ = WatchRemoteCloseAsync(live);
            if (session.Protocol == SessionProtocol.Sftp || openSftp) await OpenSftpForActiveAsync();
            else await FocusTerminalAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "연결 실패: " + ex.Message;
            WriteEvidence("connect-error.txt", ex.ToString());
        }
    }

    private async void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        await DisconnectActiveAsync();
        StatusText.Text = _liveSessions.Count == 0
            ? "연결이 끊어졌습니다. 시작 시 자동 연결하지 않습니다."
            : "현재 세션 연결을 끊었습니다.";
    }

    private async Task DisconnectActiveAsync()
    {
        if (_activeSession is null) return;
        await DisconnectLiveAsync(_activeSession);
    }

    private async Task DisconnectLiveAsync(ILiveTerminalSession closing)
    {
        if (!_liveSessions.Contains(closing)) return;
        closing.ReadCts.Cancel();
        await closing.DisposeAsync();
        _liveSessions.Remove(closing);
        RemoveSessionTab(closing);
        if (ReferenceEquals(_activeSession, closing))
            _activeSession = FocusedPane()?.ActiveSession ?? _liveSessions.LastOrDefault();
        await CloseSftpPaneAsync(closing.Id);
        var pane = FocusedPane();
        if (pane is not null) await ShowPaneAsync(pane);
        RefreshLiveSessionUi();
        ApplyBroadcastIndicators();
    }

    private async Task EndRemoteSessionAsync(ILiveTerminalSession live, string status)
    {
        if (!_liveSessions.Contains(live) || !_endingSessions.Add(live.Id)) return;
        try
        {
            await DisconnectLiveAsync(live);
            StatusText.Text = status;
            WriteEvidence("remote-closed.txt", live.Title + Environment.NewLine + status);
        }
        finally
        {
            _endingSessions.Remove(live.Id);
        }
    }

    private async Task WatchRemoteCloseAsync(ILiveTerminalSession live)
    {
        var disconnected = live.Ssh?.Disconnected ?? CancellationToken.None;
        if (!disconnected.CanBeCanceled) return;
        try
        {
            await Task.Delay(Timeout.Infinite, disconnected).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        if (live.ReadCts.IsCancellationRequested) return;
        await Dispatcher.InvokeAsync(async () =>
            await EndRemoteSessionAsync(live, live.Title + " 연결이 끊어졌습니다.")).Task.Unwrap();
    }

    private async Task DisconnectAllAsync()
    {
        foreach (var live in _liveSessions.ToList())
        {
            live.ReadCts.Cancel();
            await live.DisposeAsync();
        }
        _liveSessions.Clear();
        _activeSession = null;
        foreach (var id in _sftpPanes.Keys.ToList())
            await CloseSftpPaneAsync(id);
        RefreshLiveSessionUi();
    }

    private async Task OpenSftpForActiveAsync()
    {
        if (_activeSession is null || !_activeSession.SupportsSftp || _activeSession.Ssh is null)
        {
            StatusText.Text = "SFTP는 SSH 연결 후에 열 수 있습니다.";
            return;
        }

        try
        {
            var local = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "ncurity-windows-lab",
                "sftp-local");
            Directory.CreateDirectory(local);
            if (!_sftpPanes.TryGetValue(_activeSession.Id, out var pane))
            {
                var sftp = await _activeSession.Ssh.OpenSftpAsync();
                pane = new SftpPane(sftp, local, allowBackToTerminal: _activeSession.Profile.Protocol != SessionProtocol.Sftp, _activeSession.Profile, _activeSession.Ssh);
                var sessionId = _activeSession.Id;
                pane.BackToTerminalRequested += (_, _) =>
                {
                    var host = AllPanes().FirstOrDefault(p => p.Contains(sessionId));
                    if (host is not null) host.ShowTerminal();
                };
                _sftpPanes[_activeSession.Id] = pane;
            }
            var target = PaneFor(_activeSession) ?? FocusedPane();
            target?.ShowSftp(pane);
            StatusText.Text = _activeSession.Profile.Protocol == SessionProtocol.Sftp
                ? "SFTP를 이 창 안에서 열었습니다."
                : "SFTP를 이 창 안에서 열었습니다. SSH 셸은 유지됩니다.";
            WriteEvidence("sftp-open.txt", "opened-in-main-window");
        }
        catch (Exception ex)
        {
            StatusText.Text = "SFTP를 열지 못했습니다: " + ex.Message;
            WriteEvidence("sftp-error.txt", ex.ToString());
        }
    }

    private async Task ReadLoopAsync(ILiveTerminalSession live)
    {
        var buffer = new byte[4096];
        try
        {
            while (!live.ReadCts.IsCancellationRequested)
            {
                var (eof, read) = await live.ReadAsync(buffer, live.ReadCts.Token);
                if (read > 0)
                {
                    var chunk = buffer.AsSpan(0, read).ToArray();
                    var text = SessionEncoding.For(live.Profile.Encoding).GetString(chunk);
                    live.Output.Append(text);
                    SessionLog.Append(live.LogPath, text);
                    if (IsSessionVisible(live))
                    {
                        await WriteTerminalAsync(live, chunk);
                        await ApplyHighlightsAsync(live);
                    }
                }
                if (eof)
                {
                    var status = live.Profile.Protocol == SessionProtocol.Serial
                        ? "시리얼 연결이 끊어졌습니다. USB를 뽑아도 앱은 종료되지 않습니다."
                        : live.Title + " 연결이 끊어졌습니다.";
                    await Dispatcher.InvokeAsync(async () =>
                        await EndRemoteSessionAsync(live, status)).Task.Unwrap();
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            WriteEvidence("read-loop-error.txt", ex.ToString());
            await Dispatcher.InvokeAsync(async () =>
                await EndRemoteSessionAsync(live, "셸 수신 오류: " + ex.Message)).Task.Unwrap();
        }
    }

    private async Task ActivateSessionAsync(ILiveTerminalSession live)
    {
        _activeSession = live;
        if (PaneFor(live) is null) AttachSessionToFocusedPane(live);
        var pane = PaneFor(live) ?? FocusedPane();
        if (pane is not null)
        {
            _focusedPane = pane;
            pane.Select(live.Id);
        }
        DisconnectButton.IsEnabled = true;
        SftpMenuItem.IsEnabled = true;
        if (pane is not null) await ShowSessionInPaneAsync(live, pane);
        foreach (var other in AllPanes())
        {
            if (ReferenceEquals(other, pane)) continue;
            if (other.ActiveSession is { } shown)
                await ShowSessionInPaneAsync(shown, other);
        }
        await FocusTerminalAsync();
        RefreshLiveSessionUi();
        ApplyBroadcastIndicators();
    }

    private async Task CloseSftpPaneAsync(string sessionId)
    {
        if (!_sftpPanes.Remove(sessionId, out var pane)) return;
        foreach (var host in AllPanes())
        {
            if (ReferenceEquals(host.SftpSurface.Content, pane))
            {
                host.SftpSurface.Content = null;
                host.SftpSurface.Visibility = Visibility.Collapsed;
            }
        }
        await pane.Session.DisposeAsync();
    }

    private void RefreshLiveSessionUi()
    {
        DisconnectButton.IsEnabled = _activeSession is not null;
        SftpMenuItem.IsEnabled = true;
        ReloadSessions(_selectedSession?.Id ?? _activeSession?.Profile.Id);
    }

    private async void StartCommandRun_Click(object sender, RoutedEventArgs e) => await RunStartCommandAsync();

    private async void StartCommand_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        await RunStartCommandAsync();
    }

    private async Task RunStartCommandAsync()
    {
        var commandText = (_commandPane ?? FocusedPane())?.CommandText ?? "";
        if (!StartCommandParser.TryParse(commandText, out var command, out var error) || command is null)
        {
            StatusText.Text = error;
            return;
        }

        SessionProfile session;
        if (command.Verb == "serial")
        {
            session = _store?.ListSessions().FirstOrDefault(s =>
                s.Protocol == SessionProtocol.Serial &&
                string.Equals(s.SerialPort, command.Host, StringComparison.OrdinalIgnoreCase) &&
                s.BaudRate == command.BaudRate)
                ?? new SessionProfile
                {
                    Id = "adhoc-serial-" + command.Host + "-" + command.BaudRate,
                    Name = command.Host + " " + command.BaudRate,
                    Folder = "시작",
                    Host = command.Host,
                    Port = command.BaudRate,
                    Username = "serial",
                    Protocol = SessionProtocol.Serial,
                    SerialPort = command.Host,
                    BaudRate = command.BaudRate,
                    CreatedUtc = DateTimeOffset.UtcNow,
                    UpdatedUtc = DateTimeOffset.UtcNow
                };
            WriteEvidence("start-command.txt", "serial " + command.Host + " " + command.BaudRate);
            await ConnectSessionAsync(session, openSftp: false, forceNew: true);
            return;
        }

        if (command.Verb == "rdp")
        {
            session = _store?.ListSessions().FirstOrDefault(s =>
                s.Protocol == SessionProtocol.Rdp &&
                string.Equals(s.Host, command.Host, StringComparison.OrdinalIgnoreCase) &&
                s.Port == command.Port)
                ?? new SessionProfile
                {
                    Id = "adhoc-rdp-" + command.Host + ":" + command.Port,
                    Name = "RDP " + command.Host,
                    Folder = "시작",
                    Host = command.Host,
                    Port = command.Port,
                    Username = "",
                    Protocol = SessionProtocol.Rdp,
                    CreatedUtc = DateTimeOffset.UtcNow,
                    UpdatedUtc = DateTimeOffset.UtcNow
                };
            WriteEvidence("start-command.txt", "rdp " + command.Host + ":" + command.Port);
            await ConnectSessionAsync(session, openSftp: false, forceNew: true);
            return;
        }

        var want = command.Verb == "sftp" ? SessionProtocol.Sftp : SessionProtocol.Ssh;
        var match = _store?.ListSessions().FirstOrDefault(s =>
            s.Protocol == want &&
            string.Equals(s.Username, command.Username, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(s.Host, command.Host, StringComparison.OrdinalIgnoreCase) &&
            s.Port == command.Port);

        session = match ?? new SessionProfile
        {
            Id = "adhoc-" + command.Verb + "-" + command.Username + "@" + command.Host + ":" + command.Port,
            Name = (command.Verb == "sftp" ? "SFTP " : "") + command.Username + "@" + command.Host,
            Folder = "시작",
            Host = command.Host,
            Port = command.Port,
            Username = command.Username,
            AuthMethod = SessionAuthMethod.KeyboardInteractiveThenPassword,
            Protocol = want,
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow
        };

        WriteEvidence("start-command.txt", command.Verb + " " + command.Username + "@" + command.Host + ":" + command.Port);
        await ConnectSessionAsync(session, openSftp: command.Verb == "sftp", forceNew: true);
    }

    private async void SerialMenu_Click(object sender, RoutedEventArgs e) =>
        await OpenQuickConnectAsync(SessionProtocol.Serial);

    private async void RdpMenu_Click(object sender, RoutedEventArgs e) =>
        await OpenQuickConnectAsync(SessionProtocol.Rdp);

    private async void SshQuickConnect_Click(object sender, RoutedEventArgs e) =>
        await OpenQuickConnectAsync(SessionProtocol.Ssh);

    private async void SftpQuickConnect_Click(object sender, RoutedEventArgs e) =>
        await OpenQuickConnectAsync(SessionProtocol.Sftp);

    private async void RdpQuickConnect_Click(object sender, RoutedEventArgs e) =>
        await OpenQuickConnectAsync(SessionProtocol.Rdp);

    private async Task OpenQuickConnectAsync(SessionProtocol protocol)
    {
        var dialog = new QuickConnectWindow(protocol) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Session is null) return;
        await ConnectSessionAsync(dialog.Session, openSftp: protocol == SessionProtocol.Sftp, forceNew: true, password: dialog.Password);
    }

    private void BroadcastMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_broadcastOn)
        {
            TurnBroadcastOff();
            return;
        }

        _broadcastOn = true;
        ApplyBroadcastIndicators();
        StatusText.Text = "모든 세션으로 보내기가 켜졌습니다. 한 SSH 터미널에 입력하면 대상 세션에도 전달됩니다.";
        WriteEvidence("broadcast-on.txt", string.Join(Environment.NewLine, BroadcastTargets().Select(t => t.Profile.Name)));
    }

    private void TurnBroadcastOff()
    {
        _broadcastOn = false;
        ApplyBroadcastIndicators();
        StatusText.Text = "모든 세션으로 보내기를 껐습니다.";
    }

    private void ApplyBroadcastIndicators()
    {
        foreach (var pane in AllPanes())
            pane.SetBroadcastOn(_broadcastOn);
        BroadcastButton.Content = _broadcastOn ? "모든 세션으로 보내기 켜짐" : "모든 세션으로 보내기";
        var look = BroadcastLook.ForChrome();
        BroadcastButton.Background = _broadcastOn
            ? FreezeBrush(look.Fill)
            : (System.Windows.Media.Brush)FindResource("UiElevatedBrush");
        BroadcastButton.BorderBrush = _broadcastOn
            ? FreezeBrush(look.Border)
            : (System.Windows.Media.Brush)FindResource("UiBorderBrush");
        BroadcastButton.Foreground = _broadcastOn
            ? FreezeBrush(look.Text)
            : (System.Windows.Media.Brush)FindResource("UiTextBrush");
        BroadcastButton.FontWeight = _broadcastOn ? FontWeights.Bold : FontWeights.SemiBold;
    }

    private static System.Windows.Media.SolidColorBrush FreezeBrush(System.Windows.Media.Color color)
    {
        var brush = new System.Windows.Media.SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private List<ILiveTerminalSession> BroadcastTargets() =>
        _liveSessions.Where(s => s.IsOpen && s.Profile.Protocol == SessionProtocol.Ssh).ToList();

    private async Task ForwardBroadcastAsync(ILiveTerminalSession source, string data)
    {
        if (!_broadcastOn || source.Profile.Protocol != SessionProtocol.Ssh || string.IsNullOrEmpty(data))
            return;

        foreach (var target in BroadcastTargets())
        {
            if (ReferenceEquals(target, source) || !target.IsOpen) continue;
            await target.WriteAsync(data);
        }
    }

    private async void TerminalView_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            var type = root.GetProperty("type").GetString();
            switch (type)
            {
                case "ready":
                    var readyPane = PaneForSender(sender);
                    if (readyPane is not null) readyPane.TerminalReady = true;
                    WriteEvidence("terminal-ready.txt", "ready");
                    await ApplyTerminalThemeAsync();
                    break;
                case "shortcut":
                    await HandleAppShortcutAsync(root.GetProperty("data").GetString() ?? "");
                    break;
                case "input":
                    var target = SessionForSender(sender) ?? _activeSession;
                    if (target is { IsOpen: true })
                    {
                        _activeSession = target;
                        var data = root.GetProperty("data").GetString() ?? "";
                        AppendEvidence("terminal-input.txt", data);
                        await target.WriteAsync(data);
                        await ForwardBroadcastAsync(target, data);
                    }
                    break;
                case "ime":
                    var imeKind = root.GetProperty("kind").GetString() ?? "";
                    var imeData = root.TryGetProperty("data", out var imeDataEl) ? imeDataEl.GetString() ?? "" : "";
                    var imeValue = root.TryGetProperty("value", out var imeValueEl) ? imeValueEl.GetString() ?? "" : "";
                    AppendEvidence("ime-events.txt", imeKind + " data=" + imeData + " value=" + imeValue);
                    break;
                case "resize":
                    var resizeTarget = SessionForSender(sender) ?? _activeSession;
                    if (resizeTarget is { IsOpen: true })
                    {
                        var cols = root.GetProperty("cols").GetInt32();
                        var rows = root.GetProperty("rows").GetInt32();
                        if (cols > 1 && rows > 0) resizeTarget.SetTerminalSize(cols, rows);
                    }
                    break;
                case "copy":
                    var copy = root.GetProperty("data").GetString() ?? "";
                    Clipboard.SetText(copy);
                    WriteEvidence("clipboard-copy.txt", copy);
                    StatusText.Text = "터미널 선택을 복사했습니다.";
                    break;
                case "paste-request":
                    if (Clipboard.ContainsText())
                    {
                        var paste = Clipboard.GetText();
                        await PasteToTerminalAsync(paste);
                        StatusText.Text = "클립보드 텍스트를 터미널에 붙여넣었습니다.";
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            WriteEvidence("webmessage-error.txt", ex.ToString());
        }
    }

    private Task WriteTerminalAsync(byte[] chunk) =>
        _activeSession is null ? Task.CompletedTask : WriteTerminalAsync(_activeSession, chunk);

    private async Task WriteTerminalAsync(ILiveTerminalSession live, byte[] chunk)
    {
        var pane = AllPanes().FirstOrDefault(p => string.Equals(p.DisplayedSessionId, live.Id, StringComparison.Ordinal) && ReferenceEquals(p.ActiveSession, live));
        var view = pane?.TerminalView;
        if (view?.CoreWebView2 is null || !IsViewReady(view)) return;
        var b64 = Convert.ToBase64String(chunk);
        await Dispatcher.InvokeAsync(async () =>
        {
            if (pane is null || !string.Equals(pane.DisplayedSessionId, live.Id, StringComparison.Ordinal)) return;
            if (view.CoreWebView2 is null) return;
            var seqJson = await view.CoreWebView2.ExecuteScriptAsync($"window.ncurityWrite({JsonSerializer.Serialize(b64)}, {pane.DisplayToken})");
            if (!int.TryParse(seqJson, out var seq) || seq <= 0) return;
            var started = Environment.TickCount64;
            while (Environment.TickCount64 - started < 2000)
            {
                if (view.CoreWebView2 is null) return;
                var doneJson = await view.CoreWebView2.ExecuteScriptAsync("window.ncurityWriteDoneSeq()");
                if (int.TryParse(doneJson, out var done) && done >= seq) return;
                await Task.Delay(8);
            }
        }).Task.Unwrap();
    }

    private Task ApplyHighlightsAsync() =>
        _activeSession is null ? Task.CompletedTask : ApplyHighlightsAsync(_activeSession);

    private async Task ApplyHighlightsAsync(ILiveTerminalSession live)
    {
        var pane = AllPanes().FirstOrDefault(p => ReferenceEquals(p.ActiveSession, live));
        var view = pane?.TerminalView ?? ViewFor(live);
        if (_highlightEngine is null || view?.CoreWebView2 is null || !IsViewReady(view)) return;
        var palette = pane is null ? TerminalTheme.CurrentPalette() : PaletteForPane(pane);
        try
        {
            await Dispatcher.InvokeAsync(async () =>
            {
                var json = await view.CoreWebView2.ExecuteScriptAsync("window.ncurityBufferLines()");
                var lines = JsonSerializer.Deserialize<string[]>(json) ?? [];
                var mapped = new List<object>();
                var evidence = new List<string>();
                for (var line = 0; line < lines.Length; line++)
                {
                    var spans = _highlightEngine.HighlightVisible(lines[line] ?? "");
                    foreach (var span in spans)
                    {
                        var background = HighlightEngine.VisibleBackground(span.BackgroundHex, span.ColorHex, palette.Background);
                        var against = background ?? palette.Background;
                        var color = HighlightEngine.EnsureContrast(span.ColorHex, against);
                        mapped.Add(new { line, start = span.Start, length = span.Length, color, background });
                        evidence.Add(span.Keyword + " " + color);
                    }
                }
                var payload = JsonSerializer.Serialize(mapped);
                var countJson = await view.CoreWebView2.ExecuteScriptAsync($"window.ncurityApplyHighlights({payload})");
                WriteEvidence("highlight-spans.txt", mapped.Count + Environment.NewLine + string.Join(Environment.NewLine, evidence));
                WriteEvidence("highlight-applied.txt", countJson);
                WriteEvidence("highlight-snapshot.txt", string.Join(Environment.NewLine, lines));
            }).Task.Unwrap();
        }
        catch (Exception ex)
        {
            WriteEvidence("highlight-error.txt", ex.ToString());
        }
    }

    private async Task FocusTerminalAsync()
    {
        var view = ViewFor(_activeSession) ?? FocusedPane()?.TerminalView;
        if (view?.CoreWebView2 is null) return;
        await view.CoreWebView2.ExecuteScriptAsync("window.ncurityFocus()");
        view.Focus();
    }

    private async Task PasteToTerminalAsync(string text)
    {
        var pasteView = ViewFor(_activeSession) ?? FocusedPane()?.TerminalView;
        if (pasteView?.CoreWebView2 is null) return;
        await pasteView.CoreWebView2.ExecuteScriptAsync($"window.ncurityPaste({JsonSerializer.Serialize(text)})");
        WriteEvidence("clipboard-paste.txt", text);
    }

    private static string? PromptText(Window owner, string title, string label, string initial)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 420,
            Height = 230,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush"),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, title);
        var box = new TextBox
        {
            Text = initial,
            Margin = new Thickness(16, 8, 16, 12)
        };
        ApplyPromptField(box);
        System.Windows.Automation.AutomationProperties.SetName(box, "폴더 이름 입력");
        var labelBlock = new TextBlock { Text = label, Margin = new Thickness(16, 16, 16, 0), Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush") };
        var ok = new Button
        {
            Content = "확인",
            MinWidth = 88,
            Height = 34,
            Margin = new Thickness(0, 0, 8, 16),
            IsDefault = true,
            Style = (Style)Application.Current.FindResource("PrimaryButton")
        };
        var cancel = new Button
        {
            Content = "취소",
            MinWidth = 88,
            Height = 34,
            Margin = new Thickness(0, 0, 16, 16),
            IsCancel = true
        };
        System.Windows.Automation.AutomationProperties.SetName(ok, "확인");
        System.Windows.Automation.AutomationProperties.SetName(cancel, "취소");
        string? result = null;
        ok.Click += (_, _) => { result = box.Text; dialog.DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(labelBlock, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(labelBlock);
        panel.Children.Add(buttons);
        panel.Children.Add(box);
        dialog.Content = panel;
        dialog.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return dialog.ShowDialog() == true ? result : null;
    }

    private static void ApplyPromptField(TextBox box)
    {
        var textBrush = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush");
        var fillBrush = (System.Windows.Media.Brush)Application.Current.FindResource("UiElevatedBrush");
        var borderBrush = (System.Windows.Media.Brush)Application.Current.FindResource("UiBorderBrush");
        box.Style = null;
        box.Foreground = textBrush;
        box.Background = fillBrush;
        box.BorderBrush = borderBrush;
        box.BorderThickness = new Thickness(1);
        box.CaretBrush = textBrush;
        box.FontSize = 13;
        box.Height = 36;
        box.MinHeight = 36;
        box.Padding = new Thickness(8, 6, 8, 6);
        box.VerticalContentAlignment = VerticalAlignment.Center;
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new System.Windows.TemplateBindingExtension(TextBox.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new System.Windows.TemplateBindingExtension(TextBox.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new System.Windows.TemplateBindingExtension(TextBox.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new System.Windows.TemplateBindingExtension(TextBox.PaddingProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        border.SetValue(Border.SnapsToDevicePixelsProperty, true);
        var host = new FrameworkElementFactory(typeof(ScrollViewer));
        host.Name = "PART_ContentHost";
        host.SetValue(ScrollViewer.FocusableProperty, false);
        host.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
        host.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        border.AppendChild(host);
        box.Template = new ControlTemplate(typeof(TextBox)) { VisualTree = border };
    }

    private static string? PromptChoice(Window owner, string title, string label, IReadOnlyList<string> choices, string current)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            MinHeight = 210,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush"),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
        };
        var combo = new ComboBox { Margin = new Thickness(16, 8, 16, 12), MinHeight = 36, IsEditable = true };
        System.Windows.Automation.AutomationProperties.SetName(combo, "대상 폴더");
        foreach (var choice in choices) combo.Items.Add(choice);
        combo.Text = current;
        var labelBlock = new TextBlock { Text = label, Margin = new Thickness(16, 16, 16, 0), Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush") };
        var ok = new Button
        {
            Content = "이동",
            MinWidth = 88,
            Height = 34,
            Margin = new Thickness(0, 0, 8, 16),
            IsDefault = true,
            Style = (Style)Application.Current.FindResource("PrimaryButton")
        };
        var cancel = new Button
        {
            Content = "취소",
            MinWidth = 88,
            Height = 34,
            Margin = new Thickness(0, 0, 16, 16),
            IsCancel = true
        };
        string? result = null;
        ok.Click += (_, _) => { result = combo.Text; dialog.DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new DockPanel();
        DockPanel.SetDock(labelBlock, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(labelBlock);
        panel.Children.Add(buttons);
        panel.Children.Add(combo);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : null;
    }

    private (SessionProfile Session, string? Password)? PromptMissingLogin(SessionProfile session, string? password)
    {
        var needUser = string.IsNullOrWhiteSpace(session.Username);
        var needPassword = string.IsNullOrEmpty(password) &&
            session.AuthMethod is SessionAuthMethod.Password or SessionAuthMethod.KeyboardInteractiveThenPassword;
        if (!needUser)
            return (session, password);

        var fields = new List<KeyboardInteractiveField>
        {
            new() { Prompt = "사용자", Echo = true }
        };
        if (needPassword)
            fields.Add(new KeyboardInteractiveField { Prompt = "비밀번호", Echo = false });

        var answers = KeyboardInteractiveWindow.Ask(this, new KeyboardInteractiveChallenge
        {
            Name = "로그인",
            Instruction = session.Host + ":" + session.Port,
            Fields = fields
        });
        if (answers is null || answers.Count == 0 || string.IsNullOrWhiteSpace(answers[0]))
            return null;

        var username = answers[0].Trim();
        var nextPassword = password;
        if (needPassword && answers.Count > 1)
            nextPassword = answers[1];

        var prefix = session.Protocol == SessionProtocol.Sftp ? "SFTP " : "";
        return (new SessionProfile
        {
            Id = session.Id,
            Name = prefix + username + "@" + session.Host,
            Folder = session.Folder,
            Host = session.Host,
            Port = session.Port,
            Username = username,
            AuthMethod = session.AuthMethod,
            PrivateKeyPath = session.PrivateKeyPath,
            Protocol = session.Protocol,
            SerialPort = session.SerialPort,
            BaudRate = session.BaudRate,
            Favorite = session.Favorite,
            Encoding = session.Encoding,
            JumpHost = session.JumpHost,
            JumpPort = session.JumpPort,
            JumpUsername = session.JumpUsername,
            ProxyHost = session.ProxyHost,
            ProxyPort = session.ProxyPort,
            LocalForward = session.LocalForward,
            RemoteForward = session.RemoteForward,
            Theme = session.Theme,
            CreatedUtc = session.CreatedUtc,
            UpdatedUtc = session.UpdatedUtc
        }, nextPassword);
    }

    private static string? PromptPassword(Window owner, string? sessionId = null, string title = "비밀번호")
    {
        var dialog = new Window
        {
            Title = title,
            Width = 380,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush"),
            ResizeMode = ResizeMode.NoResize
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, title);
        var box = new System.Windows.Controls.PasswordBox { Margin = new Thickness(16, 16, 16, 8) };
        PasswordTab.Enable(box);
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        var save = new System.Windows.Controls.CheckBox
        {
            Content = "이 세션에 저장",
            Margin = new Thickness(16, 0, 16, 8),
            IsChecked = false
        };
        System.Windows.Automation.AutomationProperties.SetName(save, "이 세션에 저장");
        var ok = new System.Windows.Controls.Button { Content = "확인", Width = 80, Margin = new Thickness(16, 0, 16, 16), IsDefault = true };
        System.Windows.Automation.AutomationProperties.SetName(ok, "확인");
        string? result = null;
        ok.Click += (_, _) => { result = box.Password; dialog.DialogResult = true; };
        var panel = new System.Windows.Controls.DockPanel();
        System.Windows.Controls.DockPanel.SetDock(ok, System.Windows.Controls.Dock.Bottom);
        System.Windows.Controls.DockPanel.SetDock(save, System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(save);
        panel.Children.Add(box);
        dialog.Content = panel;
        dialog.Loaded += (_, _) => box.Focus();
        if (dialog.ShowDialog() != true) return null;
        if (save.IsChecked == true && !string.IsNullOrWhiteSpace(sessionId) && !string.IsNullOrEmpty(result) && !AppSettings.Current.PrivacyMode)
            CredentialVault.Save(sessionId, result);
        return result;
    }

    private static void WriteEvidence(string fileName, string content)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.EvidenceDirectory);
            File.WriteAllText(Path.Combine(AppPaths.EvidenceDirectory, fileName), content);
        }
        catch
        {
        }
    }

    private static void AppendEvidence(string fileName, string content)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.EvidenceDirectory);
            File.AppendAllText(Path.Combine(AppPaths.EvidenceDirectory, fileName), content);
        }
        catch
        {
        }
    }

    private void SessionSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        ReloadSessions(_selectedSession?.Id);

    private static bool MatchesSearch(SessionProfile session, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        return session.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || session.Folder.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || session.Host.Contains(query, StringComparison.OrdinalIgnoreCase)
            || session.Username.Contains(query, StringComparison.OrdinalIgnoreCase)
            || session.SerialPort.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void SessionFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSession is null || _store is null)
        {
            StatusText.Text = "즐겨찾기에 넣을 세션을 선택하십시오.";
            return;
        }
        var next = !_selectedSession.Favorite;
        _store.SetFavorite(_selectedSession.Id, next);
        ReloadSessions(_selectedSession.Id);
        StatusText.Text = next ? "즐겨찾기에 넣었습니다." : "즐겨찾기를 해제했습니다.";
    }

    private void ExportSessions_Click(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "세션 내보내기",
            Filter = "JSON|*.json",
            FileName = "ncurity-sessions.json"
        };
        if (dialog.ShowDialog(this) != true) return;
        File.WriteAllText(dialog.FileName, _store.ExportSessionsJson());
        StatusText.Text = "세션을 내보냈습니다. 비밀번호는 포함하지 않습니다.";
    }

    private void ImportSessions_Click(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "세션 가져오기",
            Filter = "JSON|*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var count = _store.ImportSessionsJson(File.ReadAllText(dialog.FileName));
        ReloadSessions();
        StatusText.Text = "세션 " + count + "개를 가져왔습니다. 시작 시 자동 연결하지 않습니다.";
    }

    private async void QuickCommandMenu_Click(object sender, RoutedEventArgs e)
    {
        var commands = QuickCommandStore.Load();
        var dialog = new Window
        {
            Title = "빠른 명령",
            Width = 460,
            Height = 360,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, "빠른 명령");
        var list = new System.Windows.Controls.ListBox { Margin = new Thickness(12) };
        foreach (var command in commands)
            list.Items.Add(command.Name + "  " + command.Text);
        var send = new System.Windows.Controls.Button { Content = "보내기", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var edit = new System.Windows.Controls.Button { Content = "편집", Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var close = new System.Windows.Controls.Button { Content = "닫기", Width = 80, IsCancel = true };
        send.Click += async (_, _) =>
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= commands.Count) return;
            var chosen = commands[list.SelectedIndex];
            var answer = MessageBox.Show(this, "이 명령을 현재 세션에 보낼까요?\n\n" + chosen.Text, "빠른 명령", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            if (_activeSession is not { IsOpen: true })
            {
                StatusText.Text = "명령을 보낼 연결 세션이 없습니다.";
                return;
            }
            await _activeSession.WriteAsync(chosen.Text + "\n");
            dialog.DialogResult = true;
        };
        edit.Click += (_, _) =>
        {
            var name = PromptQuick("명령 이름", "");
            if (string.IsNullOrWhiteSpace(name)) return;
            var text = PromptQuick("명령", "");
            if (string.IsNullOrWhiteSpace(text)) return;
            commands.Add(new QuickCommand { Name = name.Trim(), Text = text.Trim() });
            QuickCommandStore.Save(commands);
            list.Items.Add(name.Trim() + "  " + text.Trim());
        };
        var buttons = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
        buttons.Children.Add(send);
        buttons.Children.Add(edit);
        buttons.Children.Add(close);
        var panel = new System.Windows.Controls.DockPanel();
        System.Windows.Controls.DockPanel.SetDock(buttons, System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(list);
        dialog.Content = panel;
        dialog.ShowDialog();
        await Task.CompletedTask;
    }

    private string? PromptQuick(string title, string initial)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 160,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize
        };
        var box = new System.Windows.Controls.TextBox { Text = initial, Margin = new Thickness(16) };
        var ok = new System.Windows.Controls.Button { Content = "확인", Width = 80, Margin = new Thickness(16), IsDefault = true };
        string? result = null;
        ok.Click += (_, _) => { result = box.Text; dialog.DialogResult = true; };
        var panel = new System.Windows.Controls.DockPanel();
        System.Windows.Controls.DockPanel.SetDock(ok, System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(box);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : null;
    }
}
