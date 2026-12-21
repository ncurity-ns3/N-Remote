using System.Windows;
using System.Windows.Controls;
using Ncurity.Terminal;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

public partial class HighlightProfileWindow : Window
{
    private readonly SqliteTerminalStore _store;
    public HighlightProfile? AppliedProfile { get; private set; }

    public HighlightProfileWindow(SqliteTerminalStore store, string? selectedId)
    {
        InitializeComponent();
        _store = store;
        Reload(selectedId);
    }

    private void Reload(string? selectedId)
    {
        var items = _store.ListHighlightProfiles()
            .Select(p => new ProfileItem(p.Id, p.Name, _store.LoadHighlightProfile(p.Id)))
            .ToList();
        ProfileList.ItemsSource = items;
        var index = 0;
        if (!string.IsNullOrWhiteSpace(selectedId))
        {
            var found = items.FindIndex(i => i.Id == selectedId);
            if (found >= 0) index = found;
        }
        if (items.Count > 0) ProfileList.SelectedIndex = index;
        ShowSelected();
    }

    private void ProfileList_SelectionChanged(object sender, SelectionChangedEventArgs e) => ShowSelected();

    private void ShowSelected()
    {
        if (ProfileList.SelectedItem is not ProfileItem item)
        {
            SummaryText.Text = "프로필이 없습니다.";
            RuleGrid.ItemsSource = null;
            return;
        }
        SummaryText.Text = item.Profile.Name + "  규칙 " + item.Profile.Rules.Count + "개  " +
                           (item.Profile.Kind == HighlightProfileKind.Original ? "원본" : "개선") +
                           (string.IsNullOrWhiteSpace(item.Profile.SourceFileName) ? "" : "  " + item.Profile.SourceFileName);
        RuleGrid.ItemsSource = item.Profile.Rules;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not ProfileItem item) return;
        AppliedProfile = item.Profile;
        DialogResult = true;
    }

    private void Off_Click(object sender, RoutedEventArgs e)
    {
        var off = HighlightProfiles.Off();
        _store.SaveHighlightProfile(off);
        AppliedProfile = off;
        DialogResult = true;
    }

    private void Improve_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not ProfileItem item)
            return;
        if (item.Profile.Kind != HighlightProfileKind.Original)
        {
            SummaryText.Text = "개선 프로필은 원본 프로필에서만 만듭니다.";
            return;
        }
        var improved = HighlightProfiles.CreateImproved(item.Profile, item.Profile.Id + "-improved", item.Profile.Name + " 개선");
        _store.SaveHighlightProfile(improved);
        Reload(improved.Id);
    }

    private void Reimport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            HighlightProfileLoader.EnsureOriginals(_store);
            Reload((ProfileList.SelectedItem as ProfileItem)?.Id);
            SummaryText.Text = "원본 파일을 다시 가져왔습니다. 원본 파일은 수정하지 않았습니다.";
        }
        catch (Exception ex)
        {
            SummaryText.Text = "원본을 가져오지 못했습니다: " + ex.Message;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private sealed class ProfileItem
    {
        public ProfileItem(string id, string name, HighlightProfile profile)
        {
            Id = id;
            Name = name;
            Profile = profile;
            Detail = (profile.Kind == HighlightProfileKind.Original ? "원본" : "개선") + "  규칙 " + profile.Rules.Count + "개";
        }

        public string Id { get; }
        public string Name { get; }
        public string Detail { get; }
        public HighlightProfile Profile { get; }
    }
}
