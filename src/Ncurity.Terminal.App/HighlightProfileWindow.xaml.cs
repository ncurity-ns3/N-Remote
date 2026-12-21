using System.Windows;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

public partial class HighlightProfileWindow : Window
{
    public HighlightProfileWindow(HighlightProfile profile)
    {
        InitializeComponent();
        SummaryText.Text = profile.Name + "  규칙 " + profile.Rules.Count + "개  원본 " + profile.SourceFileName;
        RuleGrid.ItemsSource = profile.Rules;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
