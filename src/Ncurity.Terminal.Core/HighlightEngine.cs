using System.Text;
using System.Text.RegularExpressions;

namespace Ncurity.Terminal;

public sealed record HighlightSpan(int Start, int Length, string Keyword, string ColorHex, string? BackgroundHex);

/// <summary>
/// Matches imported highlight rules against visible text.
/// Original receive data, copy text, and logs are not rewritten.
/// Ejes Original keeps the stored keywords, including matches inside longer words.
/// </summary>
public sealed class HighlightEngine
{
    private readonly IReadOnlyList<CompiledRule> _rules;
    private readonly TimeSpan _regexTimeout;

    public HighlightEngine(HighlightProfile profile, TimeSpan? regexTimeout = null)
    {
        _regexTimeout = regexTimeout ?? TimeSpan.FromMilliseconds(50);
        var palette = ParsePalette(profile.Colors);
        _rules = profile.Rules
            .Where(r => r.Enable == "1")
            .Select(r => new CompiledRule(r, ResolveColor(r.TextColorIndex, palette), ResolveBackground(r, palette)))
            .OrderByDescending(r => r.Keyword.Length)
            .ToList();
    }

    public IReadOnlyList<HighlightSpan> HighlightVisible(string original)
    {
        var visible = StripAnsiKeepMap(original, out var map);
        if (visible.Length == 0) return [];
        var taken = new bool[visible.Length];
        var spans = new List<HighlightSpan>();

        foreach (var rule in _rules)
        {
            if (rule.UseRegex) ApplyRegex(rule, visible, taken, map, spans);
            else ApplyLiteral(rule, visible, taken, map, spans);
        }

        spans.Sort((a, b) => a.Start.CompareTo(b.Start));
        return spans;
    }

    private void ApplyLiteral(CompiledRule rule, string visible, bool[] taken, int[] map, List<HighlightSpan> spans)
    {
        if (rule.Keyword.Length == 0) return;
        var comparison = rule.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var start = 0;
        while (start <= visible.Length - rule.Keyword.Length)
        {
            var idx = visible.IndexOf(rule.Keyword, start, comparison);
            if (idx < 0) break;
            var len = rule.Keyword.Length;
            if (!Overlaps(taken, idx, len))
            {
                Mark(taken, idx, len);
                spans.Add(new HighlightSpan(map[idx], map[idx + len - 1] - map[idx] + 1, rule.Keyword, rule.ColorHex, rule.BackgroundHex));
            }
            start = idx + 1;
        }
    }

    private void ApplyRegex(CompiledRule rule, string visible, bool[] taken, int[] map, List<HighlightSpan> spans)
    {
        var options = RegexOptions.CultureInvariant | RegexOptions.Multiline;
        if (!rule.CaseSensitive) options |= RegexOptions.IgnoreCase;
        Regex regex;
        try
        {
            regex = new Regex(rule.Keyword, options, _regexTimeout);
        }
        catch (ArgumentException)
        {
            return;
        }

        try
        {
            foreach (Match match in regex.Matches(visible))
            {
                if (!match.Success || match.Length == 0) continue;
                if (Overlaps(taken, match.Index, match.Length)) continue;
                Mark(taken, match.Index, match.Length);
                spans.Add(new HighlightSpan(map[match.Index], map[match.Index + match.Length - 1] - map[match.Index] + 1, rule.Keyword, rule.ColorHex, rule.BackgroundHex));
            }
        }
        catch (RegexMatchTimeoutException)
        {
        }
    }

    internal static string StripAnsiKeepMap(string original, out int[] map)
    {
        var visible = new StringBuilder(original.Length);
        var indexes = new List<int>(original.Length);
        for (var i = 0; i < original.Length; i++)
        {
            var c = original[i];
            if (c == '\x1b' && i + 1 < original.Length)
            {
                var next = original[i + 1];
                if (next == '[')
                {
                    i += 2;
                    while (i < original.Length && (original[i] < '@' || original[i] > '~')) i++;
                    continue;
                }
                if (next == ']')
                {
                    i += 2;
                    while (i < original.Length && original[i] != '\x07' && !(original[i] == '\x1b' && i + 1 < original.Length && original[i + 1] == '\\'))
                        i++;
                    if (i < original.Length && original[i] == '\x1b') i++;
                    continue;
                }
            }
            visible.Append(c);
            indexes.Add(i);
        }
        map = indexes.ToArray();
        return visible.ToString();
    }

