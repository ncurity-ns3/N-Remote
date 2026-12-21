using System.Text;
using Ncurity.Terminal;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

internal sealed class LiveSshSession
{
    public required string Id { get; init; }
    public required SessionProfile Profile { get; init; }
    public required SshShellConnection Connection { get; init; }
    public CancellationTokenSource ReadCts { get; } = new();
    public StringBuilder Output { get; } = new();
    public string Title => Profile.Name;
}
