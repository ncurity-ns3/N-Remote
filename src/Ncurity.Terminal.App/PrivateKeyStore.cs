using System.IO;

namespace Ncurity.Terminal.App;

internal static class PrivateKeyStore
{
    public static string Import(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            throw new FileNotFoundException("개인키 파일을 찾지 못했습니다.", sourcePath);

        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NCURITY Terminal",
            "keys");
        Directory.CreateDirectory(directory);
        var name = Path.GetFileName(sourcePath);
        if (string.IsNullOrWhiteSpace(name)) name = "id_key";
        var destination = Path.Combine(directory, name);
        if (File.Exists(destination) &&
            !string.Equals(Path.GetFullPath(destination), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase))
        {
            destination = Path.Combine(directory, Path.GetFileNameWithoutExtension(name) + "-" + Guid.NewGuid().ToString("N")[..8] + Path.GetExtension(name));
        }
        if (!string.Equals(Path.GetFullPath(destination), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase))
            File.Copy(sourcePath, destination, overwrite: false);
        return destination;
    }
}
