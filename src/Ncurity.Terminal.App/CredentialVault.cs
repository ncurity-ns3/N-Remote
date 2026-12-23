using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Ncurity.Terminal.App;

internal static class CredentialVault
{
    public static void Save(string sessionId, string secret)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrEmpty(secret)) return;
        var path = PathFor(sessionId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy(sessionId), DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path, protectedBytes);
    }

    public static string? TryRead(string sessionId)
    {
        try
        {
            var path = PathFor(sessionId);
            if (!File.Exists(path)) return null;
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy(sessionId), DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return null;
        }
    }

    public static void Delete(string sessionId)
    {
        var path = PathFor(sessionId);
        if (File.Exists(path)) File.Delete(path);
    }

    private static string PathFor(string sessionId) =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NCURITY Terminal",
            "credentials",
            sessionId + ".bin");

    private static byte[] Entropy(string sessionId) => Encoding.UTF8.GetBytes("NCURITY Terminal:" + sessionId);
}
