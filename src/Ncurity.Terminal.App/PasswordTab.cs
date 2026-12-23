using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ncurity.Terminal.App;

internal static class PasswordTab
{
    public static void Enable(PasswordBox box)
    {
        box.IsTabStop = true;
        box.Focusable = true;
        box.PreviewKeyDown += OnPreviewKeyDown;
        box.KeyDown += OnKeyDown;
    }

    private static void OnPreviewKeyDown(object sender, KeyEventArgs e) => MoveIfTab(sender, e);

    private static void OnKeyDown(object sender, KeyEventArgs e) => MoveIfTab(sender, e);

    private static void MoveIfTab(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || sender is not PasswordBox box) return;
        e.Handled = true;
        var reverse = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        if (MoveByTabIndex(box, reverse)) return;
        box.MoveFocus(new TraversalRequest(reverse
            ? FocusNavigationDirection.Previous
            : FocusNavigationDirection.Next));
    }

    private static bool MoveByTabIndex(PasswordBox box, bool reverse)
    {
        var root = Window.GetWindow(box) as DependencyObject ?? box;
        var stops = new List<Control>();
        CollectTabStops(root, stops);
        stops.Sort((left, right) =>
        {
            var byIndex = KeyboardNavigation.GetTabIndex(left).CompareTo(KeyboardNavigation.GetTabIndex(right));
            return byIndex != 0 ? byIndex : 0;
        });
        var index = stops.IndexOf(box);
        if (index < 0 || stops.Count < 2) return false;
        var next = reverse
            ? (index == 0 ? stops.Count - 1 : index - 1)
            : (index == stops.Count - 1 ? 0 : index + 1);
        return stops[next].Focus();
    }

    private static void CollectTabStops(DependencyObject root, List<Control> stops)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Control control &&
                control.IsTabStop &&
                control.Focusable &&
                control.IsEnabled &&
                control.IsVisible &&
                control is TextBox or PasswordBox or ComboBox or Button or CheckBox)
            {
                stops.Add(control);
            }
            CollectTabStops(child, stops);
        }
    }
}
