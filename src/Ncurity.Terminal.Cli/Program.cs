using Ncurity.Terminal;
using Ncurity.Terminal.Cli;
using Ncurity.Terminal.Ssh;
using Ncurity.Terminal.Storage;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine("NCURITY Terminal 0.1.0");
    Console.WriteLine("시작 시 SSH에 자동 연결하지 않습니다.");
    Console.WriteLine("commands:");
    Console.WriteLine("  sessions-list <db>");
    Console.WriteLine("  session-save <db> <id> <name> <host> <port> <user> <password|publickey> [keyPath]");
    Console.WriteLine("  import-ejes <db> <hlsPath>");
    Console.WriteLine("  shell-probe <db> <sessionId>");
    return 0;
}

try
{
    return args[0] switch
    {
        "sessions-list" => ListSessions(args),
        "session-save" => SaveSession(args),
        "import-ejes" => ImportEjes(args),
        "shell-probe" => await ShellProbeAsync(args),
        _ => Fail("unknown command")
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static int ListSessions(string[] args)
{
    if (args.Length != 2) return Fail("sessions-list <db>");
    using var store = new SqliteTerminalStore(args[1]);
    foreach (var session in store.ListSessions())
    {
        Console.WriteLine($"{session.Id}\t{session.Name}\t{session.Username}@{session.Host}:{session.Port}\t{session.AuthMethod}");
    }
    return 0;
}

static int SaveSession(string[] args)
{
    if (args.Length < 8) return Fail("session-save <db> <id> <name> <host> <port> <user> <password|publickey> [keyPath]");
    var auth = args[7].Equals("publickey", StringComparison.OrdinalIgnoreCase)
        ? SessionAuthMethod.PublicKey
        : SessionAuthMethod.Password;
    var now = DateTimeOffset.UtcNow;
    using var store = new SqliteTerminalStore(args[1]);
    store.SaveSession(new SessionProfile
    {
        Id = args[2],
        Name = args[3],
        Host = args[4],
        Port = int.Parse(args[5]),
        Username = args[6],
        AuthMethod = auth,
        PrivateKeyPath = args.Length > 8 ? args[8] : null,
        CreatedUtc = now,
        UpdatedUtc = now
    });
    Console.WriteLine("saved " + args[2]);
    return 0;
}

static int ImportEjes(string[] args)
{
    if (args.Length != 3) return Fail("import-ejes <db> <hlsPath>");
    var before = File.ReadAllBytes(args[2]);
    var profile = HlsImporter.ImportOriginal(args[2], "ejes-original", "Ejes Original");
    var after = File.ReadAllBytes(args[2]);
    if (!before.AsSpan().SequenceEqual(after))
        throw new InvalidOperationException("Import modified the original HLS file.");
    using var store = new SqliteTerminalStore(args[1]);
    store.SaveHighlightProfile(profile);
    var loaded = store.LoadHighlightProfile(profile.Id);
    Console.WriteLine($"imported rules={loaded.Rules.Count} sha256={loaded.SourceSha256} kind={loaded.Kind}");
    foreach (var rule in loaded.Rules)
    {
        Console.WriteLine($"{rule.Number}\t[{rule.Keyword}]\t{rule.Description}");
    }
    return 0;
}

static async Task<int> ShellProbeAsync(string[] args)
{
    if (args.Length != 3) return Fail("shell-probe <db> <sessionId>");
    using var store = new SqliteTerminalStore(args[1]);
    var session = store.ListSessions().FirstOrDefault(s => s.Id == args[2])
        ?? throw new InvalidOperationException("session not found");
    LocalTestPolicy.EnsureLocalTestServer(session.Host, session.Port);

    var password = Environment.GetEnvironmentVariable("NCURITY_PHASE0_PASSWORD");
    var trusted = store.GetKnownHostFingerprint(session.Host, session.Port);
    await using var connection = await SshShellConnection.ConnectAsync(new SshConnectRequest
    {
        Session = session,
        Password = password,
        TrustedFingerprintSha256 = trusted,
        AcceptUnknownHostKey = trusted is null
    });
    if (trusted is null)
        store.SaveKnownHost(session.Host, session.Port, connection.ServerFingerprintSha256);

    await connection.OpenShellAsync();
    await connection.WriteLineAsync("echo NCURITY_SHELL_OK");
    var output = await connection.ReadUntilAsync("NCURITY_SHELL_OK", TimeSpan.FromSeconds(5));
    if (!output.Contains("NCURITY_SHELL_OK", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("shell output did not contain NCURITY_SHELL_OK");
        Console.Error.WriteLine(output);
        return 1;
    }

    await connection.WriteLineAsync("printf '%s\\n' '한글셸확인'");
    var korean = await connection.ReadUntilAsync("한글셸확인", TimeSpan.FromSeconds(5));
    if (!korean.Contains("한글셸확인", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("shell output did not contain Korean marker");
        return 1;
    }

    Console.WriteLine("SHELL_PROBE_OK fingerprint=" + connection.ServerFingerprintSha256);
    return 0;
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 2;
}
