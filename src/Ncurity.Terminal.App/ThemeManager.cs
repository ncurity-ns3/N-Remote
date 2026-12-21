using System.Windows;
using Microsoft.Win32;

namespace Ncurity.Terminal.App;

internal static class ThemeManager
{
    public static bool IsSystemLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        var value = key?.GetValue("AppsUseLightTheme");
        return value is int light ? light != 0 : true;
    }

    public static void ApplySystemTheme()
    {
        var app = Application.Current;
        if (app is null) return;

        var light = IsSystemLightTheme();
        var chrome = new ResourceDictionary
        {
            Source = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative)
        };
        var controls = new ResourceDictionary
        {
            Source = new Uri("Themes/Controls.xaml", UriKind.Relative)
        };

        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(chrome);
        app.Resources.MergedDictionaries.Add(controls);
    }
}
