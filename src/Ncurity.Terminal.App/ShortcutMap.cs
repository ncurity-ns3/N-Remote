using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace Ncurity.Terminal.App;

internal static class ShortcutMap
{
    public static readonly (string Id, string Title, string DefaultChord)[] Actions =
    [
        ("toggle-session-pane", "세션 창 접기 또는 펼치기", "Ctrl+OemOpenBrackets"),
        ("new-tab", "새 탭", "Ctrl+N"),
        ("split-vertical", "세로 분할", "Ctrl+Shift+N"),
        ("split-horizontal", "가로 분할", "Alt+Shift+N"),
        ("send-to-all", "모든 세션으로 보내기", "Ctrl+K")
    ];

    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NCURITY Terminal",
        "shortcuts.json");

    public static string ChordFor(string actionId)
    {
        var saved = Load();
        if (saved.TryGetValue(actionId, out var chord) && !string.IsNullOrWhiteSpace(chord))
            return chord;
        return Actions.First(a => a.Id == actionId).DefaultChord;
    }

    public static string? ActionFor(KeyEventArgs e)
    {
        var chord = Format(e);
        if (chord is null) return null;
        foreach (var action in Actions)
        {
            if (string.Equals(Normalize(ChordFor(action.Id)), chord, StringComparison.OrdinalIgnoreCase))
                return action.Id;
        }
        return null;
    }

    public static void Save(string actionId, string chord)
    {
        var saved = Load();
        saved[actionId] = Normalize(chord);
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(saved));
    }

    public static void Reset()
    {
        if (File.Exists(StorePath)) File.Delete(StorePath);
    }

    public static string Display(string chord) =>
        Normalize(chord)
            .Replace("OemOpenBrackets", "[", StringComparison.Ordinal)
            .Replace("OemCloseBrackets", "]", StringComparison.Ordinal);

    public static string Normalize(string chord)
    {
        var parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return chord;
        var key = parts[^1];
        var mods = new HashSet<string>(parts[..^1], StringComparer.OrdinalIgnoreCase);
        var ordered = new List<string>();
        if (mods.Contains("Ctrl")) ordered.Add("Ctrl");
        if (mods.Contains("Alt")) ordered.Add("Alt");
        if (mods.Contains("Shift")) ordered.Add("Shift");
        ordered.Add(key);
        return string.Join("+", ordered);
    }

    public static string? Format(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.System)
            return null;
        var parts = new List<string>();
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
            || Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);
        var alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)
            || e.Key == Key.System
            || Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)
            || Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return new Dictionary<string, string>(StringComparer.Ordinal);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(StorePath))
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}
