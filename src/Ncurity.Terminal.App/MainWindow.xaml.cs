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
    private bool _terminalReady;
    private double _sessionPaneWidth = 240;
    private bool _sessionPaneCollapsed;
    private SessionProfile? _selectedSession;
    private SessionTreeNode? _selectedNode;
    private HighlightEngine? _highlightEngine;
    private readonly Dictionary<string, SftpPane> _sftpPanes = [];
    private bool _broadcastOn;
    private bool _secondaryTerminalReady;
    private bool _splitActive;
    private bool _splitVertical;
    private bool _secondaryFocused;
    private ILiveTerminalSession? _primarySession;
    private ILiveTerminalSession? _secondarySession;
    private DateTime _lastShortcutUtc;

    public MainWindow()
    {
        InitializeComponent();
        ConnectButton.IsEnabled = true;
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
        var settings = new SettingsWindow { Owner = this };
        settings.ShowDialog();
        ApplyTitleBarTheme();
        SyncThemeMenuChecks();
        ApplyTerminalChrome();
        _ = ApplyTerminalThemeAsync();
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
            ConnectButton_Click(this, new RoutedEventArgs());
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

    private void ApplyChromeMode(ChromeThemeMode mode)
    {
        ThemeManager.SetMode(mode);
        ApplyTitleBarTheme();
        SyncThemeMenuChecks();
        ApplyTerminalChrome();
        _ = ApplyTerminalThemeAsync();
        StatusText.Text = mode switch
        {
            ChromeThemeMode.Light => "앱을 밝게로 바꿨습니다. 셸은 어두운 패널로 맞춰 둡니다.",
            ChromeThemeMode.Dark => "앱을 어둡게로 바꿨습니다. 셸도 같은 어두운 패널로 맞춥니다.",
            _ => "앱이 Windows 시스템 설정을 따릅니다. 셸은 어두운 패널로 맞춰 둡니다."
        };
    }

    private void ApplyTerminalMode(TerminalThemeMode mode)
    {
        TerminalTheme.SetMode(mode);
        SyncThemeMenuChecks();
        ApplyTerminalChrome();
        _ = ApplyTerminalThemeAsync();
        StatusText.Text = "터미널 테마: " + TerminalTheme.CurrentPalette().Name;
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
    }

    private void ApplyTerminalChrome()
    {
        var palette = TerminalTheme.CurrentPalette();
        var background = new System.Windows.Media.SolidColorBrush(palette.BackgroundColor);
        var foreground = new System.Windows.Media.SolidColorBrush(palette.ForegroundColor);
        TerminalHost.Background = background;
        StartPage.Background = background;
        ShellWell.Background = background;
        SessionTabBar.Background = (System.Windows.Media.Brush)FindResource("TabBarBackgroundBrush");
        var drawing = System.Drawing.Color.FromArgb(
            palette.BackgroundColor.R,
            palette.BackgroundColor.G,
            palette.BackgroundColor.B);
        TerminalView.DefaultBackgroundColor = drawing;
        SecondaryTerminalView.DefaultBackgroundColor = drawing;
    }

    private async Task ApplyTerminalThemeAsync()
    {
        if (TerminalView.CoreWebView2 is null)
        {
            WriteEvidence("theme-apply.txt", "webview-not-ready mode=" + TerminalTheme.Mode + " chromeLight=" + ThemeManager.IsChromeLight());
            return;
        }
        await ApplyThemeToViewAsync(SecondaryTerminalView);
        var palette = TerminalTheme.CurrentPalette();
        WriteEvidence("theme-apply.txt", TerminalTheme.Mode + " " + palette.Name + " " + palette.Background + " chrome=" + ThemeManager.Mode + " chromeLight=" + ThemeManager.IsChromeLight());
        var payload = JsonSerializer.Serialize(new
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
        var result = await TerminalView.CoreWebView2.ExecuteScriptAsync($"window.ncuritySetTheme({payload})");
        WriteEvidence("theme-apply-result.txt", result);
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
        if (_selectedSession is not null) ConnectButton_Click(sender, e);
    }

    private void EditSession(SessionProfile? existing)
    {
        if (_store is null) return;
        var dialog = new SessionEditWindow(existing) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.SavedSession is null) return;

        _store.SaveSession(dialog.SavedSession);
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
        var copyView = _activeSession is null ? TerminalView : ViewFor(_activeSession) ?? TerminalView;
        if (copyView.CoreWebView2 is null) return;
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
        var selectView = _activeSession is null ? TerminalView : ViewFor(_activeSession) ?? TerminalView;
        if (selectView.CoreWebView2 is null) return;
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
        ShowStartPage(true);
        WriteEvidence("sessions.txt", string.Join(Environment.NewLine, _store.ListSessions().Select(s => s.Name + "  " + SessionDetail.Format(s))));

        try
        {
            var userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NCURITY Terminal",
                "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
            ApplyTerminalChrome();
            await TerminalView.EnsureCoreWebView2Async(env);
            TerminalView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            TerminalView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            TerminalView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
            TerminalView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "ncurity.terminal",
                AppPaths.TerminalAssetDirectory,
                CoreWebView2HostResourceAccessKind.Allow);
            TerminalView.CoreWebView2.WebMessageReceived += TerminalView_WebMessageReceived;
            TerminalView.CoreWebView2.Navigate("https://ncurity.terminal/terminal.html");
            TerminalView.KeyDown += TerminalView_KeyDown;
            await InitializeSecondaryTerminalAsync(env);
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
        var sessions = _store.ListSessions();
        var folderNames = _store.ListFolders().ToList();
        foreach (var session in sessions)
        {
            var folder = string.IsNullOrWhiteSpace(session.Folder) ? "기본" : session.Folder;
            if (!folderNames.Contains(folder, StringComparer.CurrentCulture)) folderNames.Add(folder);
        }
        var folders = folderNames
            .OrderBy(name => name, StringComparer.CurrentCulture)
            .Select(name =>
            {
                var folder = new SessionTreeNode { Title = name, IsFolder = true };
                foreach (var session in sessions
                    .Where(s => string.Equals(string.IsNullOrWhiteSpace(s.Folder) ? "기본" : s.Folder, name, StringComparison.CurrentCulture))
                    .OrderBy(s => s.Name, StringComparer.CurrentCulture))
                {
                    folder.Children.Add(new SessionTreeNode
                    {
                        Title = session.Name,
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

    private static void AssertNoPasswordColumn(SqliteTerminalStore store)
    {
        var columns = store.SessionColumnNames();
        if (columns.Any(c => c.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                             c.Contains("secret", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("SQLite sessions table must not store passwords.");
        }
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSession is null)
        {
            StatusText.Text = "연결할 세션을 선택하십시오.";
            return;
        }

        await ConnectSessionAsync(_selectedSession, openSftp: false);
    }

    private async Task ConnectSessionAsync(SessionProfile session, bool openSftp, bool forceNew = false)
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
            ConnectButton.IsEnabled = false;
            StatusText.Text = "연결 중...";

            if (session.Protocol == SessionProtocol.Rdp)
            {
                if (openSftp)
                {
                    StatusText.Text = "SFTP는 SSH 연결 후에 열 수 있습니다.";
                    return;
                }
                var pane = new RdpPane(session.Host, session.Port, session.Username);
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

            var trusted = _store!.GetKnownHostFingerprint(session.Host, session.Port);
            var connection = await SshShellConnection.ConnectAsync(new SshConnectRequest
            {
                Session = session,
                TrustedFingerprintSha256 = trusted,
                AcceptUnknownHostKey = trusted is null,
                AskKeyboardInteractive = challenge => Dispatcher.InvokeAsync(() => KeyboardInteractiveWindow.Ask(this, challenge)).Task,
                AskPassword = () => Dispatcher.InvokeAsync(PromptPassword).Task
            });

            if (trusted is null)
                _store.SaveKnownHost(session.Host, session.Port, connection.ServerFingerprintSha256);

            if (session.Protocol != SessionProtocol.Sftp)
                await connection.OpenShellAsync();
            var live = new LiveSshSession
            {
                Id = Guid.NewGuid().ToString("N"),
                Profile = session,
                Connection = connection
            };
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
            if (session.Protocol == SessionProtocol.Sftp || openSftp) await OpenSftpForActiveAsync();
            else await FocusTerminalAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "연결 실패: " + ex.Message;
            WriteEvidence("connect-error.txt", ex.ToString());
        }
        finally
        {
            ConnectButton.IsEnabled = true;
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
        closing.ReadCts.Cancel();
        await closing.DisposeAsync();
        _liveSessions.Remove(closing);
        if (ReferenceEquals(_primarySession, closing)) _primarySession = null;
        if (ReferenceEquals(_secondarySession, closing)) _secondarySession = null;
        if (ReferenceEquals(_activeSession, closing))
            _activeSession = _liveSessions.LastOrDefault();
        await CloseSftpPaneAsync(closing.Id);
        if (_splitActive && (_primarySession is null || _secondarySession is null))
            CollapseSplit();
        if (_activeSession is not null) await ActivateSessionAsync(_activeSession);
        else
        {
            ShowStartPage(true);
            if (TerminalView.CoreWebView2 is not null)
                await TerminalView.CoreWebView2.ExecuteScriptAsync("window.ncurityClear()");
        }
        RefreshLiveSessionUi();
        RefreshBroadcastBar();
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

    private async void SftpButton_Click(object sender, RoutedEventArgs e) => await OpenSftpForActiveAsync();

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
                pane = new SftpPane(sftp, local, allowBackToTerminal: _activeSession.Profile.Protocol != SessionProtocol.Sftp);
                var secondary = _splitActive && _secondaryFocused;
                pane.BackToTerminalRequested += (_, _) => ShowTerminalSurface(secondary);
                _sftpPanes[_activeSession.Id] = pane;
            }
            ShowSftpSurface(pane, _splitActive && _secondaryFocused);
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
                    var text = Encoding.UTF8.GetString(chunk);
                    live.Output.Append(text);
                    if (IsSessionVisible(live))
                    {
                        WriteEvidence("terminal-output.txt", live.Output.ToString());
                        await WriteTerminalAsync(live, chunk);
                        await ApplyHighlightsAsync(live);
                    }
                }
                if (eof)
                {
                    if (live.Profile.Protocol == SessionProtocol.Serial)
                    {
                        await Dispatcher.InvokeAsync(async () =>
                        {
                            if (_liveSessions.Contains(live))
                            {
                                if (ReferenceEquals(_activeSession, live)) await DisconnectActiveAsync();
                                else
                                {
                                    live.ReadCts.Cancel();
                                    await live.DisposeAsync();
                                    _liveSessions.Remove(live);
                                    RefreshLiveSessionUi();
                                }
                                StatusText.Text = "시리얼 연결이 끊어졌습니다. USB를 뽑아도 앱은 종료되지 않습니다.";
                            }
                        }).Task.Unwrap();
                    }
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
            await Dispatcher.InvokeAsync(() => StatusText.Text = "셸 수신 오류: " + ex.Message);
        }
    }

    private async Task ActivateSessionAsync(ILiveTerminalSession live)
    {
        _activeSession = live;
        if (_splitActive && _secondaryFocused)
            _secondarySession = live;
        else
            _primarySession = live;
        ShowStartPage(false);
        DisconnectButton.IsEnabled = true;
        SftpButton.IsEnabled = live.SupportsSftp;
        SftpMenuItem.IsEnabled = live.SupportsSftp;
        await ShowSessionInPaneAsync(live, _splitActive && _secondaryFocused);
        if (_splitActive && _primarySession is not null && !ReferenceEquals(_primarySession, live))
            await ShowSessionInPaneAsync(_primarySession, secondary: false);
        if (_splitActive && _secondarySession is not null && !ReferenceEquals(_secondarySession, live))
            await ShowSessionInPaneAsync(_secondarySession, secondary: true);
        await FocusTerminalAsync();
        RefreshLiveSessionUi();
        RefreshBroadcastBar();
    }

    private void ShowStartPage(bool visible)
    {
        StartPage.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        TerminalView.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (visible)
        {
            SftpHost.Visibility = Visibility.Collapsed;
            RdpHost.Visibility = Visibility.Collapsed;
            SftpHost.Content = null;
            RdpHost.Content = null;
            CollapseSplit();
        }
    }

    private void ShowTerminalSurface()
    {
        ShowTerminalSurface(secondary: false);
    }

    private void ShowSftpSurface(SftpPane pane)
    {
        ShowSftpSurface(pane, secondary: false);
    }

    private void ShowRdpSurface(RdpPane pane)
    {
        ShowRdpSurface(pane, secondary: false);
    }

    private async Task CloseSftpPaneAsync(string sessionId)
    {
        if (!_sftpPanes.Remove(sessionId, out var pane)) return;
        if (ReferenceEquals(SftpHost.Content, pane))
        {
            SftpHost.Content = null;
            SftpHost.Visibility = Visibility.Collapsed;
        }
        if (ReferenceEquals(SecondarySftpHost.Content, pane))
        {
            SecondarySftpHost.Content = null;
            SecondarySftpHost.Visibility = Visibility.Collapsed;
        }
        await pane.Session.DisposeAsync();
    }

    private void RefreshLiveSessionUi()
    {
        SessionTabBar.Visibility = _liveSessions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SessionTabList.ItemsSource = _liveSessions.Select(s =>
        {
            var active = ReferenceEquals(s, _activeSession);
            return new
            {
                s.Id,
                s.Title,
                IsActive = active,
                TabBrush = FindResource(active ? "TabGrayActiveBrush" : "TabGrayBrush"),
                TabBorderBrush = FindResource(active ? "TabBarTextBrush" : "TabGrayBrush"),
                TabFontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
            };
        }).ToList();
        DisconnectButton.IsEnabled = _activeSession is not null;
        SftpButton.IsEnabled = _activeSession?.SupportsSftp == true;
        SftpMenuItem.IsEnabled = _activeSession?.SupportsSftp == true;
        ConnectButton.IsEnabled = true;
        ReloadSessions(_selectedSession?.Id ?? _activeSession?.Profile.Id);
    }

    private void AddSessionTab_Click(object sender, RoutedEventArgs e) => OpenSessionManager(startNewSession: false);

    private async void SessionTab_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestorButton(source) is not null) return;
        if (sender is not FrameworkElement { Tag: string id }) return;
        var live = _liveSessions.FirstOrDefault(s => s.Id == id);
        if (live is not null) await ActivateSessionAsync(live);
    }

    private static Button? FindAncestorButton(DependencyObject? current)
    {
        while (current is not null)
        {
            if (current is Button button) return button;
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private async void SessionTabClose_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string id }) return;
        var live = _liveSessions.FirstOrDefault(s => s.Id == id);
        if (live is null) return;
        var answer = MessageBox.Show(
            this,
            live.Title + " 세션을 닫을까요?",
            "세션 닫기",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        await DisconnectLiveAsync(live);
        StatusText.Text = live.Title + " 세션 연결을 끊었습니다.";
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
        if (!StartCommandParser.TryParse(StartCommandBox.Text, out var command, out var error) || command is null)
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
            await ConnectSessionAsync(session, openSftp: false);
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
            await ConnectSessionAsync(session, openSftp: false);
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
        await ConnectSessionAsync(session, openSftp: command.Verb == "sftp");
    }

    private async void SerialMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSession?.Protocol == SessionProtocol.Serial)
        {
            await ConnectSessionAsync(_selectedSession, openSftp: false);
            return;
        }
        StatusText.Text = "Serial 세션을 선택하거나 세션 속성에서 Serial을 저장한 뒤 연결하십시오.";
    }

    private async void RdpMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSession?.Protocol == SessionProtocol.Rdp)
        {
            await ConnectSessionAsync(_selectedSession, openSftp: false);
            return;
        }
        StatusText.Text = "RDP 세션을 선택하거나 세션 속성에서 RDP를 저장한 뒤 연결하십시오.";
    }

    private void BroadcastMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_broadcastOn)
        {
            TurnBroadcastOff();
            return;
        }

        var targets = BroadcastTargets();
        if (targets.Count == 0)
        {
            StatusText.Text = "브로드캐스트할 SSH 연결이 없습니다.";
            return;
        }

        _broadcastOn = true;
        BroadcastBar.Visibility = Visibility.Visible;
        RefreshBroadcastBar();
        StatusText.Text = "브로드캐스트가 켜졌습니다. 보내기 전에 대상을 확인하십시오.";
        WriteEvidence("broadcast-on.txt", string.Join(Environment.NewLine, targets.Select(t => t.Profile.Name)));
    }

    private void BroadcastOff_Click(object sender, RoutedEventArgs e) => TurnBroadcastOff();

    private void TurnBroadcastOff()
    {
        _broadcastOn = false;
        BroadcastBar.Visibility = Visibility.Collapsed;
        BroadcastCommandBox.Text = "";
        StatusText.Text = "브로드캐스트를 껐습니다.";
    }

    private void RefreshBroadcastBar()
    {
        if (!_broadcastOn) return;
        var targets = BroadcastTargets();
        BroadcastTargetsText.Text = targets.Count == 0
            ? "브로드캐스트 대상 없음"
            : "대상: " + string.Join(", ", targets.Select(t => t.Profile.Name + " (" + FolderName(t.Profile) + ")"));
    }

    private List<ILiveTerminalSession> BroadcastTargets()
    {
        if (_activeSession is null) return [];
        var folder = FolderName(_activeSession.Profile);
        return _liveSessions.Where(s =>
            s.Ssh is not null &&
            string.Equals(FolderName(s.Profile), folder, StringComparison.CurrentCulture)).ToList();
    }

    private static string FolderName(SessionProfile session) =>
        string.IsNullOrWhiteSpace(session.Folder) ? "기본" : session.Folder;

    private async void BroadcastCommand_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        await SendBroadcastAsync();
    }

    private async void BroadcastSend_Click(object sender, RoutedEventArgs e) => await SendBroadcastAsync();

    private async Task SendBroadcastAsync()
    {
        if (!_broadcastOn)
        {
            StatusText.Text = "브로드캐스트가 꺼져 있습니다.";
            return;
        }

        var command = BroadcastCommandBox.Text;
        if (string.IsNullOrWhiteSpace(command))
        {
            StatusText.Text = "보낼 명령을 입력하십시오.";
            return;
        }

        var targets = BroadcastTargets();
        if (targets.Count == 0)
        {
            StatusText.Text = "브로드캐스트 대상이 없습니다.";
            return;
        }

        var names = string.Join(Environment.NewLine, targets.Select(t => "- " + t.Profile.Name + "  " + t.Profile.Username + "@" + t.Profile.Host + ":" + t.Profile.Port + "  폴더 " + FolderName(t.Profile)));
        var confirm = MessageBox.Show(
            this,
            "아래 연결된 SSH 세션에만 명령을 보냅니다. 다른 폴더 세션은 보내지 않습니다." + Environment.NewLine + Environment.NewLine + names + Environment.NewLine + Environment.NewLine + "명령: " + command,
            "브로드캐스트 대상 확인",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK)
        {
            StatusText.Text = "브로드캐스트를 보내지 않았습니다.";
            return;
        }

        foreach (var target in targets)
            await target.WriteAsync(command + "\n");

        WriteEvidence("broadcast-send.txt", command + Environment.NewLine + names);
        StatusText.Text = "브로드캐스트를 보냈습니다. 대상 " + targets.Count + "개";
        BroadcastCommandBox.Text = "";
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
                    if (ReferenceEquals(sender, SecondaryTerminalView.CoreWebView2))
                        _secondaryTerminalReady = true;
                    else
                        _terminalReady = true;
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
        var view = ViewFor(live);
        if (view?.CoreWebView2 is null || !IsViewReady(view)) return;
        var b64 = Convert.ToBase64String(chunk);
        await Dispatcher.InvokeAsync(async () =>
        {
            await view.CoreWebView2.ExecuteScriptAsync($"window.ncurityWrite({JsonSerializer.Serialize(b64)})");
        }).Task.Unwrap();
    }

    private Task ApplyHighlightsAsync() =>
        _activeSession is null ? Task.CompletedTask : ApplyHighlightsAsync(_activeSession);

    private async Task ApplyHighlightsAsync(ILiveTerminalSession live)
    {
        var view = ViewFor(live);
        if (_highlightEngine is null || view?.CoreWebView2 is null || !IsViewReady(view)) return;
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
                        mapped.Add(new { line, start = span.Start, length = span.Length, color = span.ColorHex });
                        evidence.Add(span.Keyword + " " + span.ColorHex);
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
        var view = _activeSession is null ? TerminalView : ViewFor(_activeSession) ?? TerminalView;
        if (view.CoreWebView2 is null) return;
        await view.CoreWebView2.ExecuteScriptAsync("window.ncurityFocus()");
        view.Focus();
    }

    private async Task PasteToTerminalAsync(string text)
    {
        var pasteView = _activeSession is null ? TerminalView : ViewFor(_activeSession) ?? TerminalView;
        if (pasteView.CoreWebView2 is null) return;
        await pasteView.CoreWebView2.ExecuteScriptAsync($"window.ncurityPaste({JsonSerializer.Serialize(text)})");
        WriteEvidence("clipboard-paste.txt", text);
    }

    private static string? PromptText(Window owner, string title, string label, string initial)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 380,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush")
        };
        System.Windows.Automation.AutomationProperties.SetName(dialog, title);
        var box = new TextBox { Text = initial, Margin = new Thickness(16, 8, 16, 8) };
        System.Windows.Automation.AutomationProperties.SetName(box, "폴더 이름 입력");
        var labelBlock = new TextBlock { Text = label, Margin = new Thickness(16, 16, 16, 0), Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush") };
        var ok = new Button { Content = "확인", Width = 80, Margin = new Thickness(0, 0, 8, 16), IsDefault = true };
        var cancel = new Button { Content = "취소", Width = 80, Margin = new Thickness(0, 0, 16, 16), IsCancel = true };
        string? result = null;
        ok.Click += (_, _) => { result = box.Text; dialog.DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new DockPanel();
        DockPanel.SetDock(labelBlock, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(labelBlock);
        panel.Children.Add(buttons);
        panel.Children.Add(box);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : null;
    }

    private static string? PromptChoice(Window owner, string title, string label, IReadOnlyList<string> choices, string current)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 380,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush")
        };
        var combo = new ComboBox { Margin = new Thickness(16, 8, 16, 8), IsEditable = true };
        System.Windows.Automation.AutomationProperties.SetName(combo, "대상 폴더");
        foreach (var choice in choices) combo.Items.Add(choice);
        combo.Text = current;
        var labelBlock = new TextBlock { Text = label, Margin = new Thickness(16, 16, 16, 0), Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush") };
        var ok = new Button { Content = "이동", Width = 80, Margin = new Thickness(0, 0, 8, 16), IsDefault = true };
        var cancel = new Button { Content = "취소", Width = 80, Margin = new Thickness(0, 0, 16, 16), IsCancel = true };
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

    private static string? PromptPassword()
    {
        var dialog = new Window
        {
            Title = "비밀번호",
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush"),
            ResizeMode = ResizeMode.NoResize
        };
        var box = new System.Windows.Controls.PasswordBox { Margin = new Thickness(16) };
        var ok = new System.Windows.Controls.Button { Content = "확인", Width = 80, Margin = new Thickness(16, 0, 16, 16), IsDefault = true };
        string? result = null;
        ok.Click += (_, _) => { result = box.Password; dialog.DialogResult = true; };
        var panel = new System.Windows.Controls.DockPanel();
        System.Windows.Controls.DockPanel.SetDock(ok, System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(box);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : null;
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
}
