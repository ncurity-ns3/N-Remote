using System.Windows.Media;

namespace Ncurity.Terminal.App;

internal sealed class CustomSessionTheme
{
    public string Background { get; set; } = "#10243A";
    public string Foreground { get; set; } = "#F4F7FB";
    public string BoldForeground { get; set; } = "#FFFFFF";
    public string Cursor { get; set; } = "#7DD3C7";
    public string CursorAccent { get; set; } = "#10243A";
    public string SelectionBackground { get; set; } = "#2A4A66";
    public string Black { get; set; } = "#10243A";
    public string Red { get; set; } = "#F97066";
    public string Green { get; set; } = "#6FCF97";
    public string Yellow { get; set; } = "#F2C94C";
    public string Blue { get; set; } = "#7AB8FF";
    public string Magenta { get; set; } = "#E0A3D4";
    public string Cyan { get; set; } = "#7DD3C7";
    public string White { get; set; } = "#D5DCE3";
    public string BrightBlack { get; set; } = "#8B97A3";
    public string BrightRed { get; set; } = "#FF8A80";
    public string BrightGreen { get; set; } = "#8EE0B0";
    public string BrightYellow { get; set; } = "#F6D56B";
    public string BrightBlue { get; set; } = "#9CC8FF";
    public string BrightMagenta { get; set; } = "#EBB6E1";
    public string BrightCyan { get; set; } = "#9BE4DA";
    public string BrightWhite { get; set; } = "#F7F9FB";
    public string FontFamily { get; set; } = "Consolas";
    public double FontSize { get; set; } = 14;

    public CustomSessionTheme Clone() => (CustomSessionTheme)MemberwiseClone();

    public TerminalPalette ToPalette() => new()
    {
        Name = "사용자 지정",
        Background = Normalize(Background, "#10243A"),
        Foreground = Normalize(Foreground, "#F4F7FB"),
        BoldForeground = Normalize(BoldForeground, Normalize(Foreground, "#F4F7FB")),
        Cursor = Normalize(Cursor, "#7DD3C7"),
        CursorAccent = Normalize(CursorAccent, Background),
        SelectionBackground = Normalize(SelectionBackground, "#2A4A66"),
        Black = Normalize(Black, "#10243A"),
        Red = Normalize(Red, "#F97066"),
        Green = Normalize(Green, "#6FCF97"),
        Yellow = Normalize(Yellow, "#F2C94C"),
        Blue = Normalize(Blue, "#7AB8FF"),
        Magenta = Normalize(Magenta, "#E0A3D4"),
        Cyan = Normalize(Cyan, "#7DD3C7"),
        White = Normalize(White, "#D5DCE3"),
        BrightBlack = Normalize(BrightBlack, "#8B97A3"),
        BrightRed = Normalize(BrightRed, "#FF8A80"),
        BrightGreen = Normalize(BrightGreen, "#8EE0B0"),
        BrightYellow = Normalize(BrightYellow, "#F6D56B"),
        BrightBlue = Normalize(BrightBlue, "#9CC8FF"),
        BrightMagenta = Normalize(BrightMagenta, "#EBB6E1"),
        BrightCyan = Normalize(BrightCyan, "#9BE4DA"),
        BrightWhite = Normalize(BrightWhite, "#F7F9FB"),
        FontFamily = string.IsNullOrWhiteSpace(FontFamily) ? "Consolas" : FontFamily.Trim(),
        FontSize = FontSize is >= 10 and <= 28 ? FontSize : 14
    };

    public static bool TryNormalize(string? value, out string hex)
    {
        hex = "";
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();
        if (!text.StartsWith('#')) text = "#" + text;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(text)!;
            hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string Normalize(string? value, string fallback) =>
        TryNormalize(value, out var hex) ? hex : fallback;
}
