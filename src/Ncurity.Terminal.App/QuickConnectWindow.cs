using System.Windows;
using System.Windows.Controls;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

internal sealed class QuickConnectWindow : Window
{
    private readonly SessionProtocol _protocol;
    private readonly TextBox _hostBox;
    private readonly TextBox _portBox;
    private readonly TextBox _userBox;
    private readonly ComboBox _baudBox;
    private readonly TextBlock _error;

    public SessionProfile? Session { get; private set; }

    public QuickConnectWindow(SessionProtocol protocol)
    {
        _protocol = protocol;
        Title = protocol switch
        {
            SessionProtocol.Sftp => "SFTP 빠른 연결",
            SessionProtocol.Ssh => "SSH 빠른 연결",
            SessionProtocol.Serial => "Serial 빠른 연결",
            _ => "RDP 빠른 연결"
        };
        Width = 420;
        Height = protocol is SessionProtocol.Sftp or SessionProtocol.Ssh ? 320 : 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (System.Windows.Media.Brush)Application.Current.FindResource("UiPanelBrush");
        System.Windows.Automation.AutomationProperties.SetName(this, Title);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = protocol == SessionProtocol.Serial
                ? "COM 포트나 IP를 입력한 뒤 연결합니다. 시작 시 자동 연결하지 않습니다."
                : "IP 또는 호스트를 입력한 뒤 연결합니다. 시작 시 자동 연결하지 않습니다.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("UiTextBrush")
        });

        panel.Children.Add(Label(protocol == SessionProtocol.Serial ? "COM 포트 또는 IP" : "IP 또는 호스트"));
        _hostBox = Field(protocol == SessionProtocol.Serial ? "COM3" : "");
        panel.Children.Add(_hostBox);

        panel.Children.Add(Label(protocol == SessionProtocol.Serial ? "속도" : "포트"));
        _portBox = Field(protocol == SessionProtocol.Rdp ? "3389" : "22");
        _baudBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var baud in SerialPortCatalog.SupportedBaudRates)
            _baudBox.Items.Add(baud.ToString());
        _baudBox.SelectedItem = SerialPortCatalog.DefaultBaudRate.ToString();
        if (protocol == SessionProtocol.Serial) panel.Children.Add(_baudBox);
        else panel.Children.Add(_portBox);

        _userBox = Field("");
        if (protocol is SessionProtocol.Sftp or SessionProtocol.Ssh)
        {
            panel.Children.Add(Label("사용자"));
            panel.Children.Add(_userBox);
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
        connect.Click += (_, _) => Accept();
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
            _error.Text = _protocol == SessionProtocol.Serial ? "COM 포트나 IP를 입력하십시오." : "IP 또는 호스트를 입력하십시오.";
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (_protocol == SessionProtocol.Serial)
        {
            var com = target.ToUpperInvariant();
            var isCom = com.StartsWith("COM", StringComparison.Ordinal) && com.Length >= 4 && com[3..].All(char.IsDigit);
            if (!isCom)
            {
                _error.Text = "Serial 연결은 COM 포트가 필요합니다. 예: COM3";
                return;
            }
            if (!int.TryParse(_baudBox.SelectedItem as string, out var baud)) baud = SerialPortCatalog.DefaultBaudRate;
            Session = new SessionProfile
            {
                Id = "adhoc-serial-" + com + "-" + baud,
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
            var user = _userBox.Text.Trim();
            if (user.Length == 0)
            {
                _error.Text = "사용자를 입력하십시오.";
                return;
            }
            var sftp = _protocol == SessionProtocol.Sftp;
            Session = new SessionProfile
            {
                Id = (sftp ? "adhoc-sftp-" : "adhoc-ssh-") + user + "@" + target + ":" + port,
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

        Session = new SessionProfile
        {
            Id = "adhoc-rdp-" + target + ":" + port,
            Name = "RDP " + target,
            Folder = "시작",
            Host = target,
            Port = port,
            Username = "",
            Protocol = SessionProtocol.Rdp,
            CreatedUtc = now,
            UpdatedUtc = now
        };
        DialogResult = true;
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
}
