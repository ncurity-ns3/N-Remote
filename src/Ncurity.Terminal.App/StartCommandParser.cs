namespace Ncurity.Terminal.App;

internal sealed class StartCommand
{
    public required string Verb { get; init; }
    public required string Username { get; init; }
    public required string Host { get; init; }
    public int Port { get; init; } = 22;
}

internal static class StartCommandParser
{
    public static bool TryParse(string text, out StartCommand? command, out string error)
    {
        command = null;
        error = "";
        var parts = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            error = "ssh 또는 sftp 명령을 입력하십시오.";
            return false;
        }

        var verb = parts[0].ToLowerInvariant();
        if (verb is not ("ssh" or "sftp"))
        {
            error = "시작 화면에서는 ssh 또는 sftp 명령만 실행합니다.";
            return false;
        }

        string? userHost = null;
        var port = 22;
        for (var i = 1; i < parts.Length; i++)
        {
            if (parts[i] is "-p" or "-P")
            {
                if (i + 1 >= parts.Length || !int.TryParse(parts[i + 1], out port) || port is < 1 or > 65535)
                {
                    error = "포트는 1부터 65535 사이의 숫자여야 합니다.";
                    return false;
                }
                i++;
                continue;
            }

            if (parts[i].StartsWith('-'))
            {
                error = "지원하지 않는 옵션입니다: " + parts[i];
                return false;
            }

            if (userHost is not null)
            {
                error = "호스트는 하나만 입력하십시오.";
                return false;
            }
            userHost = parts[i];
        }

        if (string.IsNullOrWhiteSpace(userHost))
        {
            error = "user@host 형식으로 입력하십시오.";
            return false;
        }

        string username;
        string host;
        var at = userHost.LastIndexOf('@');
        if (at <= 0 || at == userHost.Length - 1)
        {
            error = "user@host 형식으로 입력하십시오.";
            return false;
        }
        username = userHost[..at];
        host = userHost[(at + 1)..];
        if (host.Contains(':') && int.TryParse(host[(host.LastIndexOf(':') + 1)..], out var hostPort) && hostPort is >= 1 and <= 65535)
        {
            port = hostPort;
            host = host[..host.LastIndexOf(':')];
        }

        command = new StartCommand
        {
            Verb = verb,
            Username = username,
            Host = host,
            Port = port
        };
        return true;
    }
}
