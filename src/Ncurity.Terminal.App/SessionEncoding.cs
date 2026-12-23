using System.Text;

namespace Ncurity.Terminal.App;

internal static class SessionEncoding
{
    private static bool _registered;

    public static Encoding For(string? name)
    {
        EnsureRegistered();
        if (string.Equals(name, "cp949", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "euc-kr", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.GetEncoding(949);
        }
        return Encoding.UTF8;
    }

    public static string Normalize(string? name) =>
        string.Equals(name, "cp949", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "euc-kr", StringComparison.OrdinalIgnoreCase)
            ? "cp949"
            : "utf-8";

    private static void EnsureRegistered()
    {
        if (_registered) return;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _registered = true;
    }
}