    private static string[] ParsePalette(string colors)
    {
        return colors.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static string ResolveColor(string textColorIndex, string colors)
        => ResolveColor(textColorIndex, ParsePalette(colors));

    public static string EnsureContrast(string foreground, string background)
    {
        if (!TryHexColor(foreground, out var fg) || !TryHexColor(background, out var bg))
            return foreground;
        if (ContrastRatio(fg, bg) >= 3.0) return fg;
        return RelativeLuminance(bg) > 0.55 ? Darken(fg) : Lighten(fg);
    }

    public static string? VisibleBackground(string? ruleBackground, string highlightColor, string terminalBackground)
    {
        if (!string.IsNullOrWhiteSpace(ruleBackground)) return ruleBackground;
        if (!TryHexColor(terminalBackground, out var bg) || RelativeLuminance(bg) <= 0.55)
            return null;
        if (!TryHexColor(highlightColor, out var color))
            color = "#55FFFF";
        return SoftBlock(color);
    }

    private static string? ResolveBackground(HighlightRule rule, string[] palette)
    {
        if (rule.TermBackColor == "1") return null;
        if (string.IsNullOrWhiteSpace(rule.BackColorIndex)) return null;
        return ResolveColor(rule.BackColorIndex, palette);
    }

    private static double ContrastRatio(string first, string second)
    {
        var lighter = Math.Max(RelativeLuminance(first), RelativeLuminance(second));
        var darker = Math.Min(RelativeLuminance(first), RelativeLuminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(string hex)
    {
        static double Channel(int value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        var r = Convert.ToInt32(hex.Substring(1, 2), 16);
        var g = Convert.ToInt32(hex.Substring(3, 2), 16);
        var b = Convert.ToInt32(hex.Substring(5, 2), 16);
        return 0.2126 * Channel(r) + 0.7152 * Channel(g) + 0.0722 * Channel(b);
    }

    private static string Darken(string hex)
    {
        var r = Convert.ToInt32(hex.Substring(1, 2), 16) * 35 / 100;
        var g = Convert.ToInt32(hex.Substring(3, 2), 16) * 35 / 100;
        var b = Convert.ToInt32(hex.Substring(5, 2), 16) * 35 / 100;
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static string Lighten(string hex)
    {
        var r = Math.Min(255, Convert.ToInt32(hex.Substring(1, 2), 16) + 90);
        var g = Math.Min(255, Convert.ToInt32(hex.Substring(3, 2), 16) + 90);
        var b = Math.Min(255, Convert.ToInt32(hex.Substring(5, 2), 16) + 90);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static string SoftBlock(string hex)
    {
        var r = Convert.ToInt32(hex.Substring(1, 2), 16);
        var g = Convert.ToInt32(hex.Substring(3, 2), 16);
        var b = Convert.ToInt32(hex.Substring(5, 2), 16);
        r = (r * 45 + 255 * 55) / 100;
        g = (g * 45 + 255 * 55) / 100;
        b = (b * 45 + 210 * 55) / 100;
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static string ResolveColor(string textColorIndex, string[] palette)
    {
        if (TryHexColor(textColorIndex, out var hex))
            return hex;
        if (int.TryParse(textColorIndex, out var index))
        {
            var paletteIndex = index >= 281 ? index - 281 : index;
            if (paletteIndex >= 0 && paletteIndex < palette.Length && palette[paletteIndex].Length == 6)
                return "#" + BgrToRgb(palette[paletteIndex]);
        }
        return "#55ffff";
    }

    public static bool TryHexColor(string? value, out string hex)
    {
        hex = "";
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();
        if (text.StartsWith('#')) text = text[1..];
        if (text.Length != 6) return false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var digit = c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
            if (!digit) return false;
        }
        hex = "#" + text.ToUpperInvariant();
        return true;
    }

    private static string BgrToRgb(string bgr)
    {
        return string.Concat(bgr.AsSpan(4, 2), bgr.AsSpan(2, 2), bgr.AsSpan(0, 2));
    }

    private static bool Overlaps(bool[] taken, int index, int length)
    {
        for (var i = 0; i < length; i++)
        {
            if (taken[index + i]) return true;
        }
        return false;
    }

    private static void Mark(bool[] taken, int index, int length)
    {
        for (var i = 0; i < length; i++) taken[index + i] = true;
    }

    private sealed class CompiledRule
    {
        public CompiledRule(HighlightRule rule, string colorHex, string? backgroundHex)
        {
            Keyword = rule.Keyword;
            UseRegex = rule.UseRegex == "1";
            CaseSensitive = rule.CaseSens == "1";
            ColorHex = colorHex;
            BackgroundHex = backgroundHex;
        }

        public string Keyword { get; }
        public bool UseRegex { get; }
        public bool CaseSensitive { get; }
        public string ColorHex { get; }
        public string? BackgroundHex { get; }
    }
}
