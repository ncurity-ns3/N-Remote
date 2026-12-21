using System.Security.Cryptography;
using System.Text;

namespace Ncurity.Terminal;

/// <summary>
/// Reads Xshell HLS bytes and keeps keyword text, spaces, and regex exactly as stored.
/// </summary>
public static class HlsImporter
{
    public static HighlightProfile ImportOriginal(string path, string profileId, string profileName)
    {
        var bytes = File.ReadAllBytes(path);
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var doc = Utf16Ini.Parse(bytes);
        var rules = new List<HighlightRule>();
        foreach (var section in doc.Sections)
        {
            if (!TryKeywordNumber(section.Name, out var number)) continue;
            rules.Add(new HighlightRule
            {
                Number = number,
                Keyword = Required(section, "Keyword"),
                Description = section.Get("Description") ?? "",
                Enable = section.Get("Enable") ?? "",
                UseRegex = section.Get("UseRegex") ?? "",
                CaseSens = section.Get("CaseSens") ?? "",
                TermBackColor = section.Get("TermBackColor") ?? "",
                TextColorIndex = section.Get("TextColorIndex") ?? "",
                BackColorIndex = section.Get("BackColorIndex") ?? "",
                Bold = section.Get("Bold") ?? "",
                Italic = section.Get("Italic") ?? "",
                Underline = section.Get("Underline") ?? "",
                Strikeout = section.Get("Strikeout") ?? ""
            });
        }

        rules.Sort((a, b) => a.Number.CompareTo(b.Number));
        var info = doc.Sections.FirstOrDefault(s => s.Name.Equals("info", StringComparison.OrdinalIgnoreCase));
        var colors = doc.Sections.FirstOrDefault(s => s.Name.Equals("Colors", StringComparison.OrdinalIgnoreCase));
        return new HighlightProfile
        {
            Id = profileId,
            Name = profileName,
            Kind = HighlightProfileKind.Original,
            SourceFileName = Path.GetFileName(path),
            SourceSha256 = sha,
            Version = info?.Get("Version") ?? "",
            Count = info?.Get("Count") ?? "",
            Colors = colors?.Get("Colors") ?? "",
            Rules = rules
        };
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

    private static string Required(IniSection section, string key)
    {
        var value = section.Get(key);
        if (value is null) throw new InvalidDataException($"Section {section.Name} is missing {key}.");
        return value;
    }
}

internal sealed class IniDocument
{
    public bool HadUtf16LeBom { get; init; }
    public List<IniSection> Sections { get; } = [];
}

internal sealed class IniSection
{
    public required string Name { get; init; }
    public List<KeyValuePair<string, string>> Entries { get; } = [];

    public string? Get(string key)
    {
        foreach (var entry in Entries)
        {
            if (string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) return entry.Value;
        }
        return null;
    }
}

internal static class Utf16Ini
{
    public static IniDocument Parse(byte[] bytes)
    {
        var hadBom = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE;
        if (!hadBom) throw new InvalidDataException("HLS file is not UTF-16 LE with BOM.");
        var encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
        var text = encoding.GetString(bytes, 2, bytes.Length - 2);
        var doc = new IniDocument { HadUtf16LeBom = true };
        IniSection? current = null;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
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
            current.Entries.Add(new KeyValuePair<string, string>(line[..eq], line[(eq + 1)..]));
        }

        return doc;
    }
}
