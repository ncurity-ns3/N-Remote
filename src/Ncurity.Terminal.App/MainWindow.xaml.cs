using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Ncurity.Terminal;
using Ncurity.Terminal.Ssh;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

public partial class MainWindow : Window
{
    private SqliteTerminalStore? _store;
    private SshShellConnection? _connection;
    private CancellationTokenSource? _readCts;
    private bool _terminalReady;
    private readonly StringBuilder _outputLog = new();
    private double _sessionPaneWidth = 240;
    private bool _sessionPaneCollapsed;
    private SessionProfile? _selectedSession;
    private HighlightEngine? _highlightEngine;
    private SftpWindow? _sftpWindow;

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
            EnsureEjesProfile(_store);
            var profile = _store.LoadHighlightProfile("ejes-original");
            _highlightEngine = new HighlightEngine(profile);
            var window = new HighlightProfileWindow(profile) { Owner = this };
            window.ShowDialog();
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
            ChromeThemeMode.Light => "앱을 밝게로 바꿨습니다. 탐색 창과 터미널도 같은 밝기로 맞춥니다.",
            ChromeThemeMode.Dark => "앱을 어둡게로 바꿨습니다. 탐색 창과 터미널도 같은 어두운 패널로 맞춥니다.",
            _ => "앱이 Windows 시스템 설정을 따릅니다. 탐색 창과 터미널 색을 함께 맞춥니다."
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
        TerminalPlaceholder.Foreground = foreground;
        TerminalView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(
            palette.BackgroundColor.R,
            palette.BackgroundColor.G,
            palette.BackgroundColor.B);
    }

    private async Task ApplyTerminalThemeAsync()
    {
        if (TerminalView.CoreWebView2 is null) return;
        var palette = TerminalTheme.CurrentPalette();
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
        await TerminalView.CoreWebView2.ExecuteScriptAsync($"window.ncuritySetTheme({payload})");
    }

    private void StatusBarMenu_Click(object sender, RoutedEventArgs e)
    {
        StatusBar.Visibility = StatusBarMenuItem.IsChecked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SessionTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        _selectedSession = (e.NewValue as SessionTreeNode)?.Session;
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
        if (TerminalView.CoreWebView2 is null) return;
        var json = await TerminalView.CoreWebView2.ExecuteScriptAsync("window.ncurityGetSelection()");
        var text = JsonSerializer.Deserialize<string>(json) ?? "";
        if (string.IsNullOrEmpty(text))
        {
            StatusText.Text = "복사할 터미널 선택이 없습니다.";
            return;
        }
        Clipboard.SetText(text);
        StatusText.Text = "터미널 선택을 복사했습니다.";
        WriteEvidence("clipboard-copy.txt", text);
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
    }

    private async void SelectAllMenu_Click(object sender, RoutedEventArgs e)
    {
        if (TerminalView.CoreWebView2 is null) return;
        await TerminalView.CoreWebView2.ExecuteScriptAsync("window.ncuritySelectAll()");
        StatusText.Text = "터미널 내용을 모두 선택했습니다.";
    }

    private HwndSource? _hwndSource;

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        ApplyTitleBarTheme();
        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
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
        EnsureEjesProfile(_store);
        if (_store.ListHighlightProfiles().Any(p => p.Id == "ejes-original"))
            _highlightEngine = new HighlightEngine(_store.LoadHighlightProfile("ejes-original"));
        ReloadSessions();
        AssertNoPasswordColumn(_store);

        StatusText.Text = "시작 시 자동 연결하지 않습니다. 세션을 선택한 뒤 연결하십시오.";
        WriteEvidence("sessions.txt", string.Join(Environment.NewLine, _store.ListSessions().Select(s => s.Name + "  " + s.Username + "@" + s.Host + ":" + s.Port)));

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
            TerminalView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "ncurity.terminal",
                AppPaths.TerminalAssetDirectory,
                CoreWebView2HostResourceAccessKind.Allow);
            TerminalView.CoreWebView2.WebMessageReceived += TerminalView_WebMessageReceived;
            TerminalView.CoreWebView2.Navigate("https://ncurity.terminal/terminal.html");
        }
        catch (Exception ex)
        {
            StatusText.Text = "터미널 엔진을 시작하지 못했습니다: " + ex.Message;
            WriteEvidence("webview-error.txt", ex.ToString());
        }
    }

    private async void Window_Closed(object? sender, EventArgs e)
    {
        await DisconnectAsync();
        _store?.Dispose();
    }

    private void ReloadSessions(string? selectId = null)
    {
        if (_store is null) return;
        var sessions = _store.ListSessions();
        var folders = sessions
            .GroupBy(s => string.IsNullOrWhiteSpace(s.Folder) ? "기본" : s.Folder)
            .OrderBy(g => g.Key, StringComparer.CurrentCulture)
            .Select(g =>
            {
                var folder = new SessionTreeNode { Title = g.Key, IsFolder = true };
                foreach (var session in g.OrderBy(s => s.Name, StringComparer.CurrentCulture))
                {
                    folder.Children.Add(new SessionTreeNode
                    {
                        Title = session.Name,
                        Session = session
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
        if (store.ListSessions().Any(s => s.Id == "local-lab")) return;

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
    }

    private static void EnsureEjesProfile(SqliteTerminalStore store)
    {
        if (store.ListHighlightProfiles().Any(p => p.Id == "ejes-original")) return;
        var path = AppPaths.EjesHighlightPath;
        if (path is null) return;
        var before = File.ReadAllBytes(path);
        var profile = HlsImporter.ImportOriginal(path, "ejes-original", "Ejes Original");
        var after = File.ReadAllBytes(path);
        if (!before.AsSpan().SequenceEqual(after))
            throw new InvalidOperationException("Import modified the original HLS file.");
        store.SaveHighlightProfile(profile);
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
        if (_connection is not null) return;
        if (_selectedSession is null)
        {
            StatusText.Text = "연결할 세션을 선택하십시오.";
            return;
        }

        var session = _selectedSession;
        try
        {
            ConnectButton.IsEnabled = false;
            StatusText.Text = "연결 중...";

            string? password = null;
            if (session.AuthMethod == SessionAuthMethod.Password)
            {
                password = PromptPassword();
                if (password is null)
                {
                    StatusText.Text = "연결이 취소되었습니다.";
                    ConnectButton.IsEnabled = true;
                    return;
                }
            }

            var trusted = _store!.GetKnownHostFingerprint(session.Host, session.Port);
            _connection = await SshShellConnection.ConnectAsync(new SshConnectRequest
            {
                Session = session,
                Password = password,
                TrustedFingerprintSha256 = trusted,
                AcceptUnknownHostKey = trusted is null
            });
            password = null;

            if (trusted is null)
                _store.SaveKnownHost(session.Host, session.Port, _connection.ServerFingerprintSha256);

            await _connection.OpenShellAsync();
            _outputLog.Clear();
            if (TerminalView.CoreWebView2 is not null)
                await TerminalView.CoreWebView2.ExecuteScriptAsync("window.ncurityClear()");
            TerminalPlaceholder.Visibility = Visibility.Collapsed;
            DisconnectButton.IsEnabled = true;
            SftpButton.IsEnabled = true;
            SftpMenuItem.IsEnabled = true;
            StatusText.Text = $"연결됨  {session.Username}@{session.Host}:{session.Port}  지문 {_connection.ServerFingerprintSha256}";
            WriteEvidence("connected.txt", StatusText.Text);

            _readCts = new CancellationTokenSource();
            WriteEvidence("read-loop.txt", "started");
            _ = ReadLoopAsync(_readCts.Token);
            await FocusTerminalAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = "연결 실패: " + ex.Message;
            WriteEvidence("connect-error.txt", ex.ToString());
            await DisconnectAsync();
            ConnectButton.IsEnabled = true;
        }
    }

    private async void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        await DisconnectAsync();
        StatusText.Text = "연결이 끊어졌습니다. 시작 시 자동 연결하지 않습니다.";
        ConnectButton.IsEnabled = true;
    }

    private async Task DisconnectAsync()
    {
        _readCts?.Cancel();
        _readCts = null;
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
        DisconnectButton.IsEnabled = false;
        ConnectButton.IsEnabled = true;
        SftpButton.IsEnabled = false;
        SftpMenuItem.IsEnabled = false;
        if (_sftpWindow is not null)
        {
            _sftpWindow.Close();
            _sftpWindow = null;
        }
    }

    private async void SftpButton_Click(object sender, RoutedEventArgs e)
    {
        if (_connection is null)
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
            var sftp = await _connection.OpenSftpAsync();
            _sftpWindow = new SftpWindow(sftp, local) { Owner = this };
            _sftpWindow.Closed += (_, _) => _sftpWindow = null;
            _sftpWindow.Show();
            StatusText.Text = "SFTP를 열었습니다. SSH 셸은 유지됩니다.";
            WriteEvidence("sftp-open.txt", "opened-on-existing-ssh");
        }
        catch (Exception ex)
        {
            StatusText.Text = "SFTP를 열지 못했습니다: " + ex.Message;
            WriteEvidence("sftp-error.txt", ex.ToString());
        }
    }

    private async Task ReadLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        try
        {
            while (!cancellationToken.IsCancellationRequested && _connection is not null)
            {
                var (eof, read) = await _connection.ReadAsync(buffer, cancellationToken);
                if (read > 0)
                {
                    var chunk = buffer.AsSpan(0, read).ToArray();
                    var text = Encoding.UTF8.GetString(chunk);
                    _outputLog.Append(text);
                    WriteEvidence("terminal-output.txt", _outputLog.ToString());
                    await WriteTerminalAsync(chunk);
                    await ApplyHighlightsAsync();
                }
                if (eof) break;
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
                    _terminalReady = true;
                    WriteEvidence("terminal-ready.txt", "ready");
                    await ApplyTerminalThemeAsync();
                    break;
                case "input":
                    if (_connection is { IsShellOpen: true })
                    {
                        var data = root.GetProperty("data").GetString() ?? "";
                        WriteEvidence("terminal-input.txt", data);
                        await _connection.WriteAsync(data);
                    }
                    break;
                case "resize":
                    if (_connection is { IsShellOpen: true })
                    {
                        var cols = root.GetProperty("cols").GetInt32();
                        var rows = root.GetProperty("rows").GetInt32();
                        if (cols > 1 && rows > 0) _connection.SetTerminalSize(cols, rows);
                    }
                    break;
                case "copy":
                    var copy = root.GetProperty("data").GetString() ?? "";
                    Clipboard.SetText(copy);
                    WriteEvidence("clipboard-copy.txt", copy);
                    break;
                case "paste-request":
                    if (Clipboard.ContainsText())
                    {
                        var paste = Clipboard.GetText();
                        await PasteToTerminalAsync(paste);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            WriteEvidence("webmessage-error.txt", ex.ToString());
        }
    }

    private async Task WriteTerminalAsync(byte[] chunk)
    {
        if (!_terminalReady || TerminalView.CoreWebView2 is null) return;
        var b64 = Convert.ToBase64String(chunk);
        await Dispatcher.InvokeAsync(async () =>
        {
            await TerminalView.CoreWebView2.ExecuteScriptAsync($"window.ncurityWrite({JsonSerializer.Serialize(b64)})");
        }).Task.Unwrap();
    }

    private async Task ApplyHighlightsAsync()
    {
        if (_highlightEngine is null || !_terminalReady || TerminalView.CoreWebView2 is null) return;
        try
        {
            await Dispatcher.InvokeAsync(async () =>
            {
                var json = await TerminalView.CoreWebView2.ExecuteScriptAsync("window.ncuritySnapshot()");
                var text = JsonSerializer.Deserialize<string>(json) ?? "";
                var spans = _highlightEngine.HighlightVisible(text);
                var mapped = new List<object>();
                var line = 0;
                var col = 0;
                var index = 0;
                foreach (var span in spans)
                {
                    while (index < span.Start && index < text.Length)
                    {
                        if (text[index] == '\n') { line++; col = 0; }
                        else col++;
                        index++;
                    }
                    mapped.Add(new { line, start = col, length = span.Length, color = span.ColorHex });
                }
                var payload = JsonSerializer.Serialize(mapped);
                var countJson = await TerminalView.CoreWebView2.ExecuteScriptAsync($"window.ncurityApplyHighlights({payload})");
                WriteEvidence("highlight-spans.txt", spans.Count + Environment.NewLine + string.Join(Environment.NewLine, spans.Select(s => s.Keyword + " " + s.ColorHex)));
                WriteEvidence("highlight-applied.txt", countJson);
                WriteEvidence("highlight-snapshot.txt", text);
            }).Task.Unwrap();
        }
        catch (Exception ex)
        {
            WriteEvidence("highlight-error.txt", ex.ToString());
        }
    }

    private async Task FocusTerminalAsync()
    {
        if (TerminalView.CoreWebView2 is null) return;
        await TerminalView.CoreWebView2.ExecuteScriptAsync("window.ncurityFocus()");
        TerminalView.Focus();
    }

    private async Task PasteToTerminalAsync(string text)
    {
        if (TerminalView.CoreWebView2 is null) return;
        await TerminalView.CoreWebView2.ExecuteScriptAsync($"window.ncurityPaste({JsonSerializer.Serialize(text)})");
        WriteEvidence("clipboard-paste.txt", text);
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
}
