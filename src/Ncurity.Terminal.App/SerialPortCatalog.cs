using System.IO.Ports;
using System.Management;

namespace Ncurity.Terminal.App;

internal sealed class SerialPortInfo
{
    public required string PortName { get; init; }
    public required string DisplayName { get; init; }
}

internal static class SerialPortCatalog
{
    public const int DefaultBaudRate = 19200;
    public static readonly int[] SupportedBaudRates = [9600, 19200, 115200];

    public static IReadOnlyList<SerialPortInfo> List()
    {
        string[] names;
        try
        {
            names = SerialPort.GetPortNames()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            names = [];
        }
        var captions = ReadCaptions();
        return names.Select(name =>
        {
            captions.TryGetValue(name, out var caption);
            var display = string.IsNullOrWhiteSpace(caption) ? name : caption;
            return new SerialPortInfo { PortName = name, DisplayName = display };
        }).ToList();
    }

    private static Dictionary<string, string> ReadCaptions()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");
            foreach (var item in searcher.Get())
            {
                var name = item["Name"]?.ToString();
                if (string.IsNullOrWhiteSpace(name)) continue;
                var start = name.LastIndexOf("(COM", StringComparison.OrdinalIgnoreCase);
                var end = name.LastIndexOf(')');
                if (start < 0 || end <= start) continue;
                var port = name.Substring(start + 1, end - start - 1);
                map[port] = name;
            }
        }
        catch
        {
        }
        return map;
    }
}
