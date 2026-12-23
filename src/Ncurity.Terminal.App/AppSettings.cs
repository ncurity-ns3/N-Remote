using System.IO;
using System.Text.Json;

namespace Ncurity.Terminal.App;

internal sealed class AppSettings
{
    public bool PrivacyMode { get; set; }
    public string Language { get; set; } = "ko";
    public bool AllowOscClipboard { get; set; }
    public string ChromeTheme { get; set; } = "";
    public string SessionTheme { get; set; } = "";
    public CustomSessionTheme CustomSession { get; set; } = new();

    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NCURITY Terminal",
        "settings.json");

    public static AppSettings Current { get; set; } = Load();

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return new AppSettings();
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(StorePath)) ?? new AppSettings();
            loaded.CustomSession ??= new CustomSessionTheme();
            if (string.IsNullOrWhiteSpace(loaded.CustomSession.BoldForeground))
                loaded.CustomSession.BoldForeground = loaded.CustomSession.Foreground;
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Current = settings;
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }
}
