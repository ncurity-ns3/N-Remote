namespace Ncurity.Terminal;

public enum SessionAuthMethod
{
    Password = 0,
    PublicKey = 1,
    KeyboardInteractive = 2,
    KeyboardInteractiveThenPassword = 3,
    SshAgent = 4
}

public enum SessionProtocol
{
    Ssh = 0,
    Serial = 1,
    Rdp = 2,
    Sftp = 3
}

/// <summary>
/// Saved session metadata. Secrets are not part of this record.
/// </summary>
public sealed class SessionProfile
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Folder { get; init; } = "";
    public required string Host { get; init; }
    public int Port { get; init; } = 22;
    public required string Username { get; init; }
    public SessionAuthMethod AuthMethod { get; init; } = SessionAuthMethod.KeyboardInteractiveThenPassword;
    public string? PrivateKeyPath { get; init; }
    public SessionProtocol Protocol { get; init; } = SessionProtocol.Ssh;
    public string SerialPort { get; init; } = "";
    public int BaudRate { get; init; } = 19200;
    public bool Favorite { get; init; }
    public string Encoding { get; init; } = "utf-8";
    public string JumpHost { get; init; } = "";
    public int JumpPort { get; init; } = 22;
    public string JumpUsername { get; init; } = "";
    public string ProxyHost { get; init; } = "";
    public int ProxyPort { get; init; }
    public string LocalForward { get; init; } = "";
    public string RemoteForward { get; init; } = "";
    public string Theme { get; init; } = "";
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; init; }
}
