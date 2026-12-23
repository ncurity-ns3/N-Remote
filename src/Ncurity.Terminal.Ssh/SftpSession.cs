using Tmds.Ssh;

namespace Ncurity.Terminal.Ssh;

public sealed class SftpEntry
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public bool IsDirectory { get; init; }
    public long Length { get; init; }
}

public sealed class SftpSession : IAsyncDisposable
{
    private readonly SftpClient _client;

    public SftpSession(SftpClient client) => _client = client;

    public async Task<string> RealPathAsync(string path, CancellationToken cancellationToken = default) =>
        await _client.GetRealPathAsync(path, cancellationToken);

    public async Task<IReadOnlyList<SftpEntry>> ListAsync(string path, CancellationToken cancellationToken = default)
    {
        var list = new List<SftpEntry>();
        await foreach (var (entryPath, attrs) in _client.GetDirectoryEntriesAsync(path).WithCancellation(cancellationToken))
        {
            var name = entryPath.Contains('/') ? entryPath[(entryPath.LastIndexOf('/') + 1)..] : entryPath;
            if (name is "." or "..") continue;
            list.Add(new SftpEntry
            {
                Name = name,
                Path = Combine(path, name),
                IsDirectory = attrs.FileType == UnixFileType.Directory,
                Length = attrs.Length
            });
        }
        return list.OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task RenameAsync(string source, string destination, CancellationToken cancellationToken = default) =>
        await _client.RenameAsync(source, destination, cancellationToken);

    public async Task UploadAsync(string localPath, string remotePath, CancellationToken cancellationToken = default) =>
        await _client.UploadFileAsync(localPath, remotePath, cancellationToken);

    public async Task DownloadAsync(string remotePath, string localPath, CancellationToken cancellationToken = default) =>
        await _client.DownloadFileAsync(remotePath, localPath, true, null, cancellationToken);

    public async Task DeleteFileAsync(string path, CancellationToken cancellationToken = default) =>
        await _client.DeleteFileAsync(path, cancellationToken);

    public async Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _client.GetAttributesAsync(path, cancellationToken) is not null;
        }
        catch
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await ValueTask.CompletedTask;
    }

    public static string Combine(string directory, string name)
    {
        if (string.IsNullOrEmpty(directory) || directory == ".") return name;
        return directory.TrimEnd('/') + "/" + name;
    }

    public static string Parent(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path is "." or "/") return "/";
        var separator = path.Contains('\\') && !path.Contains('/') ? '\\' : '/';
        var trimmed = path.TrimEnd('/', '\\');
        if (trimmed.Length == 0) return separator.ToString();
        var idx = trimmed.LastIndexOf(separator);
        if (idx < 0) return path;
        if (idx == 0) return separator.ToString();
        if (separator == '\\' && idx == 2 && trimmed.Length >= 2 && trimmed[1] == ':')
            return trimmed[..2] + "\\";
        return trimmed[..idx];
    }

    public static string LeafName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return name;
        var trimmed = name.TrimEnd('/', '\\');
        var slash = Math.Max(trimmed.LastIndexOf('/'), trimmed.LastIndexOf('\\'));
        return slash >= 0 ? trimmed[(slash + 1)..] : trimmed;
    }

    public static IReadOnlyList<(string Label, string Path)> Segments(string path)
    {
        var result = new List<(string Label, string Path)>();
        if (string.IsNullOrWhiteSpace(path) || path == ".")
        {
            result.Add(("/", "/"));
            return result;
        }

        var normalized = path.Replace('\\', '/');
        if (!normalized.StartsWith('/')) normalized = "/" + normalized.TrimStart('/');
        result.Add(("/", "/"));
        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = "";
        foreach (var part in parts)
        {
            current += "/" + part;
            result.Add((part, current));
        }
        return result;
    }
}
