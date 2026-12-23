using System.Text;
using Tmds.Ssh;

namespace Ncurity.Terminal.Ssh;

public static class ScpTransfer
{
    public static async Task UploadAsync(SshShellConnection connection, string localPath, string remotePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(localPath))
            throw new InvalidOperationException("보낼 로컬 파일이 없습니다.");
        var quoted = ScpPath.QuoteRemote(remotePath);
        using var process = await connection.ExecuteAsync("scp -t " + quoted, cancellationToken).ConfigureAwait(false);
        await ExpectOkAsync(process, cancellationToken).ConfigureAwait(false);
        var info = new FileInfo(localPath);
        var header = "C0644 " + info.Length + " " + info.Name + "\n";
        await process.WriteAsync(Encoding.UTF8.GetBytes(header), cancellationToken).ConfigureAwait(false);
        await ExpectOkAsync(process, cancellationToken).ConfigureAwait(false);
        await using (var input = File.OpenRead(localPath))
        {
            var buffer = new byte[8192];
            int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                await process.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        await process.WriteAsync(new byte[] { 0 }, cancellationToken).ConfigureAwait(false);
        await ExpectOkAsync(process, cancellationToken).ConfigureAwait(false);
    }

    public static async Task DownloadAsync(SshShellConnection connection, string remotePath, string localPath, CancellationToken cancellationToken = default)
    {
        var quoted = ScpPath.QuoteRemote(remotePath);
        using var process = await connection.ExecuteAsync("scp -f " + quoted, cancellationToken).ConfigureAwait(false);
        await process.WriteAsync(new byte[] { 0 }, cancellationToken).ConfigureAwait(false);
        var header = await ReadLineAsync(process, cancellationToken).ConfigureAwait(false);
        if (header.Length == 0 || header[0] != 'C')
            throw new InvalidOperationException("원격 SCP가 파일을 보내지 않았습니다.");
        var parts = header.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || !long.TryParse(parts[1], out var length) || length < 0)
            throw new InvalidOperationException("원격 SCP 헤더를 읽지 못했습니다.");
        await process.WriteAsync(new byte[] { 0 }, cancellationToken).ConfigureAwait(false);
        var directory = Path.GetDirectoryName(Path.GetFullPath(localPath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        await using (var output = File.Create(localPath))
        {
            var remaining = length;
            var buffer = new byte[8192];
            while (remaining > 0)
            {
                var want = (int)Math.Min(buffer.Length, remaining);
                var read = await ReadAsync(process, buffer.AsMemory(0, want), cancellationToken).ConfigureAwait(false);
                if (read == 0) throw new InvalidOperationException("SCP 수신이 중간에 끝났습니다.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                remaining -= read;
            }
        }
        await process.WriteAsync(new byte[] { 0 }, cancellationToken).ConfigureAwait(false);
        var trailer = await ReadByteAsync(process, cancellationToken).ConfigureAwait(false);
        if (trailer != 0)
            throw new InvalidOperationException("원격 SCP가 전송을 끝내지 않았습니다.");
    }

    private static async Task ExpectOkAsync(RemoteProcess process, CancellationToken cancellationToken)
    {
        var code = await ReadByteAsync(process, cancellationToken).ConfigureAwait(false);
        if (code == 0) return;
        var message = code is 1 or 2 ? await ReadLineAsync(process, cancellationToken).ConfigureAwait(false) : "SCP 오류";
        throw new InvalidOperationException(string.IsNullOrWhiteSpace(message) ? "SCP 전송이 실패했습니다." : message.Trim());
    }

    private static async Task<int> ReadByteAsync(RemoteProcess process, CancellationToken cancellationToken)
    {
        var buffer = new byte[1];
        var read = await ReadAsync(process, buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0) throw new InvalidOperationException("SCP 연결이 닫혔습니다.");
        return buffer[0];
    }

    private static async Task<int> ReadAsync(RemoteProcess process, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var (_, read) = await process.ReadAsync(buffer, null, cancellationToken).ConfigureAwait(false);
        return read;
    }

    private static async Task<string> ReadLineAsync(RemoteProcess process, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        while (true)
        {
            var value = await ReadByteAsync(process, cancellationToken).ConfigureAwait(false);
            if (value == '\n') return sb.ToString();
            if (value != '\r') sb.Append((char)value);
            if (sb.Length > 4096) throw new InvalidOperationException("SCP 응답이 너무 깁니다.");
        }
    }
}
