using System.IO;
using System.Windows.Media;

namespace Ncurity.Terminal.App;

internal enum TerminalThemeMode
{
    FollowChrome,
    Light,
    Dark,
    SjongBlack,
    Custom
}

internal sealed class TerminalPalette
{
    public required string Name { get; init; }
    public required string Background { get; init; }
    public required string Foreground { get; init; }
    public required string BoldForeground { get; init; }
    public required string Cursor { get; init; }
    public required string CursorAccent { get; init; }
    public required string SelectionBackground { get; init; }
    public required string Black { get; init; }
    public required string Red { get; init; }
    public required string Green { get; init; }
    public required string Yellow { get; init; }
    public required string Blue { get; init; }
    public required string Magenta { get; init; }
    public required string Cyan { get; init; }
    public required string White { get; init; }
    public required string BrightBlack { get; init; }
    public required string BrightRed { get; init; }
    public required string BrightGreen { get; init; }
    public required string BrightYellow { get; init; }
    public required string BrightBlue { get; init; }
    public required string BrightMagenta { get; init; }
    public required string BrightCyan { get; init; }
    public required string BrightWhite { get; init; }
    public string FontFamily { get; init; } = "Cascadia Mono, Consolas, Malgun Gothic";
    public double FontSize { get; init; } = 14;

    public Color BackgroundColor => Parse(Background);
    public Color ForegroundColor => Parse(Foreground);

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;
}

internal static class TerminalTheme
{
    public static TerminalThemeMode Mode { get; private set; } = TerminalThemeMode.FollowChrome;

    public static readonly TerminalPalette Light = new()
    {
        Name = "NCURITY Light",
        Background = "#F7F9FA",
        Foreground = "#1B2830",
        BoldForeground = "#0B1220",
        Cursor = "#0F6E78",
        CursorAccent = "#F7F9FA",
        SelectionBackground = "#C5E0E4",
        Black = "#1B2830",
        Red = "#B42318",
        Green = "#0F7B4C",
        Yellow = "#8A6A00",
        Blue = "#175CD3",
        Magenta = "#9E3A8A",
        Cyan = "#0F6E78",
        White = "#4B5563",
        BrightBlack = "#667085",
        BrightRed = "#D92D20",
        BrightGreen = "#12B76A",
        BrightYellow = "#B54708",
        BrightBlue = "#2E90FA",
        BrightMagenta = "#C11574",
        BrightCyan = "#0E9384",
        BrightWhite = "#111827"
    };

    public static readonly TerminalPalette Dark = new()
    {
        Name = "NCURITY Dark",
        Background = "#0E141B",
        Foreground = "#E8EEF4",
        BoldForeground = "#F7F9FB",
        Cursor = "#60A5FA",
        CursorAccent = "#0E141B",
        SelectionBackground = "#1B2C44",
        Black = "#0E1216",
        Red = "#F97066",
        Green = "#6FCF97",
        Yellow = "#F2C94C",
        Blue = "#7AB8FF",
        Magenta = "#E0A3D4",
        Cyan = "#7DD3C7",
        White = "#D5DCE3",
        BrightBlack = "#8B97A3",
        BrightRed = "#FF8A80",
        BrightGreen = "#8EE0B0",
        BrightYellow = "#F6D56B",
        BrightBlue = "#9CC8FF",
        BrightMagenta = "#EBB6E1",
        BrightCyan = "#9BE4DA",
        BrightWhite = "#F7F9FB"
    };

    public static readonly TerminalPalette SjongBlack = new()
    {
        Name = "SJSONG Black",
        Background = "#000000",
        Foreground = "#00FF00",
        BoldForeground = "#FFFF00",
        Cursor = "#FFFFFF",
        CursorAccent = "#000000",
        SelectionBackground = "#36342E",
        Black = "#36342E",
        Red = "#A56434",
        Green = "#008000",
        Yellow = "#999606",
        Blue = "#8D8D8D",
        Magenta = "#7B5175",
        Cyan = "#00A2C4",
        White = "#CFD8D3",
        BrightBlack = "#535755",
        BrightRed = "#CF9E72",
        BrightGreen = "#1CC470",
        BrightYellow = "#E2E234",
        BrightBlue = "#2511D9",
        BrightMagenta = "#A97EAD",
        BrightCyan = "#50EBFC",
        BrightWhite = "#ECEEEE"
    };

    public static TerminalPalette CurrentPalette() => PaletteFor(Mode);

    public static TerminalPalette PaletteFor(TerminalThemeMode mode) => EffectiveMode(mode) switch
    {
        TerminalThemeMode.Dark => Dark,
        TerminalThemeMode.SjongBlack => SjongBlack,
        TerminalThemeMode.Custom => (AppSettings.Current.CustomSession ?? new CustomSessionTheme()).ToPalette(),
        _ => Light
    };

    public static TerminalPalette PaletteForSession(string? sessionTheme)
    {
        if (!string.IsNullOrWhiteSpace(sessionTheme) &&
            Enum.TryParse<TerminalThemeMode>(sessionTheme, out var mode))
        {
            return PaletteFor(mode);
        }
        return CurrentPalette();
    }

    public static void PreviewCustom(CustomSessionTheme theme)
    {
        AppSettings.Current.CustomSession = theme.Clone();
        Mode = TerminalThemeMode.Custom;
    }

    public static TerminalThemeMode EffectiveMode() => EffectiveMode(Mode);

    public static TerminalThemeMode EffectiveMode(TerminalThemeMode mode)
    {
        if (mode == TerminalThemeMode.Custom) return TerminalThemeMode.Custom;
        if (mode != TerminalThemeMode.FollowChrome) return mode;
        return ThemeManager.IsChromeLight() ? TerminalThemeMode.Light : TerminalThemeMode.Dark;
    }

    public static void LoadSavedMode()
    {
        try
        {
            if (Enum.TryParse<TerminalThemeMode>(AppSettings.Current.SessionTheme, out var saved))
            {
                Mode = saved;
                return;
            }
            var path = ModePath();
            if (!File.Exists(path)) return;
            if (Enum.TryParse<TerminalThemeMode>(File.ReadAllText(path).Trim(), out var mode))
                Mode = mode;
        }
        catch
        {
        }
    }

    public static void PreviewMode(TerminalThemeMode mode) => Mode = mode;

    public static void SetMode(TerminalThemeMode mode)
    {
        Mode = mode;
        try
        {
            var settings = AppSettings.Current;
            settings.SessionTheme = mode.ToString();
            AppSettings.Save(settings);
            Directory.CreateDirectory(Path.GetDirectoryName(ModePath())!);
            File.WriteAllText(ModePath(), mode.ToString());
        }
        catch
        {
        }
    }

    private static string ModePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NCURITY Terminal",
            "terminal-theme.txt");
}
