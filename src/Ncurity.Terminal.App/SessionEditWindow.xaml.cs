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

    public SessionEditWindow(SessionProfile? existing)
    {
        InitializeComponent();
        _existing = existing;
        HeadingText.Text = existing is null ? "새 세션" : "세션 속성";
        Title = HeadingText.Text;

        if (existing is null)
        {
            NameBox.Text = "";
            FolderBox.Text = "";
            HostBox.Text = "";
            PortBox.Text = "22";
            UsernameBox.Text = "";
            KeyPathBox.Text = "";
            SelectAuth(SessionAuthMethod.KeyboardInteractiveThenPassword);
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
        }

        ProtocolBox.SelectedIndex = 0;
        UpdateAuthPanels();
        Loaded += (_, _) => NameBox.Focus();
    }

    private void AuthBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAuthPanels();

    private void UpdateAuthPanels()
    {
        var publicKey = SelectedAuth() == SessionAuthMethod.PublicKey;
        KeyPanel.Visibility = publicKey ? Visibility.Visible : Visibility.Collapsed;
        PasswordHint.Visibility = publicKey ? Visibility.Collapsed : Visibility.Visible;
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

    private SessionAuthMethod SelectedAuth()
    {
        if (AuthBox.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<SessionAuthMethod>(tag, out var method))
        {
            return method;
        }
        return SessionAuthMethod.KeyboardInteractiveThenPassword;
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

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        var name = NameBox.Text.Trim();
        var folder = FolderBox.Text.Trim();
        var host = HostBox.Text.Trim();
        var username = UsernameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorText.Text = "이름을 입력하십시오.";
            return;
        }
        if (string.IsNullOrWhiteSpace(host))
        {
            ErrorText.Text = "호스트를 입력하십시오.";
            return;
        }
        if (string.IsNullOrWhiteSpace(username))
        {
            ErrorText.Text = "사용자를 입력하십시오.";
            return;
        }

        if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            ErrorText.Text = "포트는 1부터 65535 사이의 숫자여야 합니다.";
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

        var now = DateTimeOffset.UtcNow;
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
            CreatedUtc = _existing?.CreatedUtc ?? now,
            UpdatedUtc = now
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
