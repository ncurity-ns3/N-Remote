using System.Text;
using System.Text.RegularExpressions;

namespace Phase0.Highlight;

internal sealed record HighlightRule(
    string Keyword,
    bool UseRegex,
    bool CaseSensitive,
    bool Enabled = true);

internal sealed record HighlightSpan(int Start, int Length, string Keyword);

internal sealed class HighlightEngine
{
    private readonly IReadOnlyList<HighlightRule> _rules;
    private readonly TimeSpan _regexTimeout;
    public int FullScrollbackScans { get; private set; }
    public int IncrementalScans { get; private set; }
    public int RegexTimeouts { get; private set; }

    public HighlightEngine(IReadOnlyList<HighlightRule> rules, TimeSpan? regexTimeout = null)
    {
        _rules = rules.Where(r => r.Enabled).ToList();
        _regexTimeout = regexTimeout ?? TimeSpan.FromMilliseconds(50);
    }

    /// <summary>
    /// Highlight visible text only. The original buffer is never mutated.
    /// </summary>
    public IReadOnlyList<HighlightSpan> HighlightVisible(string original, bool incremental)
    {
        if (incremental) IncrementalScans++;
        else FullScrollbackScans++;

        var visible = StripAnsiKeepMap(original, out var map);
        var taken = new bool[visible.Length];
        var spans = new List<HighlightSpan>();

        foreach (var rule in _rules.OrderByDescending(r => r.Keyword.Length))
        {
            if (rule.UseRegex)
            {
                ApplyRegex(rule, visible, taken, map, spans);
            }
            else
            {
                ApplyLiteral(rule, visible, taken, map, spans);
            }
        }

        spans.Sort((a, b) => a.Start.CompareTo(b.Start));
        return spans;
    }

    private void ApplyLiteral(HighlightRule rule, string visible, bool[] taken, int[] map, List<HighlightSpan> spans)
    {
        var comparison = rule.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var start = 0;
        while (start <= visible.Length - rule.Keyword.Length)
        {
            var idx = visible.IndexOf(rule.Keyword, start, comparison);
            if (idx < 0) break;
            var len = rule.Keyword.Length;
            if (!Overlaps(taken, idx, len) && HasSafeBoundaries(visible, idx, len, rule.Keyword))
            {
                Mark(taken, idx, len);
                spans.Add(new HighlightSpan(map[idx], map[idx + len - 1] - map[idx] + 1, rule.Keyword));
            }
            start = idx + 1;
        }
    }

    private void ApplyRegex(HighlightRule rule, string visible, bool[] taken, int[] map, List<HighlightSpan> spans)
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
            // Keep the original pattern; do not auto-fix. Skip highlighting for invalid regex.
            return;
        }

        try
        {
            foreach (Match match in regex.Matches(visible))
            {
                if (!match.Success || match.Length == 0) continue;
                if (Overlaps(taken, match.Index, match.Length)) continue;
                Mark(taken, match.Index, match.Length);
                var origStart = map[match.Index];
                var origEnd = map[match.Index + match.Length - 1];
                spans.Add(new HighlightSpan(origStart, origEnd - origStart + 1, rule.Keyword));
            }
        }
        catch (RegexMatchTimeoutException)
        {
            RegexTimeouts++;
        }
    }

    internal static bool HasSafeBoundaries(string text, int index, int length, string keyword)
    {
        if (keyword.Length == 0) return false;
        if (char.IsLetterOrDigit(keyword[0]) && index > 0 && char.IsLetterOrDigit(text[index - 1]))
        {
            return false;
        }
        var end = index + length;
        if (char.IsLetterOrDigit(keyword[^1]) && end < text.Length && char.IsLetterOrDigit(text[end]))
        {
            return false;
        }
        return true;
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

    /// <summary>
    /// Remove ANSI CSI/OSC sequences for matching, and map visible indexes back to original indexes.
    /// Original data is not modified.
    /// </summary>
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
                    {
                        i++;
                    }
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
}

/// <summary>
/// Minimal screen model for wrap, CR overwrite, and cursor movement.
/// Raw receive log is stored separately and never rewritten by highlighting.
/// </summary>
internal sealed class MiniTerminal
{
    private readonly int _cols;
    private readonly List<char[]> _rows = [new char[0]];
    private int _row;
    private int _col;
    public StringBuilder RawLog { get; } = new();

    public MiniTerminal(int cols) => _cols = cols;

    public void Feed(string chunk)
    {
        RawLog.Append(chunk);
        for (var i = 0; i < chunk.Length; i++)
        {
            var c = chunk[i];
            if (c == '\x1b' && i + 1 < chunk.Length && chunk[i + 1] == '[')
            {
                i += 2;
                var start = i;
                while (i < chunk.Length && (chunk[i] < '@' || chunk[i] > '~')) i++;
                if (i >= chunk.Length) break;
                ApplyCsi(chunk[start..i], chunk[i]);
                continue;
            }
            if (c == '\r') { _col = 0; continue; }
            if (c == '\n') { NewLine(); continue; }
            Put(c);
        }
    }

    public string VisibleText()
    {
        var sb = new StringBuilder();
        for (var r = 0; r < _rows.Count; r++)
        {
            if (r > 0) sb.Append('\n');
            sb.Append(_rows[r]);
        }
        return sb.ToString();
    }

    private void Put(char c)
    {
        EnsureRow();
        if (_col >= _cols)
        {
            NewLine();
        }
        var row = _rows[_row];
        if (_col >= row.Length)
        {
            var grown = new char[_col + 1];
            Array.Copy(row, grown, row.Length);
            for (var i = row.Length; i < grown.Length; i++) grown[i] = ' ';
            _rows[_row] = grown;
            row = grown;
        }
        row[_col] = c;
        _col++;
    }

    private void NewLine()
    {
        _row++;
        _col = 0;
        EnsureRow();
    }

    private void EnsureRow()
    {
        while (_rows.Count <= _row) _rows.Add([]);
    }

    private void ApplyCsi(string body, char cmd)
    {
        var parts = body.Split(';', StringSplitOptions.None);
        int Num(int i, int fallback) => i < parts.Length && int.TryParse(parts[i], out var n) && n > 0 ? n : fallback;
        switch (cmd)
        {
            case 'H':
            case 'f':
                _row = Math.Max(0, Num(0, 1) - 1);
                _col = Math.Max(0, Num(1, 1) - 1);
                EnsureRow();
                break;
            case 'K':
                EnsureRow();
                var row = _rows[_row];
                if (_col < row.Length)
                {
                    var kept = new char[_col];
                    Array.Copy(row, kept, _col);
                    _rows[_row] = kept;
                }
                break;
            case 'G':
                _col = Math.Max(0, Num(0, 1) - 1);
                break;
        }
    }
}
