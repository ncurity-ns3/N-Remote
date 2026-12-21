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

    public MainWindow()
    {
        InitializeComponent();
        ConnectButton.IsEnabled = true;
        DisconnectButton.IsEnabled = false;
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
    }

    private void NewSessionMenu_Click(object sender, RoutedEventArgs e) => EditSession(null);

    private void EditSessionMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSession is null)
        {
            StatusText.Text = "속성을 볼 세션을 선택하십시오.";
            return;
        }
        EditSession(_selectedSession);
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
            ThemeManager.ApplySystemTheme();
            ApplyTitleBarTheme();
        }
        return IntPtr.Zero;
    }

    private void ApplyTitleBarTheme()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var dark = ThemeManager.IsSystemLightTheme() ? 0 : 1;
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
            TerminalView.DefaultBackgroundColor = System.Drawing.Color.Black;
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
            TerminalPlaceholder.Visibility = Visibility.Collapsed;
            DisconnectButton.IsEnabled = true;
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
            Background = System.Windows.Media.Brushes.Black,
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
