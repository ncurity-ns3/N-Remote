namespace Ncurity.Terminal.App;

internal sealed class StartCommand
{
    public required string Verb { get; init; }
    public string Username { get; init; } = "";
    public required string Host { get; init; }
    public int Port { get; init; } = 22;
    public int BaudRate { get; init; } = 115200;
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
            error = "ssh, sftp, serial, rdp 명령을 입력하십시오.";
            return false;
        }

        var verb = parts[0].ToLowerInvariant();
        return verb switch
        {
            "ssh" or "sftp" => TryParseSsh(verb, parts, out command, out error),
            "serial" => TryParseSerial(parts, out command, out error),
            "rdp" => TryParseRdp(parts, out command, out error),
            _ => Fail("시작 화면에서는 ssh, sftp, serial, rdp 명령만 실행합니다.", out command, out error)
        };
    }

    private static bool TryParseSsh(string verb, string[] parts, out StartCommand? command, out string error)
    {
        command = null;
        error = "";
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

        var at = userHost.LastIndexOf('@');
        if (at <= 0 || at == userHost.Length - 1)
        {
            error = "user@host 형식으로 입력하십시오.";
            return false;
        }
        var username = userHost[..at];
        var host = userHost[(at + 1)..];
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

    private static bool TryParseSerial(string[] parts, out StartCommand? command, out string error)
    {
        command = null;
        error = "";
        if (parts.Length < 2)
        {
            error = "serial COM3 또는 serial COM3 115200 형식으로 입력하십시오.";
            return false;
        }

        var portName = parts[1].ToUpperInvariant();
        if (!portName.StartsWith("COM", StringComparison.Ordinal) || portName.Length < 4 || !portName[3..].All(char.IsDigit))
        {
            error = "COM 포트 이름을 입력하십시오. 예: serial COM3";
            return false;
        }

        var baud = 115200;
        if (parts.Length >= 3)
        {
            if (!int.TryParse(parts[2], out baud) || !SerialPortCatalog.SupportedBaudRates.Contains(baud))
            {
                error = "속도는 9600, 19200, 115200만 사용합니다.";
                return false;
            }
        }
        if (parts.Length > 3)
        {
            error = "serial 명령에는 COM 포트와 속도만 입력하십시오.";
            return false;
        }

        command = new StartCommand
        {
            Verb = "serial",
            Host = portName,
            Port = baud,
            BaudRate = baud
        };
        return true;
    }

    private static bool TryParseRdp(string[] parts, out StartCommand? command, out string error)
    {
        command = null;
        error = "";
        string? host = null;
        var port = 3389;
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

            if (host is not null)
            {
                error = "호스트는 하나만 입력하십시오.";
                return false;
            }
            host = parts[i];
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            error = "rdp host 또는 rdp host:3389 형식으로 입력하십시오.";
            return false;
        }

        if (host.Contains(':') && int.TryParse(host[(host.LastIndexOf(':') + 1)..], out var hostPort) && hostPort is >= 1 and <= 65535)
        {
            port = hostPort;
            host = host[..host.LastIndexOf(':')];
        }

        command = new StartCommand
        {
            Verb = "rdp",
            Host = host,
            Port = port
        };
        return true;
    }

    private static bool Fail(string message, out StartCommand? command, out string error)
    {
        command = null;
        error = message;
        return false;
    }
}
