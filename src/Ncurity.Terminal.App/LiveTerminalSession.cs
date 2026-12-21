using System.Text;
using Ncurity.Terminal;
using Ncurity.Terminal.Ssh;

namespace Ncurity.Terminal.App;

internal interface ILiveTerminalSession
{
    string Id { get; }
    SessionProfile Profile { get; }
    CancellationTokenSource ReadCts { get; }
    StringBuilder Output { get; }
    string Title { get; }
    string? LogPath { get; set; }
    bool IsOpen { get; }
    bool SupportsSftp { get; }
    SshShellConnection? Ssh { get; }
    Task WriteAsync(string text);
    Task<(bool Eof, int BytesRead)> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken);
    void SetTerminalSize(int columns, int rows);
    Task DisposeAsync();
}

internal sealed class LiveSshSession : ILiveTerminalSession
{
    public required string Id { get; init; }
    public required SessionProfile Profile { get; init; }
    public required SshShellConnection Connection { get; init; }
    public CancellationTokenSource ReadCts { get; } = new();
    public StringBuilder Output { get; } = new();
    public string Title => Profile.Name;
    public string? LogPath { get; set; }
    public bool IsOpen => Connection.IsConnected && (Profile.Protocol == SessionProtocol.Sftp || Connection.IsShellOpen);
    public bool SupportsSftp => true;
    public SshShellConnection? Ssh => Connection;
    public Task WriteAsync(string text) => Connection.WriteAsync(text);
    public Task<(bool Eof, int BytesRead)> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        Connection.ReadAsync(buffer, cancellationToken);
    public void SetTerminalSize(int columns, int rows) => Connection.SetTerminalSize(columns, rows);
    public Task DisposeAsync() => Connection.DisposeAsync().AsTask();
}

internal sealed class LiveSerialSession : ILiveTerminalSession
{
    public required string Id { get; init; }
    public required SessionProfile Profile { get; init; }
    public required SerialConsoleConnection Connection { get; init; }
    public CancellationTokenSource ReadCts { get; } = new();
    public StringBuilder Output { get; } = new();
    public string Title => Profile.Name;
    public string? LogPath { get; set; }
    public bool IsOpen => Connection.IsOpen;
    public bool SupportsSftp => false;
    public SshShellConnection? Ssh => null;
    public Task WriteAsync(string text) => Connection.WriteAsync(text);
    public Task<(bool Eof, int BytesRead)> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        Connection.ReadAsync(buffer, cancellationToken);
    public void SetTerminalSize(int columns, int rows)
    {
    }
    public Task DisposeAsync() => Connection.DisposeAsync().AsTask();
}
