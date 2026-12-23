using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

public partial class SessionEditWindow : Window
{
    private readonly SessionProfile? _existing;

    public SessionProfile? SavedSession { get; private set; }
    public string SavedPassword { get; private set; } = "";

    public SessionEditWindow(SessionProfile? existing)
    {
        InitializeComponent();
        _existing = existing;
        HeadingText.Text = existing is null ? "새 세션" : "세션 속성";
        Title = HeadingText.Text;
        RefreshPorts();
        PasswordTab.Enable(PasswordBox);

        if (existing is null)
        {
            NameBox.Text = "";
            FolderBox.Text = "";
            HostBox.Text = "";
            PortBox.Text = "22";
            UsernameBox.Text = "";
            KeyPathBox.Text = "";
            SelectAuth(SessionAuthMethod.KeyboardInteractiveThenPassword);
            SelectProtocol(SessionProtocol.Ssh);
            SelectBaud(SerialPortCatalog.DefaultBaudRate);
            SelectEncoding("utf-8");
            SelectTheme("");
            JumpPortBox.Text = "22";
        }
        else
        {
            NameBox.Text = existing.Name;
            FolderBox.Text = existing.Folder;
            HostBox.Text = existing.Host;
            PortBox.Text = existing.Port.ToString();
            UsernameBox.Text = existing.Username;
            KeyPathBox.Text = existing.PrivateKeyPath ?? "";
            SelectAuth(existing.AuthMethod);
            SelectProtocol(existing.Protocol);
            SelectBaud(existing.BaudRate);
            SelectPort(existing.SerialPort);
            SelectEncoding(existing.Encoding);
            SelectTheme(existing.Theme);
            JumpHostBox.Text = existing.JumpHost;
            JumpPortBox.Text = existing.JumpPort.ToString();
            JumpUserBox.Text = existing.JumpUsername;
            ProxyHostBox.Text = existing.ProxyHost;
            ProxyPortBox.Text = existing.ProxyPort > 0 ? existing.ProxyPort.ToString() : "";
            LocalForwardBox.Text = existing.LocalForward;
            RemoteForwardBox.Text = existing.RemoteForward;
            if (!AppSettings.Current.PrivacyMode)
                PasswordBox.Password = CredentialVault.TryRead(existing.Id) ?? "";
        }

        UpdateProtocolPanels();
        Loaded += (_, _) => NameBox.Focus();
    }

    private void ProtocolBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateProtocolPanels();
    private void AuthBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAuthPanels();
    private void RefreshPorts_Click(object sender, RoutedEventArgs e) => RefreshPorts();

    private void UpdateProtocolPanels()
    {
        if (HostLabel is null || HostBox is null || PortLabel is null || PortBox is null ||
            UserLabel is null || UsernameBox is null || AuthLabel is null || AuthBox is null ||
            SerialPanel is null || KeyPanel is null || PasswordHint is null || RdpHint is null ||
            EncodingPanel is null || PasswordLabel is null || PasswordBox is null)
        {
            return;
        }

        var protocol = SelectedProtocol();
        var sshLike = protocol is SessionProtocol.Ssh or SessionProtocol.Sftp;
        var serial = protocol == SessionProtocol.Serial;
        var rdp = protocol == SessionProtocol.Rdp;
        HostLabel.Visibility = serial ? Visibility.Collapsed : Visibility.Visible;
        HostBox.Visibility = serial ? Visibility.Collapsed : Visibility.Visible;
        PortLabel.Visibility = serial ? Visibility.Collapsed : Visibility.Visible;
        PortBox.Visibility = serial ? Visibility.Collapsed : Visibility.Visible;
        UserLabel.Visibility = sshLike ? Visibility.Visible : Visibility.Collapsed;
        UsernameBox.Visibility = sshLike ? Visibility.Visible : Visibility.Collapsed;
        AuthLabel.Visibility = sshLike ? Visibility.Visible : Visibility.Collapsed;
        AuthBox.Visibility = sshLike ? Visibility.Visible : Visibility.Collapsed;
        SerialPanel.Visibility = serial ? Visibility.Visible : Visibility.Collapsed;
        EncodingPanel.Visibility = sshLike || serial ? Visibility.Visible : Visibility.Collapsed;
        KeyPanel.Visibility = sshLike && SelectedAuth() == SessionAuthMethod.PublicKey ? Visibility.Visible : Visibility.Collapsed;
        PasswordHint.Visibility = sshLike && SelectedAuth() != SessionAuthMethod.PublicKey ? Visibility.Visible : Visibility.Collapsed;
        RdpHint.Visibility = rdp ? Visibility.Visible : Visibility.Collapsed;
        var showPassword = rdp || (sshLike && SelectedAuth() is SessionAuthMethod.Password or SessionAuthMethod.KeyboardInteractive or SessionAuthMethod.KeyboardInteractiveThenPassword);
        PasswordLabel.Visibility = showPassword ? Visibility.Visible : Visibility.Collapsed;
        PasswordBox.Visibility = showPassword ? Visibility.Visible : Visibility.Collapsed;
        if (rdp && (string.IsNullOrWhiteSpace(PortBox.Text) || PortBox.Text.Trim() == "22"))
            PortBox.Text = "3389";
        if (sshLike && PortBox.Text.Trim() == "3389" && _existing is null)
            PortBox.Text = "22";
    }

