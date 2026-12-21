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
        HeadingText.Text = existing is null ? "새 세션" : "세션 편집";
        Title = HeadingText.Text;

        NameBox.Text = existing?.Name ?? "로컬 시험";
        FolderBox.Text = existing?.Folder ?? "시험";
        HostBox.Text = existing?.Host ?? LocalTestPolicy.Host;
        PortBox.Text = (existing?.Port ?? LocalTestPolicy.Port).ToString();
        UsernameBox.Text = existing?.Username ?? "ncuritytest";
        KeyPathBox.Text = existing?.PrivateKeyPath ?? AppPaths.LabPrivateKeyPath ?? "";
        AuthBox.SelectedIndex = existing?.AuthMethod == SessionAuthMethod.Password ? 1 : 0;
        UpdateAuthPanels();
    }

    private void AuthBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAuthPanels();

    private void UpdateAuthPanels()
    {
        var password = SelectedAuth() == SessionAuthMethod.Password;
        KeyPanel.Visibility = password ? Visibility.Collapsed : Visibility.Visible;
        PasswordHint.Visibility = password ? Visibility.Visible : Visibility.Collapsed;
    }

    private SessionAuthMethod SelectedAuth()
    {
        if (AuthBox.SelectedItem is ComboBoxItem item && item.Tag is string tag && tag == "Password")
            return SessionAuthMethod.Password;
        return SessionAuthMethod.PublicKey;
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
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(username))
        {
            ErrorText.Text = "이름과 사용자를 입력하십시오.";
            return;
        }

        if (!int.TryParse(PortBox.Text.Trim(), out var port))
        {
            ErrorText.Text = "포트는 숫자여야 합니다.";
            return;
        }

        try
        {
            LocalTestPolicy.EnsureLocalTestServer(host, port);
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex.Message;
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
