using System.Text;
using Ncurity.Terminal;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

internal sealed class LiveRdpSession : ILiveTerminalSession
{
    public required string Id { get; init; }
    public required SessionProfile Profile { get; init; }
    public required RdpPane Pane { get; init; }
    public CancellationTokenSource ReadCts { get; } = new();
    public StringBuilder Output { get; } = new();
    public string Title => Profile.Name;
    public string? LogPath { get; set; }
    public bool IsOpen => Pane.IsConnected;
    public bool SupportsSftp => false;
    public SshShellConnection? Ssh => null;
    public Task WriteAsync(string text) => Task.CompletedTask;
    public Task<(bool Eof, int BytesRead)> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        Task.FromResult((false, 0));
    public void SetTerminalSize(int columns, int rows)
    {
    }
    public Task DisposeAsync()
    {
        Pane.Disconnect();
        ReadCts.Cancel();
        return Task.CompletedTask;
    }
}