    private void UpdateAuthPanels()
    {
        if (KeyPanel is null || PasswordHint is null) return;
        if (SelectedProtocol() is not (SessionProtocol.Ssh or SessionProtocol.Sftp)) return;
        var publicKey = SelectedAuth() == SessionAuthMethod.PublicKey;
        KeyPanel.Visibility = publicKey ? Visibility.Visible : Visibility.Collapsed;
        PasswordHint.Visibility = publicKey ? Visibility.Collapsed : Visibility.Visible;
        UpdateProtocolPanels();
    }

    private void RefreshPorts()
    {
        var selected = SelectedPortName();
        SerialPortBox.Items.Clear();
        foreach (var port in SerialPortCatalog.List())
        {
            SerialPortBox.Items.Add(new ComboBoxItem
            {
                Content = port.DisplayName,
                Tag = port.PortName
            });
        }
        if (SerialPortBox.Items.Count == 0)
        {
            SerialPortBox.Items.Add(new ComboBoxItem { Content = "COM 포트 없음", Tag = "" });
        }
        SelectPort(selected);
    }

    private void SelectProtocol(SessionProtocol protocol)
    {
        foreach (ComboBoxItem item in ProtocolBox.Items)
        {
            if (item.Tag as string == protocol.ToString())
            {
                ProtocolBox.SelectedItem = item;
                return;
            }
        }
        ProtocolBox.SelectedIndex = 0;
    }

    private void SelectAuth(SessionAuthMethod method)
    {
        foreach (ComboBoxItem item in AuthBox.Items)
        {
            if (item.Tag as string == method.ToString())
            {
                AuthBox.SelectedItem = item;
                return;
            }
        }
        AuthBox.SelectedIndex = 0;
    }

    private void SelectBaud(int baud)
    {
        foreach (ComboBoxItem item in BaudBox.Items)
        {
            if (item.Tag as string == baud.ToString())
            {
                BaudBox.SelectedItem = item;
                return;
            }
        }
        BaudBox.SelectedIndex = 2;
    }

