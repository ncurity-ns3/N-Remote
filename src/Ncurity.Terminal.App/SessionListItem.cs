using Ncurity.Terminal;

namespace Ncurity.Terminal.App;

public sealed class SessionListItem
{
    public required SessionProfile Session { get; init; }

    public string DisplayName =>
        $"{Session.Name}  {Session.Username}@{Session.Host}:{Session.Port}";
}
