using System.IO;
using System.Text;
using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

internal static class SessionLog
{
    public static string DirectoryPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NCURITY Terminal",
            "logs");

    public static string Start(SessionProfile session)
    {
        Directory.CreateDirectory(DirectoryPath);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var name = Sanitize(session.Name) + "-" + Sanitize(session.Host) + "-" + stamp + ".log";
        var path = Path.Combine(DirectoryPath, name);
        var header = "세션 " + session.Name + Environment.NewLine
            + "대상 " + session.Username + "@" + session.Host + ":" + session.Port + Environment.NewLine
            + "시작 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine
            + Environment.NewLine;
        File.WriteAllText(path, header, Encoding.UTF8);
        return path;
    }

    public static void Append(string? path, string text)
    {
        if (string.IsNullOrWhiteSpace(path) || text.Length == 0) return;
        try
        {
            File.AppendAllText(path, text, Encoding.UTF8);
        }
        catch
        {
        }
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray();
        var name = new string(chars).Trim();
        return name.Length == 0 ? "session" : name;
    }
}
