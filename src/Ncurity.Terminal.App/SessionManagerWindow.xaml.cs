using System.Windows;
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
            + "  " + Session.Username + "@" + Session.Host + ":" + Session.Port;
    }
}
