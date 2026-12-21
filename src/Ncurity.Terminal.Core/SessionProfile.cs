namespace Ncurity.Terminal;

public enum SessionAuthMethod
{
    Password = 0,
    PublicKey = 1,
    KeyboardInteractive = 2,
    KeyboardInteractiveThenPassword = 3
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
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; init; }
}
