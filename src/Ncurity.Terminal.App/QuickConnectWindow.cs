using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

internal sealed class QuickConnectWindow : Window
{
    private readonly SessionProtocol _protocol;
    private readonly TextBox _hostBox;
    private readonly TextBox _portBox;
    private readonly TextBox _userBox;
    private readonly PasswordBox _passwordBox;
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
        Width = 380;
        Height = protocol == SessionProtocol.Rdp ? 400 : 300;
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
        _userBox = Field("");
        _passwordBox = new PasswordBox { Margin = new Thickness(0, 0, 0, 8) };
        PasswordTab.Enable(_passwordBox);
        _baudBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var baud in SerialPortCatalog.SupportedBaudRates)
            _baudBox.Items.Add(baud.ToString());
        _baudBox.SelectedItem = SerialPortCatalog.DefaultBaudRate.ToString();
        System.Windows.Automation.AutomationProperties.SetName(_hostBox, protocol == SessionProtocol.Serial ? "COM 포트 번호" : "IP");
        System.Windows.Automation.AutomationProperties.SetName(_portBox, "포트");
        System.Windows.Automation.AutomationProperties.SetName(_userBox, "ID");
        System.Windows.Automation.AutomationProperties.SetName(_passwordBox, "비밀번호");
        System.Windows.Automation.AutomationProperties.SetName(_baudBox, "Baudrate");

        var tab = 0;
        if (protocol == SessionProtocol.Serial)
        {
            panel.Children.Add(Label("COM 포트 번호"));
            panel.Children.Add(_hostBox);
            panel.Children.Add(Label("Baudrate"));
            panel.Children.Add(_baudBox);
            SetTab(_hostBox, tab++);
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
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(connect);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => _hostBox.Focus();
    }

    private void Accept()
    {
        var target = _hostBox.Text.Trim();
        if (target.Length == 0)
        {
            _error.Text = _protocol == SessionProtocol.Serial ? "COM 포트 번호를 입력하십시오." : "IP를 입력하십시오.";
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (_protocol == SessionProtocol.Serial)
        {
            var com = NormalizeCom(target);
            if (com is null)
            {
                _error.Text = "COM 포트 번호를 입력하십시오. 예: 3 또는 COM3";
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

        if (!int.TryParse(_portBox.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            _error.Text = "포트는 1부터 65535 사이의 숫자여야 합니다.";
            return;
        }

        if (_protocol is SessionProtocol.Sftp or SessionProtocol.Ssh)
        {
            var user = Environment.UserName;
            var sftp = _protocol == SessionProtocol.Sftp;
            Session = new SessionProfile
            {
                Id = "adhoc-" + (sftp ? "sftp-" : "ssh-") + Guid.NewGuid().ToString("N"),
                Name = (sftp ? "SFTP " : "") + user + "@" + target,
                Folder = "시작",
                Host = target,
                Port = port,
                Username = user,
                AuthMethod = SessionAuthMethod.KeyboardInteractiveThenPassword,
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

    private static string? NormalizeCom(string value)
    {
        var text = value.Trim().ToUpperInvariant();
        if (text.StartsWith("COM", StringComparison.Ordinal) && text.Length >= 4 && text[3..].All(char.IsDigit))
            return text;
        if (text.All(char.IsDigit) && text.Length > 0)
            return "COM" + text;
        return null;
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 0, 0, 4),
        Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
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
