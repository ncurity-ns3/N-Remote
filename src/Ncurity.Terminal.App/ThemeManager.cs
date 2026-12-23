using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Ncurity.Terminal.App;

internal enum ChromeThemeMode
{
    System,
    Light,
    Dark
}

internal static class ThemeManager
{
    public static ChromeThemeMode Mode { get; private set; } = ChromeThemeMode.System;

    public static bool IsSystemLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        var value = key?.GetValue("AppsUseLightTheme");
        return value is int light ? light != 0 : true;
    }

    public static bool IsChromeLight() => Mode switch
    {
        ChromeThemeMode.Light => true,
        ChromeThemeMode.Dark => false,
        _ => IsSystemLightTheme()
    };

    public static void LoadSavedMode()
    {
        try
        {
            if (Enum.TryParse<ChromeThemeMode>(AppSettings.Current.ChromeTheme, out var saved))
            {
                Mode = saved;
                return;
            }
            var path = ModePath();
            if (!File.Exists(path)) return;
            if (Enum.TryParse<ChromeThemeMode>(File.ReadAllText(path).Trim(), out var mode))
                Mode = mode;
        }
        catch
        {
        }
    }

    public static void PreviewMode(ChromeThemeMode mode)
    {
        Mode = mode;
        ApplySystemTheme();
    }

    public static void SetMode(ChromeThemeMode mode)
    {
        Mode = mode;
        try
        {
            var settings = AppSettings.Current;
            settings.ChromeTheme = mode.ToString();
            AppSettings.Save(settings);
            Directory.CreateDirectory(Path.GetDirectoryName(ModePath())!);
            File.WriteAllText(ModePath(), mode.ToString());
        }
        catch
        {
        }
        ApplySystemTheme();
    }

    public static void ApplySystemTheme()
    {
        var app = Application.Current;
        if (app is null) return;

        var light = IsChromeLight();
        var chrome = new ResourceDictionary
        {
            Source = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative)
        };
        var controls = new ResourceDictionary
        {
            Source = new Uri("Themes/Controls.xaml", UriKind.Relative)
        };

        var icons = new ResourceDictionary
        {
            Source = new Uri("Themes/Icons.xaml", UriKind.Relative)
        };

        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(chrome);
        app.Resources.MergedDictionaries.Add(icons);
        app.Resources.MergedDictionaries.Add(controls);
    }

    private static string ModePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NCURITY Terminal",
            "chrome-theme.txt");
}
