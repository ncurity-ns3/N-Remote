using System.Text;

namespace Phase0.Parser;

internal sealed class IniDocument
{
    public Encoding Encoding { get; init; } = Encoding.Unicode;
    public bool HadUtf16LeBom { get; init; }
    public List<IniSection> Sections { get; } = [];
}

internal sealed class IniSection
{
    public required string Name { get; init; }
    public List<KeyValuePair<string, string>> Entries { get; } = [];
    public string? Get(string key) =>
        Entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
}

internal static class Utf16IniParser
{
    public static IniDocument Parse(byte[] bytes)
    {
        var hadBom = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE;
        var encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
        var text = encoding.GetString(hadBom ? bytes[2..] : bytes);
        var doc = new IniDocument { Encoding = encoding, HadUtf16LeBom = hadBom };
        IniSection? current = null;
        foreach (var rawLine in SplitLines(text))
        {
            var line = rawLine;
            if (line.Length == 0) continue;
            if (line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                current = new IniSection { Name = line[1..^1] };
                doc.Sections.Add(current);
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq < 0 || current is null) continue;
            var key = line[..eq];
            var value = line[(eq + 1)..]; // preserve leading/trailing spaces in the value
            current.Entries.Add(new KeyValuePair<string, string>(key, value));
        }
        return doc;
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }
}

internal sealed class HlsKeyword
{
    public int Number { get; init; }
    public Dictionary<string, string> Fields { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

internal static class HlsReader
{
    public static readonly string[] KnownFields =
    [
        "Keyword", "Description", "Enable", "UseRegex", "CaseSens", "TermBackColor",
        "TextColorIndex", "BackColorIndex", "Bold", "Italic", "Underline", "Strikeout",
        "Colors", "Count", "Version"
    ];

    public static (IniDocument Doc, List<HlsKeyword> Keywords) Read(byte[] bytes)
    {
        var doc = Utf16IniParser.Parse(bytes);
        var keywords = new List<HlsKeyword>();
        foreach (var section in doc.Sections)
        {
            if (!TryKeywordNumber(section.Name, out var n)) continue;
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in section.Entries)
            {
                fields[entry.Key] = entry.Value;
            }
            keywords.Add(new HlsKeyword { Number = n, Fields = fields });
        }
        keywords.Sort((a, b) => a.Number.CompareTo(b.Number));
        return (doc, keywords);
    }

    public static bool TryKeywordNumber(string sectionName, out int number)
    {
        number = 0;
        const string prefix = "Keyword";
        if (!sectionName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var rest = sectionName[prefix.Length..];
        if (rest.StartsWith('_') || rest.StartsWith(' ')) rest = rest[1..];
        return int.TryParse(rest, out number);
    }
}

internal static class ScsReader
{
    public static readonly string[] ExpectedKeys =
    [
        "text", "text(bold)", "background",
        "black", "black(bold)", "red", "red(bold)", "green", "green(bold)",
        "yellow", "yellow(bold)", "blue", "blue(bold)", "magenta", "magenta(bold)",
        "cyan", "cyan(bold)", "white", "white(bold)"
    ];

    public static (IniDocument Doc, Dictionary<string, string> Colors) Read(byte[] bytes)
    {
        var doc = Utf16IniParser.Parse(bytes);
        var section = doc.Sections.FirstOrDefault(s =>
            string.Equals(s.Name, "Color Scheme", StringComparison.OrdinalIgnoreCase));
        var colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (section is not null)
        {
            foreach (var entry in section.Entries)
            {
                colors[entry.Key] = entry.Value;
            }
        }
        return (doc, colors);
    }
}
