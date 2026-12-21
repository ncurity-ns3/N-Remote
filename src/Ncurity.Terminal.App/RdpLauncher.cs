using System.Diagnostics;
using System.IO;

namespace Ncurity.Terminal.App;

internal static class RdpLauncher
{
    public static string MstscPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "mstsc.exe");

    public static bool IsAvailable() => File.Exists(MstscPath);

    public static string BuildArguments(string host, int port)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new InvalidOperationException("RDP 호스트가 비어 있습니다.");
        if (host.IndexOfAny([' ', '"', '/', '\\']) >= 0)
            throw new InvalidOperationException("RDP 호스트에 허용되지 않는 문자가 있습니다.");
        if (port is < 1 or > 65535)
            throw new InvalidOperationException("RDP 포트가 올바르지 않습니다.");
        var target = port == 3389 ? host.Trim() : host.Trim() + ":" + port;
        return "/v:" + target;
    }

    public static bool ArgumentsContainSecret(string arguments) =>
        arguments.Contains("password", StringComparison.OrdinalIgnoreCase) ||
        arguments.Contains("/p:", StringComparison.OrdinalIgnoreCase);

    public static Process Start(string host, int port)
    {
        if (!IsAvailable())
            throw new InvalidOperationException("mstsc.exe를 찾지 못했습니다.");
        var arguments = BuildArguments(host, port);
        if (ArgumentsContainSecret(arguments))
            throw new InvalidOperationException("RDP 실행 인자에 자격 증명을 넣지 않습니다.");
        var start = new ProcessStartInfo
        {
            FileName = MstscPath,
            Arguments = arguments,
            UseShellExecute = false
        };
        return Process.Start(start) ?? throw new InvalidOperationException("mstsc.exe를 시작하지 못했습니다.");
    }
}
