using System.Text;
using Ncurity.Terminal;
using Tmds.Ssh;

namespace Ncurity.Terminal.Ssh;

public sealed class SshConnectRequest
{
    public required SessionProfile Session { get; init; }
    public string? Password { get; init; }
    public string? TrustedFingerprintSha256 { get; init; }
    public bool AcceptUnknownHostKey { get; init; }
    public Func<KeyboardInteractiveChallenge, Task<IReadOnlyList<string>?>>? AskKeyboardInteractive { get; init; }
    public Func<Task<string?>>? AskPassword { get; init; }
}

public sealed class SshShellConnection : IAsyncDisposable
{
    private readonly SshClient _client;
    private RemoteProcess? _shell;

    private SshShellConnection(SshClient client, string fingerprint)
    {
        _client = client;
        ServerFingerprintSha256 = fingerprint;
    }

    public string ServerFingerprintSha256 { get; }
    public bool IsConnected { get; private set; } = true;
    public bool IsShellOpen => _shell is not null;

    public static async Task<SshShellConnection> ConnectAsync(SshConnectRequest request, CancellationToken cancellationToken = default)
    {
        var session = request.Session;
        string? seenFingerprint = null;
        Exception? hostFailure = null;

        var credentials = BuildCredentials(request);

        var settings = new SshClientSettings($"{session.Username}@{session.Host}:{session.Port}")
        {
            Credentials = credentials,
            UserKnownHostsFilePaths = [],
            AutoReconnect = false,
            HostAuthentication = (context, _) =>
            {
                var fingerprint = context.ConnectionInfo.ServerKey.Key.SHA256FingerPrint;
                seenFingerprint = fingerprint;
                if (!string.IsNullOrEmpty(request.TrustedFingerprintSha256))
                {
                    if (!string.Equals(request.TrustedFingerprintSha256, fingerprint, StringComparison.Ordinal))
                    {
                        hostFailure = new HostKeyChangedException(session.Host, session.Port, request.TrustedFingerprintSha256, fingerprint);
                        return ValueTask.FromResult(false);
                    }
                    return ValueTask.FromResult(true);
                }

                if (request.AcceptUnknownHostKey)
                    return ValueTask.FromResult(true);

                hostFailure = new UnknownHostKeyException(session.Host, session.Port, fingerprint);
                return ValueTask.FromResult(false);
            }
        };

        var client = new SshClient(settings);
        try
        {
            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            client.Dispose();
            if (hostFailure is not null) throw hostFailure;
            throw new InvalidOperationException("SSH connection failed.", ex);
        }

        if (seenFingerprint is null)
        {
            client.Dispose();
            throw new InvalidOperationException("SSH connection completed without a host fingerprint.");
        }

        return new SshShellConnection(client, seenFingerprint);
    }

    private static List<Credential> BuildCredentials(SshConnectRequest request)
    {
        var session = request.Session;
        var credentials = new List<Credential>();
        switch (session.AuthMethod)
        {
            case SessionAuthMethod.PublicKey:
                if (string.IsNullOrWhiteSpace(session.PrivateKeyPath))
                    throw new InvalidOperationException("Public-key session has no private key path.");
                credentials.Add(new PrivateKeyCredential(session.PrivateKeyPath));
                break;
            case SessionAuthMethod.KeyboardInteractive:
                credentials.Add(CreateKeyboardInteractiveCredential(request));
                break;
            case SessionAuthMethod.Password:
                credentials.Add(CreatePasswordCredential(request));
                break;
            default:
                credentials.Add(CreateKeyboardInteractiveCredential(request));
                credentials.Add(CreatePasswordCredential(request));
                break;
        }
        return credentials;
    }

    private static KeyboardInteractiveCredential CreateKeyboardInteractiveCredential(SshConnectRequest request)
    {
        return new KeyboardInteractiveCredential(async (context, ct) =>
        {
            if (request.AskKeyboardInteractive is null)
                return null;

            var challenge = new KeyboardInteractiveChallenge
            {
                Name = context.Name,
                Instruction = context.Instruction,
                Fields = context.Prompts.Select(p => new KeyboardInteractiveField
                {
                    Prompt = p.Request,
                    Echo = p.Echo
                }).ToList()
            };
            var answers = await request.AskKeyboardInteractive(challenge).ConfigureAwait(false);
            return answers;
        });
    }

    private static PasswordCredential CreatePasswordCredential(SshConnectRequest request)
    {
        if (!string.IsNullOrEmpty(request.Password))
            return new PasswordCredential(request.Password);

        if (request.AskPassword is null)
            throw new InvalidOperationException("Password was not supplied for this connection.");

        return new PasswordCredential(async (context, ct) =>
        {
            if (context.Attempt > 1) return null;
            return await request.AskPassword().ConfigureAwait(false);
        });
    }

    public async Task OpenShellAsync(CancellationToken cancellationToken = default)
    {
        if (_shell is not null) throw new InvalidOperationException("Shell is already open.");
        var options = new ExecuteOptions
        {
            AllocateTerminal = true,
            TerminalType = "xterm",
            TerminalSize = new TerminalSize(80, 24)
        };
        _shell = await _client.ExecuteShellAsync(options, cancellationToken).ConfigureAwait(false);
        if (!_shell.HasTerminal)
            throw new InvalidOperationException("SSH shell opened without a PTY.");
    }

    public async Task WriteLineAsync(string line, CancellationToken cancellationToken = default)
    {
        if (_shell is null) throw new InvalidOperationException("Shell is not open.");
        await _shell.WriteLineAsync(line, cancellationToken).ConfigureAwait(false);
    }

    public async Task WriteAsync(string text, CancellationToken cancellationToken = default)
    {
        if (_shell is null) throw new InvalidOperationException("Shell is not open.");
        await _shell.WriteAsync(text, cancellationToken).ConfigureAwait(false);
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        if (_shell is null) throw new InvalidOperationException("Shell is not open.");
        await _shell.WriteAsync(data, cancellationToken).ConfigureAwait(false);
    }

    public async Task<(bool Eof, int BytesRead)> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_shell is null) throw new InvalidOperationException("Shell is not open.");
        return await _shell.ReadAsync(buffer, null, cancellationToken).ConfigureAwait(false);
    }

    public void SetTerminalSize(int columns, int rows)
    {
        if (_shell is null) throw new InvalidOperationException("Shell is not open.");
        _shell.SetTerminalSize(new TerminalSize(columns, rows));
    }

    public async Task<SftpSession> OpenSftpAsync(CancellationToken cancellationToken = default)
    {
        var sftp = await _client.OpenSftpClientAsync(cancellationToken).ConfigureAwait(false);
        return new SftpSession(sftp);
    }

    public async Task<string> ReadUntilAsync(string marker, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (_shell is null) throw new InvalidOperationException("Shell is not open.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        var sb = new StringBuilder();
        var buffer = new byte[4096];
        try
        {
            while (!cts.IsCancellationRequested)
            {
                var (eof, read) = await _shell.ReadAsync(buffer, null, cts.Token).ConfigureAwait(false);
                if (read > 0) sb.Append(Encoding.UTF8.GetString(buffer, 0, read));
                if (sb.ToString().Contains(marker, StringComparison.Ordinal) || eof) break;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }

        return sb.ToString();
    }

    public async ValueTask DisposeAsync()
    {
        if (_shell is not null)
        {
            _shell.Dispose();
            _shell = null;
        }
        _client.Dispose();
        IsConnected = false;
        await ValueTask.CompletedTask;
    }
}
