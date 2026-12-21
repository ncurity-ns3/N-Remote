using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace Phase0;

internal static class LocalLab
{
    public const string Host = "127.0.0.1";
    public const int Port = 2222;
    public const string User = "ncuritytest";

    public static string Password =>
        Environment.GetEnvironmentVariable("NCURITY_PHASE0_PASSWORD")
        ?? throw new InvalidOperationException("NCURITY_PHASE0_PASSWORD is not set.");

    public static string KeyPath =>
        Environment.GetEnvironmentVariable("NCURITY_PHASE0_KEY")
        ?? "/tmp/ncurity-phase0/client/id_ed25519";

    public static string WorkDir =>
        Environment.GetEnvironmentVariable("NCURITY_PHASE0_WORK")
        ?? "/tmp/ncurity-phase0/work";

    public static void EnsureLocalOnly()
    {
        if (Host != "127.0.0.1" && Host != "localhost")
        {
            throw new InvalidOperationException("Phase 0 spikes may only talk to a local test server.");
        }
    }

    public static int CountEstablishedToTestPort()
    {
        // Count client sockets whose remote endpoint is the local test sshd.
        // .NET on Linux often connects to 127.0.0.1 through IPv4-mapped IPv6,
        // which appears in /proc/net/tcp6 rather than /proc/net/tcp.
        var count = 0;
        count += CountProc("/proc/net/tcp", ipv6: false);
        count += CountProc("/proc/net/tcp6", ipv6: true);
        return count;
    }

    public static string DescribeEstablishedToTestPort()
    {
        var rows = new List<string>();
        CollectProc("/proc/net/tcp", false, rows);
        CollectProc("/proc/net/tcp6", true, rows);
        return rows.Count == 0 ? "(none)" : string.Join("; ", rows);
    }

    private static int CountProc(string path, bool ipv6)
    {
        var rows = new List<string>();
        CollectProc(path, ipv6, rows);
        return rows.Count;
    }

    private static void CollectProc(string path, bool ipv6, List<string> rows)
    {
        if (!File.Exists(path)) return;
        foreach (var line in File.ReadAllLines(path).Skip(1))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4) continue;
            var remote = parts[2];
            var state = parts[3];
            if (state != "01") continue;
            if (IsLoopbackPort2222(remote, ipv6))
            {
                rows.Add(parts[1] + "->" + remote);
            }
        }
    }

    private static bool IsLoopbackPort2222(string endpoint, bool ipv6)
    {
        var split = endpoint.Split(':');
        if (split.Length != 2) return false;
        if (!split[1].Equals("08AE", StringComparison.OrdinalIgnoreCase)) return false;
        var addr = split[0];
        if (!ipv6) return addr.Equals("0100007F", StringComparison.OrdinalIgnoreCase);
        return addr.Equals("00000000000000000000000001000000", StringComparison.OrdinalIgnoreCase) ||
               addr.Equals("0000000000000000FFFF00000100007F", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<string> ReadAvailableAsync(Stream stream, TimeSpan timeout, Encoding? encoding = null)
    {
        encoding ??= Encoding.UTF8;
        using var cts = new CancellationTokenSource(timeout);
        var buffer = new byte[8192];
        var ms = new MemoryStream();
        try
        {
            while (true)
            {
                var readTask = stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cts.Token).AsTask();
                var n = await readTask.ConfigureAwait(false);
                if (n <= 0) break;
                ms.Write(buffer, 0, n);
                if (!stream.CanTimeout && ms.Length > 0 && !HasMoreSoon(stream))
                {
                    // Give the server a brief moment to flush remaining prompt bytes.
                    await Task.Delay(80, cts.Token).ConfigureAwait(false);
                    if (!HasMoreSoon(stream)) break;
                }
                if (ms.Length > 0 && DataAvailable(stream) == false)
                {
                    await Task.Delay(80, CancellationToken.None).ConfigureAwait(false);
                    if (!HasMoreSoon(stream)) break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // timeout is acceptable for interactive shells
        }
        return encoding.GetString(ms.ToArray());
    }

    private static bool HasMoreSoon(Stream stream)
    {
        try { return DataAvailable(stream); }
        catch { return false; }
    }

    private static bool DataAvailable(Stream stream)
    {
        if (stream is NetworkStream ns) return ns.DataAvailable;
        return stream.CanSeek && stream.Position < stream.Length;
    }

    public static void WriteLine(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

internal sealed class CheckLog
{
    private readonly List<string> _lines = [];
    public int Failed { get; private set; }
    public int Passed { get; private set; }

    public void Pass(string name, string detail)
    {
        Passed++;
        var line = $"PASS  {name}: {detail}";
        _lines.Add(line);
        Console.WriteLine(line);
    }

    public void Fail(string name, string detail)
    {
        Failed++;
        var line = $"FAIL  {name}: {detail}";
        _lines.Add(line);
        Console.WriteLine(line);
    }

    public void Info(string text)
    {
        var line = $"INFO  {text}";
        _lines.Add(line);
        Console.WriteLine(line);
    }

    public void Expect(string name, bool condition, string detail)
    {
        if (condition) Pass(name, detail);
        else Fail(name, detail);
    }

    public string Dump() => string.Join(Environment.NewLine, _lines) + Environment.NewLine;

    public int ExitCode => Failed == 0 ? 0 : 1;
}
