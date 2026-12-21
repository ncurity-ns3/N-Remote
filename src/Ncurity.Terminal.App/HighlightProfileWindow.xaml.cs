using System.Windows;
using System.Windows.Controls;
using Ncurity.Terminal;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

public partial class HighlightProfileWindow : Window
{
    private readonly SqliteTerminalStore _store;
    private readonly List<EditableRule> _rules = [];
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
        _rules.Clear();
        foreach (var rule in item.Profile.Rules)
            _rules.Add(EditableRule.From(rule));
        RuleGrid.ItemsSource = null;
        RuleGrid.ItemsSource = _rules;
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        _rules.Add(new EditableRule
        {
            Number = _rules.Count + 1,
            Keyword = "",
            Description = "",
            Enable = "1",
            UseRegex = "0",
            CaseSens = "0",
            TermBackColor = "0",
            TextColorIndex = "0",
            BackColorIndex = "0",
            Bold = "0",
            Italic = "0",
            Underline = "0",
            Strikeout = "0"
        });
        RuleGrid.ItemsSource = null;
        RuleGrid.ItemsSource = _rules;
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (RuleGrid.SelectedItem is not EditableRule rule) return;
        _rules.Remove(rule);
        for (var i = 0; i < _rules.Count; i++) _rules[i].Number = i + 1;
        RuleGrid.ItemsSource = null;
        RuleGrid.ItemsSource = _rules;
    }

    private void SaveRules_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not ProfileItem item) return;
        RuleGrid.CommitEdit(DataGridEditingUnit.Row, true);
        var rules = _rules.Select(rule => rule.ToRule()).ToList();
        var target = item.Profile;
        if (target.Kind == HighlightProfileKind.Original)
        {
            target = new HighlightProfile
            {
                Id = target.Id + "-edited",
                Name = target.Name + " 편집",
                Kind = HighlightProfileKind.Improved,
                SourceFileName = target.SourceFileName,
                SourceSha256 = target.SourceSha256,
                Version = target.Version,
                Count = rules.Count.ToString(),
                Colors = target.Colors,
                Rules = rules
            };
        }
        else
        {
            target = new HighlightProfile
            {
                Id = target.Id,
                Name = target.Name,
                Kind = target.Kind,
                SourceFileName = target.SourceFileName,
                SourceSha256 = target.SourceSha256,
                Version = target.Version,
                Count = rules.Count.ToString(),
                Colors = target.Colors,
                Rules = rules
            };
        }
        _store.SaveHighlightProfile(target);
        Reload(target.Id);
        SummaryText.Text = "규칙을 저장했습니다. 원본 파일은 수정하지 않았습니다.";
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

    private sealed class EditableRule
    {
        public int Number { get; set; }
        public string Keyword { get; set; } = "";
        public string Description { get; set; } = "";
        public string Enable { get; set; } = "1";
        public string UseRegex { get; set; } = "0";
        public string CaseSens { get; set; } = "0";
        public string TermBackColor { get; set; } = "0";
        public string TextColorIndex { get; set; } = "0";
        public string BackColorIndex { get; set; } = "0";
        public string Bold { get; set; } = "0";
        public string Italic { get; set; } = "0";
        public string Underline { get; set; } = "0";
        public string Strikeout { get; set; } = "0";

        public static EditableRule From(HighlightRule rule) => new()
        {
            Number = rule.Number,
            Keyword = rule.Keyword,
            Description = rule.Description,
            Enable = rule.Enable,
            UseRegex = rule.UseRegex,
            CaseSens = rule.CaseSens,
            TermBackColor = rule.TermBackColor,
            TextColorIndex = rule.TextColorIndex,
            BackColorIndex = rule.BackColorIndex,
            Bold = rule.Bold,
            Italic = rule.Italic,
            Underline = rule.Underline,
            Strikeout = rule.Strikeout
        };

        public HighlightRule ToRule() => new()
        {
            Number = Number,
            Keyword = Keyword ?? "",
            Description = Description ?? "",
            Enable = string.IsNullOrWhiteSpace(Enable) ? "1" : Enable,
            UseRegex = string.IsNullOrWhiteSpace(UseRegex) ? "0" : UseRegex,
            CaseSens = string.IsNullOrWhiteSpace(CaseSens) ? "0" : CaseSens,
            TermBackColor = TermBackColor ?? "0",
            TextColorIndex = TextColorIndex ?? "0",
            BackColorIndex = BackColorIndex ?? "0",
            Bold = Bold ?? "0",
            Italic = Italic ?? "0",
            Underline = Underline ?? "0",
            Strikeout = Strikeout ?? "0"
        };
    }
}
