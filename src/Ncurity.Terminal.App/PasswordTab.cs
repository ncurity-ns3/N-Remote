using System.Windows.Controls;
using System.Windows.Input;

namespace Ncurity.Terminal.App;

internal static class PasswordTab
{
    public static void Enable(PasswordBox box)
    {
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Tab) return;
            e.Handled = true;
            var direction = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift
                ? FocusNavigationDirection.Previous
                : FocusNavigationDirection.Next;
            box.MoveFocus(new TraversalRequest(direction));
        };
    }
}
