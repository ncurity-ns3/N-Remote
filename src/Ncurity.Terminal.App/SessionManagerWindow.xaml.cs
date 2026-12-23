using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ncurity.Terminal;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

public partial class SessionManagerWindow : Window
{
    private readonly SqliteTerminalStore _store;

    public SessionProfile? SessionToConnect { get; private set; }
    public bool SessionsChanged { get; private set; }

    public SessionManagerWindow(SqliteTerminalStore store, bool startNewSession)
    {
        InitializeComponent();
        _store = store;
        Reload();
        if (startNewSession)
            Loaded += (_, _) => New_Click(this, new RoutedEventArgs());
    }

    private void Reload(string? selectId = null)
    {
        var items = _store.ListSessions()
            .Select(s => new ManagerSessionItem(s))
            .ToList();
        SessionList.ItemsSource = items;
        if (items.Count == 0) return;
        var index = 0;
        if (!string.IsNullOrEmpty(selectId))
        {
            var found = items.FindIndex(i => i.Session.Id == selectId);
            if (found >= 0) index = found;
        }
        SessionList.SelectedIndex = index;
    }

    private void New_Click(object sender, RoutedEventArgs e) => Edit(null);

    private void NewFolder_Click(object sender, RoutedEventArgs e)
    {
        var name = Prompt("새 폴더", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        _store.SaveFolder(name.Trim());
        SessionsChanged = true;
        Reload();
    }

    private void RenameFolder_Click(object sender, RoutedEventArgs e)
    {
        if (SessionList.SelectedItem is not ManagerSessionItem item)
        {
            MessageBox.Show(this, "이름을 바꿀 폴더의 세션을 선택하십시오.", "세션 관리자");
            return;
        }
        var name = Prompt("폴더 이름 바꾸기", item.Session.Folder);
        if (string.IsNullOrWhiteSpace(name)) return;
        _store.RenameFolder(item.Session.Folder, name.Trim());
        SessionsChanged = true;
        Reload(item.Session.Id);
    }

    private void DeleteFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = SessionList.SelectedItem is ManagerSessionItem item
            ? item.Session.Folder
            : ChooseFolder();
        if (folder is null)
        {
            MessageBox.Show(this, "삭제할 폴더를 선택하십시오.", "세션 관리자");
            return;
        }

        var plan = FolderDeleteFlow.Confirm(this, _store, folder);
        if (plan is null) return;
        _store.DeleteFolder(plan.Folder, plan.MoveTo, plan.DeleteSessions);
        SessionsChanged = true;
        Reload();
    }

    private string? ChooseFolder()
    {
        var folders = _store.ListFolders();
        if (folders.Count == 0) return null;
        var dialog = new Window
        {
            Title = "폴더 삭제",
            Width = 360,
            Height = 160,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize
        };
        var combo = new System.Windows.Controls.ComboBox { Margin = new Thickness(16), IsEditable = false };
        System.Windows.Automation.AutomationProperties.SetName(combo, "삭제할 폴더");
        foreach (var folder in folders) combo.Items.Add(folder);
        combo.SelectedIndex = 0;
        var ok = new System.Windows.Controls.Button { Content = "확인", Width = 80, Margin = new Thickness(16), IsDefault = true };
        string? result = null;
        ok.Click += (_, _) => { result = combo.SelectedItem as string; dialog.DialogResult = true; };
        var panel = new DockPanel();
        DockPanel.SetDock(ok, Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(combo);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : null;
    }

    private void MoveSession_Click(object sender, RoutedEventArgs e)
    {
        if (SessionList.SelectedItem is not ManagerSessionItem item)
        {
            MessageBox.Show(this, "이동할 세션을 선택하십시오.", "세션 관리자");
            return;
        }
        var name = Prompt("세션 이동", item.Session.Folder);
        if (string.IsNullOrWhiteSpace(name)) return;
        _store.MoveSessionToFolder(item.Session.Id, name.Trim());
        SessionsChanged = true;
        Reload(item.Session.Id);
    }

    private string? Prompt(string title, string initial)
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
        System.Windows.Automation.AutomationProperties.SetName(box, "폴더 이름 입력");
        var ok = new System.Windows.Controls.Button { Content = "확인", Width = 80, Margin = new Thickness(16), IsDefault = true };
        string? result = null;
        ok.Click += (_, _) => { result = box.Text; dialog.DialogResult = true; };
        var panel = new DockPanel();
        DockPanel.SetDock(ok, Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(box);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? result : null;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (SessionList.SelectedItem is not ManagerSessionItem item)
        {
            MessageBox.Show(this, "삭제할 세션을 선택하십시오.", "세션 관리자");
            return;
        }
        DeleteSession(item);
    }

    private void RowDelete_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: ManagerSessionItem item }) return;
        DeleteSession(item);
    }

    private void DeleteSession(ManagerSessionItem item)
    {
        var answer = MessageBox.Show(
            this,
            item.Session.Name + " 세션을 삭제할까요?",
            "세션 삭제",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        _store.DeleteSession(item.Session.Id);
        CredentialVault.Delete(item.Session.Id);
        SessionsChanged = true;
        Reload();
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (SessionList.SelectedItem is not ManagerSessionItem item)
        {
            MessageBox.Show(this, "편집할 세션을 선택하십시오.", "세션 관리자");
            return;
        }
        Edit(item.Session);
    }

    private void SessionList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SessionList.SelectedItem is ManagerSessionItem item) Edit(item.Session);
    }

    private void Edit(SessionProfile? existing)
    {
        var dialog = new SessionEditWindow(existing) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.SavedSession is null) return;
        _store.SaveSession(dialog.SavedSession);
        if (!AppSettings.Current.PrivacyMode && !string.IsNullOrEmpty(dialog.SavedPassword))
            CredentialVault.Save(dialog.SavedSession.Id, dialog.SavedPassword);
        SessionsChanged = true;
        Reload(dialog.SavedSession.Id);
    }

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (SessionList.SelectedItem is not ManagerSessionItem item)
        {
            MessageBox.Show(this, "연결할 세션을 선택하십시오.", "세션 관리자");
            return;
        }
        SessionToConnect = item.Session;
        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private sealed class ManagerSessionItem
    {
        public ManagerSessionItem(SessionProfile session) => Session = session;
        public SessionProfile Session { get; }
        public string Name => Session.Name;
        public string Detail => (string.IsNullOrWhiteSpace(Session.Folder) ? "기본" : Session.Folder)
            + "  " + SessionDetail.Format(Session);
    }
}
