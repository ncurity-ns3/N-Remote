namespace Ncurity.Terminal.App;

internal static class UiLang
{
    public static bool English => string.Equals(AppSettings.Current.Language, "en", StringComparison.OrdinalIgnoreCase);

    public static string T(string korean, string english) => English ? english : korean;
}
