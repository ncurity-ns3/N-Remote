using System.Windows.Media;

namespace Ncurity.Terminal.App;

internal readonly record struct BroadcastColors(Color Fill, Color Text, Color Border, Color ButtonFill, Color ButtonText);

internal static class BroadcastLook
{
    public static BroadcastColors ForChrome()
    {
        return ThemeManager.IsChromeLight()
            ? Navy()
            : DarkBlue();
    }

    public static BroadcastColors ForSession(TerminalPalette palette)
    {
        var bg = palette.BackgroundColor;
        var fg = palette.ForegroundColor;
        if (IsSjong(palette))
        {
            return new BroadcastColors(
                Color.FromRgb(0x00, 0x3D, 0x00),
                Color.FromRgb(0x00, 0xFF, 0x00),
                Color.FromRgb(0x00, 0xFF, 0x00),
                Color.FromRgb(0x00, 0xFF, 0x00),
                Color.FromRgb(0x00, 0x00, 0x00));
        }

        if (Luminance(bg) >= 140)
            return Navy();

        var accent = DistinctAccent(palette, bg);
        var fill = Mix(accent, Colors.Black, 0.42);
        if (ContrastRatio(bg, fill) < 1.8)
            fill = Mix(fill, Colors.Black, 0.28);
        if (ContrastRatio(fill, Colors.White) < 4.5)
            fill = Mix(fill, Colors.Black, 0.28);
        var text = ContrastRatio(fill, Colors.White) >= ContrastRatio(fill, fg)
            ? Colors.White
            : fg;
        if (ContrastRatio(fill, text) < 4.5)
            text = ContrastOn(fill);
        return new BroadcastColors(fill, text, accent, accent, ContrastOn(accent));
    }

    private static BroadcastColors Navy() => new(
        Color.FromRgb(0x1B, 0x3A, 0x6B),
        Colors.White,
        Color.FromRgb(0x12, 0x28, 0x48),
        Color.FromRgb(0xFF, 0xFF, 0xFF),
        Color.FromRgb(0x1B, 0x3A, 0x6B));

    private static BroadcastColors DarkBlue() => new(
        Color.FromRgb(0x1D, 0x4E, 0xD8),
        Colors.White,
        Color.FromRgb(0x60, 0xA5, 0xFA),
        Color.FromRgb(0xE8, 0xEE, 0xF4),
        Color.FromRgb(0x1D, 0x4E, 0xD8));

    private static bool IsSjong(TerminalPalette palette) =>
        string.Equals(palette.Name, "SJSONG Black", StringComparison.OrdinalIgnoreCase) ||
        (palette.Background.Equals("#000000", StringComparison.OrdinalIgnoreCase) &&
         palette.Foreground.Equals("#00FF00", StringComparison.OrdinalIgnoreCase));

    private static Color DistinctAccent(TerminalPalette palette, Color bg)
    {
        foreach (var hex in new[] { palette.Cursor, palette.Cyan, palette.Blue, palette.Green, palette.Yellow })
        {
            var color = Parse(hex);
            if (ContrastRatio(bg, color) >= 2.2 && Luminance(color) >= 70)
                return color;
        }
        return Color.FromRgb(0x60, 0xA5, 0xFA);
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    private static double Luminance(Color color) =>
        (color.R * 299 + color.G * 587 + color.B * 114) / 1000.0;

    private static Color ContrastOn(Color background) =>
        Luminance(background) >= 150
            ? Color.FromRgb(0x12, 0x1A, 0x22)
            : Colors.White;

    private static double ContrastRatio(Color a, Color b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    private static Color Mix(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromRgb(
            (byte)(from.R + (to.R - from.R) * amount),
            (byte)(from.G + (to.G - from.G) * amount),
            (byte)(from.B + (to.B - from.B) * amount));
    }
}
