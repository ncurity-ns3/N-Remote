using System.IO;
using Ncurity.Terminal;
using Ncurity.Terminal.Storage;

namespace Ncurity.Terminal.App;

internal static class HighlightProfileLoader
{
    public static void EnsureOriginals(SqliteTerminalStore store)
    {
        ImportIfPresent(store, AppPaths.EjesHighlightPath, "ejes-original", "Ejes Original");
        ImportIfPresent(store, AppPaths.SampleHighlightPath, "sample-original", "Sample Original");
        if (!store.ListHighlightProfiles().Any(p => p.Id == "highlight-off"))
            store.SaveHighlightProfile(HighlightProfiles.Off());
        if (!store.ListHighlightProfiles().Any(p => p.Id == HighlightProfiles.UserProfileId))
            store.SaveHighlightProfile(HighlightProfiles.UserCustom());
    }

    public static string ActiveProfilePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NCURITY Terminal",
            "highlight-profile.txt");

    public static string LoadActiveId()
    {
        try
        {
            if (File.Exists(ActiveProfilePath))
            {
                var id = File.ReadAllText(ActiveProfilePath).Trim();
                if (!string.IsNullOrWhiteSpace(id)) return id;
            }
        }
        catch
        {
        }
        return "ejes-original";
    }

    public static void SaveActiveId(string id)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ActiveProfilePath)!);
            File.WriteAllText(ActiveProfilePath, id);
        }
        catch
        {
        }
    }

    private static void ImportIfPresent(SqliteTerminalStore store, string? path, string id, string name)
    {
        if (path is null) return;
        var before = File.ReadAllBytes(path);
        var profile = HlsImporter.ImportOriginal(path, id, name);
        var after = File.ReadAllBytes(path);
        if (!before.AsSpan().SequenceEqual(after))
            throw new InvalidOperationException("Import modified the original HLS file.");
        store.SaveHighlightProfile(profile);
    }
}
