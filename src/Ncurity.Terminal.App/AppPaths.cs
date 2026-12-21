using System.IO;

namespace Ncurity.Terminal.App;

internal static class AppPaths
{
    public static string DatabasePath
    {
        get
        {
            var overridePath = Environment.GetEnvironmentVariable("NCURITY_TERMINAL_DB");
            if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath;
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NCURITY Terminal",
                "terminal.db");
        }
    }

    public static string TerminalAssetDirectory =>
        Path.Combine(AppContext.BaseDirectory, "Terminal");

    public static string EvidenceDirectory
    {
        get
        {
            var overridePath = Environment.GetEnvironmentVariable("NCURITY_WPF_EVIDENCE");
            if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath;
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NCURITY Terminal",
                "evidence");
        }
    }

    public static string? EjesHighlightPath => FindHighlightFile("Ejes.hls");

    public static string? SampleHighlightPath => FindHighlightFile("New Highlight Set (Sample).hls");

    private static string? FindHighlightFile(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "references", "xshell", fileName),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "N-Remote", "references", "xshell", fileName)
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public static string? LabPrivateKeyPath
    {
        get
        {
            var fromEnv = Environment.GetEnvironmentVariable("NCURITY_PHASE0_KEY");
            if (!string.IsNullOrWhiteSpace(fromEnv) && File.Exists(fromEnv)) return fromEnv;
            var lab = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "ncurity-windows-lab",
                "client_ed25519");
            return File.Exists(lab) ? lab : null;
        }
    }
}
