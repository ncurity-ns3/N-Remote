using System.IO;
using System.Text.Json;

namespace Ncurity.Terminal.App;

internal sealed class QuickCommand
{
    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
}

internal static class QuickCommandStore
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NCURITY Terminal",
        "quick-commands.json");

    public static List<QuickCommand> Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return [];
            return JsonSerializer.Deserialize<List<QuickCommand>>(File.ReadAllText(StorePath)) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void Save(IReadOnlyList<QuickCommand> commands)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(commands, new JsonSerializerOptions { WriteIndented = true }));
    }
}
