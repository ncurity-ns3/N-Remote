namespace Ncurity.Terminal;

public static class ScpPath
{
    public static string QuoteRemote(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("SCP 경로가 비어 있습니다.");
        if (path.IndexOfAny(['\0', '\r', '\n']) >= 0)
            throw new InvalidOperationException("SCP 경로에 줄바꿈이나 빈 문자를 넣을 수 없습니다.");
        return "'" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }

    public static bool TryParseForward(string text, out string bindHost, out int bindPort, out string destHost, out int destPort)
    {
        bindHost = "127.0.0.1";
        bindPort = 0;
        destHost = "";
        destPort = 0;
        var parts = text.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3 &&
            int.TryParse(parts[0], out bindPort) &&
            int.TryParse(parts[2], out destPort) &&
            bindPort is >= 1 and <= 65535 &&
            destPort is >= 1 and <= 65535)
        {
            destHost = parts[1];
            return destHost.Length > 0;
        }

        if (parts.Length == 4 &&
            int.TryParse(parts[1], out bindPort) &&
            int.TryParse(parts[3], out destPort) &&
            bindPort is >= 1 and <= 65535 &&
            destPort is >= 1 and <= 65535)
        {
            bindHost = parts[0];
            destHost = parts[2];
            return bindHost.Length > 0 && destHost.Length > 0;
        }

        return false;
    }
}
