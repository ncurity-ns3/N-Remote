using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

public sealed class SessionListItem
{
    public required SessionProfile Session { get; init; }

    public string Name => Session.Name;

    public string Endpoint => $"{Session.Username}@{Session.Host}:{Session.Port}";

    public string DisplayName => $"{Session.Name}  {Endpoint}";
}
