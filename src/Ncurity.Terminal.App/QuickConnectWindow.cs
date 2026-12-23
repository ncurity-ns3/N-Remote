using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

internal sealed class QuickConnectWindow : Window
{
    private readonly SessionProtocol _protocol;
    private readonly TextBox _hostBox;
    private readonly TextBox _portBox;
    private readonly TextBox _userBox;
    private readonly PasswordBox _passwordBox;
    private readonly ComboBox _authBox;
    private readonly TextBox _keyPathBox;
    private readonly StackPanel _passwordPanel;
    private readonly StackPanel _keyPanel;
    private readonly ComboBox _comBox;
    private readonly ComboBox _baudBox;
    private readonly TextBlock _error;

    public SessionProfile? Session { get; private set; }
    public string Password { get; private set; } = "";

    public QuickConnectWindow(SessionProtocol protocol)
    {
        _protocol = protocol;
        Title = protocol switch
        {
            SessionProtocol.Sftp => "SFTP 새 연결",
            SessionProtocol.Ssh => "SSH 새 연결",
            SessionProtocol.Serial => "Serial 새 연결",
            _ => "RDP 새 연결"
        };
        Width = 420;
        SizeToContent = SizeToContent.Height;
        MinHeight = protocol switch
        {
            SessionProtocol.Rdp => 420,
            SessionProtocol.Serial => 280,
            _ => 360
        };
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush");
        System.Windows.Automation.AutomationProperties.SetName(this, Title);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = "새 연결을 시작합니다. 시작 시 자동 연결하지 않습니다.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
        });

        _hostBox = Field(protocol == SessionProtocol.Serial ? "COM3" : "");
        _portBox = Field(protocol == SessionProtocol.Rdp ? "3389" : "22");
        _userBox = Field(protocol is SessionProtocol.Ssh or SessionProtocol.Sftp ? Environment.UserName : "");
        _passwordBox = new PasswordBox { Margin = new Thickness(0, 0, 0, 8) };
        PasswordTab.Enable(_passwordBox);
        _authBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        _authBox.Items.Add(AuthItem("Keyboard Interactive 후 비밀번호", SessionAuthMethod.KeyboardInteractiveThenPassword));
        _authBox.Items.Add(AuthItem("Keyboard Interactive", SessionAuthMethod.KeyboardInteractive));
        _authBox.Items.Add(AuthItem("비밀번호", SessionAuthMethod.Password));
        _authBox.Items.Add(AuthItem("공개키", SessionAuthMethod.PublicKey));
        _authBox.Items.Add(AuthItem("SSH Agent", SessionAuthMethod.SshAgent));
        _authBox.SelectedIndex = 0;
        _authBox.SelectionChanged += (_, _) => UpdateAuthPanels();
        _keyPathBox = Field("");
        _passwordPanel = new StackPanel();
        _keyPanel = new StackPanel();
        _comBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        FillDetectedPorts(_comBox);
        _baudBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var baud in SerialPortCatalog.SupportedBaudRates)
            _baudBox.Items.Add(baud.ToString());
        _baudBox.SelectedItem = SerialPortCatalog.DefaultBaudRate.ToString();
        System.Windows.Automation.AutomationProperties.SetName(_hostBox, "IP");
        System.Windows.Automation.AutomationProperties.SetName(_comBox, "COM 포트 번호");
        System.Windows.Automation.AutomationProperties.SetName(_portBox, "포트");
        System.Windows.Automation.AutomationProperties.SetName(_userBox, "ID");
        System.Windows.Automation.AutomationProperties.SetName(_passwordBox, "비밀번호");
        System.Windows.Automation.AutomationProperties.SetName(_authBox, "인증");
        System.Windows.Automation.AutomationProperties.SetName(_keyPathBox, "개인키 경로");
        System.Windows.Automation.AutomationProperties.SetName(_baudBox, "Baudrate");

        var tab = 0;
        if (protocol == SessionProtocol.Serial)
        {
            panel.Children.Add(Label("COM 포트 번호"));
            panel.Children.Add(_comBox);
            panel.Children.Add(Label("Baudrate"));
            panel.Children.Add(_baudBox);
            SetTab(_comBox, tab++);
            SetTab(_baudBox, tab++);
        }
        else
        {
            panel.Children.Add(Label("IP"));
            panel.Children.Add(_hostBox);
            panel.Children.Add(Label("Port"));
            panel.Children.Add(_portBox);
            SetTab(_hostBox, tab++);
            SetTab(_portBox, tab++);
            if (protocol == SessionProtocol.Rdp)
            {
                panel.Children.Add(Label("ID"));
                panel.Children.Add(_userBox);
                panel.Children.Add(Label("비밀번호"));
                panel.Children.Add(_passwordBox);
                SetTab(_userBox, tab++);
                SetTab(_passwordBox, tab++);
            }
            else
            {
                panel.Children.Add(Label("사용자"));
                panel.Children.Add(_userBox);
                panel.Children.Add(Label("인증"));
                panel.Children.Add(_authBox);
                SetTab(_userBox, tab++);
                SetTab(_authBox, tab++);

                _passwordPanel.Children.Add(Label("비밀번호"));
                _passwordPanel.Children.Add(_passwordBox);
                _passwordPanel.Children.Add(Hint("비밀번호는 이번 연결에만 씁니다. 키 암호는 연결할 때 묻고 평문으로 저장하지 않습니다."));
                SetTab(_passwordBox, tab++);
                panel.Children.Add(_passwordPanel);

                var keyButtons = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var import = new Button { Content = "가져오기", Width = 80, Margin = new Thickness(8, 0, 0, 0) };
                var browse = new Button { Content = "찾기", Width = 64, Margin = new Thickness(8, 0, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(import, "개인키 가져오기");
                System.Windows.Automation.AutomationProperties.SetName(browse, "개인키 찾기");
                import.Click += (_, _) => ImportKey();
                browse.Click += (_, _) => BrowseKey();
                DockPanel.SetDock(import, Dock.Right);
                DockPanel.SetDock(browse, Dock.Right);
                keyButtons.Children.Add(import);
                keyButtons.Children.Add(browse);
                keyButtons.Children.Add(_keyPathBox);
                _keyPanel.Children.Add(Label("개인키 경로"));
                _keyPanel.Children.Add(keyButtons);
                _keyPanel.Children.Add(Hint("키 암호는 연결할 때만 묻습니다. 저장을 고르면 Windows DPAPI로 보관합니다."));
                SetTab(_keyPathBox, tab++);
                SetTab(browse, tab++);
                SetTab(import, tab++);
                panel.Children.Add(_keyPanel);
                UpdateAuthPanels();
            }
        }

        _error = new TextBlock
        {
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        panel.Children.Add(_error);

        var connect = new Button { Content = "연결", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "취소", Width = 80, IsCancel = true };
        System.Windows.Automation.AutomationProperties.SetName(connect, "연결");
        System.Windows.Automation.AutomationProperties.SetName(cancel, "취소");
        connect.Click += (_, _) => Accept();
        SetTab(connect, tab++);
        SetTab(cancel, tab);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 0, 16, 16)
        };
        buttons.Children.Add(connect);
        buttons.Children.Add(cancel);
        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(panel);
        Content = root;
        Loaded += (_, _) =>
        {
            if (_protocol == SessionProtocol.Serial) _comBox.Focus();
            else _hostBox.Focus();
        };
    }

    private void Accept()
    {
        var now = DateTimeOffset.UtcNow;
        if (_protocol == SessionProtocol.Serial)
        {
            var com = SelectedComPort();
            if (string.IsNullOrWhiteSpace(com))
            {
                _error.Text = "검색된 COM 포트를 선택하십시오.";
                return;
            }
            if (!int.TryParse(_baudBox.SelectedItem as string, out var baud)) baud = SerialPortCatalog.DefaultBaudRate;
            Session = new SessionProfile
            {
                Id = "adhoc-serial-" + Guid.NewGuid().ToString("N"),
                Name = com + " " + baud,
                Folder = "시작",
                Host = com,
                Port = baud,
                Username = "serial",
                Protocol = SessionProtocol.Serial,
                SerialPort = com,
                BaudRate = baud,
                CreatedUtc = now,
                UpdatedUtc = now
            };
            DialogResult = true;
            return;
        }

        var target = _hostBox.Text.Trim();
        if (target.Length == 0)
        {
            _error.Text = "IP를 입력하십시오.";
            return;
        }

        if (!int.TryParse(_portBox.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            _error.Text = "포트는 1부터 65535 사이의 숫자여야 합니다.";
            return;
        }

        if (_protocol is SessionProtocol.Sftp or SessionProtocol.Ssh)
        {
            var user = _userBox.Text.Trim();
            if (user.Length == 0)
            {
                _error.Text = "사용자를 입력하십시오.";
                return;
            }
            var sftp = _protocol == SessionProtocol.Sftp;
            var auth = SelectedAuth();
            string? keyPath = null;
            if (auth == SessionAuthMethod.PublicKey)
            {
                keyPath = _keyPathBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(keyPath) || !File.Exists(keyPath))
                {
                    _error.Text = "존재하는 개인키 파일을 지정하십시오.";
                    return;
                }
            }
            Password = auth is SessionAuthMethod.Password or SessionAuthMethod.KeyboardInteractiveThenPassword
                ? _passwordBox.Password
                : "";
            Session = new SessionProfile
            {
                Id = "adhoc-" + (sftp ? "sftp-" : "ssh-") + Guid.NewGuid().ToString("N"),
                Name = (sftp ? "SFTP " : "") + user + "@" + target,
                Folder = "시작",
                Host = target,
                Port = port,
                Username = user,
                AuthMethod = auth,
                PrivateKeyPath = keyPath,
                Protocol = sftp ? SessionProtocol.Sftp : SessionProtocol.Ssh,
                CreatedUtc = now,
                UpdatedUtc = now
            };
            DialogResult = true;
            return;
        }

        var rdpUser = _userBox.Text.Trim();
        if (rdpUser.Length == 0)
        {
            _error.Text = "ID를 입력하십시오.";
            return;
        }

        Password = _passwordBox.Password;
        Session = new SessionProfile
        {
            Id = "adhoc-rdp-" + Guid.NewGuid().ToString("N"),
            Name = "RDP " + target,
            Folder = "시작",
            Host = target,
            Port = port,
            Username = rdpUser,
            Protocol = SessionProtocol.Rdp,
            CreatedUtc = now,
            UpdatedUtc = now
        };
        DialogResult = true;
    }

    private void UpdateAuthPanels()
    {
        if (_passwordPanel is null || _keyPanel is null) return;
        var auth = SelectedAuth();
        var publicKey = auth == SessionAuthMethod.PublicKey;
        var needsPassword = auth is SessionAuthMethod.Password or SessionAuthMethod.KeyboardInteractiveThenPassword;
        _passwordPanel.Visibility = needsPassword ? Visibility.Visible : Visibility.Collapsed;
        _keyPanel.Visibility = publicKey ? Visibility.Visible : Visibility.Collapsed;
        _passwordBox.IsTabStop = needsPassword;
        _keyPathBox.IsTabStop = publicKey;
        InvalidateMeasure();
        UpdateLayout();
    }

    private void BrowseKey()
    {
        var dialog = new OpenFileDialog
        {
            Title = "개인키 선택",
            Filter = "모든 파일|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true) _keyPathBox.Text = dialog.FileName;
    }

    private void ImportKey()
    {
        var dialog = new OpenFileDialog
        {
            Title = "개인키 가져오기",
            Filter = "모든 파일|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _keyPathBox.Text = PrivateKeyStore.Import(dialog.FileName);
            _error.Text = "";
        }
        catch (Exception ex)
        {
            _error.Text = "개인키를 가져오지 못했습니다: " + ex.Message;
        }
    }

    private SessionAuthMethod SelectedAuth()
    {
        if (_authBox.SelectedItem is ComboBoxItem item && item.Tag is SessionAuthMethod method)
            return method;
        return SessionAuthMethod.KeyboardInteractiveThenPassword;
    }

    private static ComboBoxItem AuthItem(string label, SessionAuthMethod method) => new()
    {
        Content = label,
        Tag = method
    };

    private static void FillDetectedPorts(ComboBox box)
    {
        foreach (var port in SerialPortCatalog.List())
        {
            box.Items.Add(new ComboBoxItem
            {
                Content = port.DisplayName,
                Tag = port.PortName
            });
        }
        if (box.Items.Count == 0)
            box.Items.Add(new ComboBoxItem { Content = "COM 포트 없음", Tag = "" });
        box.SelectedIndex = 0;
    }

    private string SelectedComPort() =>
        _comBox.SelectedItem is ComboBoxItem item ? item.Tag as string ?? "" : "";

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 0, 0, 4),
        Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 8),
        Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiMutedBrush")
    };

    private static TextBox Field(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 0, 0, 8)
    };

    private static void SetTab(Control control, int index)
    {
        control.IsTabStop = true;
        KeyboardNavigation.SetTabIndex(control, index);
    }
}