    private void SelectPort(string? portName)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            if (SerialPortBox.Items.Count > 0) SerialPortBox.SelectedIndex = 0;
            return;
        }
        foreach (ComboBoxItem item in SerialPortBox.Items)
        {
            if (string.Equals(item.Tag as string, portName, StringComparison.OrdinalIgnoreCase))
            {
                SerialPortBox.SelectedItem = item;
                return;
            }
        }
        SerialPortBox.Items.Add(new ComboBoxItem { Content = portName, Tag = portName });
        SerialPortBox.SelectedIndex = SerialPortBox.Items.Count - 1;
    }

    private SessionProtocol SelectedProtocol()
    {
        if (ProtocolBox.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<SessionProtocol>(tag, out var protocol))
        {
            return protocol;
        }
        return SessionProtocol.Ssh;
    }

    private SessionAuthMethod SelectedAuth()
    {
        if (AuthBox.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<SessionAuthMethod>(tag, out var method))
        {
            return method;
        }
        return SessionAuthMethod.KeyboardInteractiveThenPassword;
    }

    private string SelectedPortName() =>
        SerialPortBox.SelectedItem is ComboBoxItem item ? item.Tag as string ?? "" : "";

    private int SelectedBaud()
    {
        if (BaudBox.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag as string, out var baud))
            return baud;
        return SerialPortCatalog.DefaultBaudRate;
    }

    private void SelectEncoding(string? encoding)
    {
        var tag = SessionEncoding.Normalize(encoding);
        foreach (ComboBoxItem item in EncodingBox.Items)
        {
            if (item.Tag as string == tag)
            {
                EncodingBox.SelectedItem = item;
                return;
            }
        }
        EncodingBox.SelectedIndex = 0;
    }

    private string SelectedEncoding()
    {
        if (EncodingBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            return SessionEncoding.Normalize(tag);
        return "utf-8";
    }

    private void SelectTheme(string? theme)
    {
        var tag = theme ?? "";
        foreach (ComboBoxItem item in ThemeBox.Items)
        {
            if ((item.Tag as string ?? "") == tag)
            {
                ThemeBox.SelectedItem = item;
                return;
            }
        }
        ThemeBox.SelectedIndex = 0;
    }

    private string SelectedTheme()
    {
        if (ThemeBox.SelectedItem is ComboBoxItem item)
            return item.Tag as string ?? "";
        return "";
    }

    private void BrowseKey_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "개인키 선택",
            Filter = "모든 파일|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true) KeyPathBox.Text = dialog.FileName;
    }

    private void ImportKey_Click(object sender, RoutedEventArgs e)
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
            KeyPathBox.Text = PrivateKeyStore.Import(dialog.FileName);
            ErrorText.Text = "";
        }
        catch (Exception ex)
        {
            ErrorText.Text = "개인키를 가져오지 못했습니다: " + ex.Message;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        var name = NameBox.Text.Trim();
        var folder = FolderBox.Text.Trim();
        var protocol = SelectedProtocol();
        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorText.Text = "이름을 입력하십시오.";
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (protocol == SessionProtocol.Serial)
        {
            var portName = SelectedPortName();
            if (string.IsNullOrWhiteSpace(portName))
            {
                ErrorText.Text = "COM 포트를 선택하십시오.";
                return;
            }
            var baud = SelectedBaud();
            if (!SerialPortCatalog.SupportedBaudRates.Contains(baud))
            {
                ErrorText.Text = "속도는 9600, 19200, 115200만 사용합니다.";
                return;
            }
            SavedSession = new SessionProfile
            {
                Id = _existing?.Id ?? Guid.NewGuid().ToString("N"),
                Name = name,
                Folder = folder,
                Host = portName,
                Port = baud,
                Username = "serial",
                Protocol = SessionProtocol.Serial,
                SerialPort = portName,
                BaudRate = baud,
                Encoding = SelectedEncoding(),
                Theme = SelectedTheme(),
                Favorite = _existing?.Favorite ?? false,
                CreatedUtc = _existing?.CreatedUtc ?? now,
                UpdatedUtc = now
            };
            SavedPassword = "";
            DialogResult = true;
            return;
        }

        var host = HostBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(host))
        {
            ErrorText.Text = "호스트를 입력하십시오.";
            return;
        }
        if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            ErrorText.Text = "포트는 1부터 65535 사이의 숫자여야 합니다.";
            return;
        }

        if (protocol == SessionProtocol.Rdp)
        {
            SavedSession = new SessionProfile
            {
                Id = _existing?.Id ?? Guid.NewGuid().ToString("N"),
                Name = name,
                Folder = folder,
                Host = host,
                Port = port,
                Username = "",
                Protocol = SessionProtocol.Rdp,
                Theme = SelectedTheme(),
                Favorite = _existing?.Favorite ?? false,
                CreatedUtc = _existing?.CreatedUtc ?? now,
                UpdatedUtc = now
            };
            SavedPassword = PasswordBox.Password;
            DialogResult = true;
            return;
        }

        var username = UsernameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(username))
        {
            ErrorText.Text = "사용자를 입력하십시오.";
            return;
        }

        var auth = SelectedAuth();
        string? keyPath = null;
        if (auth == SessionAuthMethod.PublicKey)
        {
            keyPath = KeyPathBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(keyPath) || !File.Exists(keyPath))
            {
                ErrorText.Text = "존재하는 개인키 파일을 지정하십시오.";
                return;
            }
        }

        if (!int.TryParse(JumpPortBox.Text.Trim(), out var jumpPort) || jumpPort is < 1 or > 65535)
            jumpPort = 22;
        var proxyPort = 0;
        if (!string.IsNullOrWhiteSpace(ProxyPortBox.Text) &&
            (!int.TryParse(ProxyPortBox.Text.Trim(), out proxyPort) || proxyPort is < 1 or > 65535))
        {
            ErrorText.Text = "프록시 포트는 1부터 65535 사이의 숫자여야 합니다.";
            return;
        }

        SavedSession = new SessionProfile
        {
            Id = _existing?.Id ?? Guid.NewGuid().ToString("N"),
            Name = name,
            Folder = folder,
            Host = host,
            Port = port,
            Username = username,
            AuthMethod = auth,
            PrivateKeyPath = keyPath,
            Protocol = protocol == SessionProtocol.Sftp ? SessionProtocol.Sftp : SessionProtocol.Ssh,
            Favorite = _existing?.Favorite ?? false,
            Encoding = SelectedEncoding(),
            Theme = SelectedTheme(),
            JumpHost = JumpHostBox.Text.Trim(),
            JumpPort = jumpPort,
            JumpUsername = JumpUserBox.Text.Trim(),
            ProxyHost = ProxyHostBox.Text.Trim(),
            ProxyPort = proxyPort,
            LocalForward = LocalForwardBox.Text.Trim(),
            RemoteForward = RemoteForwardBox.Text.Trim(),
            CreatedUtc = _existing?.CreatedUtc ?? now,
            UpdatedUtc = now
        };
        SavedPassword = auth is SessionAuthMethod.PublicKey or SessionAuthMethod.SshAgent
            ? ""
            : PasswordBox.Password;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
