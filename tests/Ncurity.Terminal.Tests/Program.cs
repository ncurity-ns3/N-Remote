using System.Security.Cryptography;
using System.Text;
using Ncurity.Terminal;
using Ncurity.Terminal.Ssh;
using Ncurity.Terminal.Storage;

var log = new CheckLog();
var repo = FindRepoRoot();
var ejesPath = Path.Combine(repo, "references", "xshell", "Ejes.hls");
var work = Path.Combine(Path.GetTempPath(), "ncurity-phase1-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
var dbPath = Path.Combine(work, "terminal.db");

try
{
    TestEjesImport(log, ejesPath, dbPath);
    TestUserHighlight(log, Path.Combine(work, "user-highlight.db"));
    TestSessionStore(log, dbPath);
    TestFolderDelete(log, Path.Combine(work, "folder-delete.db"));
    TestFolderOrder(log, Path.Combine(work, "folder-order.db"));
    TestNoAutoConnect(log, dbPath);
    TestSessionExtras(log, Path.Combine(work, "extras.db"));
    TestScpPath(log);
    try
    {
        await TestShellAsync(log, dbPath);
        await TestHostKeyChangeAsync(log, dbPath);
    }
    catch (Exception ex)
    {
        log.Fail("ssh-local-server", ex.Message);
    }
    TestNonLocalRejected(log);
}
catch (Exception ex)
{
    log.Fail("unhandled", ex.ToString());
}

var outDir = args.Length > 0 ? args[0] : Path.Combine(repo, "artifacts", "phase1");
Directory.CreateDirectory(outDir);
File.WriteAllText(Path.Combine(outDir, "phase1-tests.txt"), log.Dump());
return log.ExitCode;

static void TestEjesImport(CheckLog log, string ejesPath, string dbPath)
{
    var before = SHA256.HashData(File.ReadAllBytes(ejesPath));
    var expected = ReadKeywordsIndependently(ejesPath);
    var profile = HlsImporter.ImportOriginal(ejesPath, "ejes-original", "Ejes Original");
    var after = SHA256.HashData(File.ReadAllBytes(ejesPath));

    log.Expect("ejes-source-unchanged", before.AsSpan().SequenceEqual(after), Convert.ToHexString(after));
    log.Expect("ejes-original-kind", profile.Kind == HighlightProfileKind.Original, profile.Kind.ToString());
    log.Expect("ejes-count-18", profile.Rules.Count == 18 && profile.Count == "18", $"rules={profile.Rules.Count} count={profile.Count}");
    log.Expect("ejes-version", profile.Version == "1.1", profile.Version);
    log.Expect("ejes-independent-count", expected.Count == 18, "independent=" + expected.Count);

    var mismatches = new List<string>();
    for (var i = 0; i < 18; i++)
    {
        if (profile.Rules[i].Keyword != expected[i].Keyword)
            mismatches.Add($"keyword {i}: imported=[{profile.Rules[i].Keyword}] file=[{expected[i].Keyword}]");
        if (profile.Rules[i].Description != expected[i].Description)
            mismatches.Add($"description {i}");
        if (profile.Rules[i].UseRegex != expected[i].UseRegex)
            mismatches.Add($"regex flag {i}");
    }
    log.Expect("ejes-keywords-spaces-regex-preserved", mismatches.Count == 0, mismatches.Count == 0 ? "18 rules match file bytes" : string.Join("; ", mismatches));
    log.Expect("ejes-up-spaces", profile.Rules[1].Keyword == " Up ", "[" + profile.Rules[1].Keyword + "]");
    log.Expect("ejes-ip-regex-unmodified",
        profile.Rules[0].Keyword == @"[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}.[0-9]{1,3}" && profile.Rules[0].UseRegex == "1",
        profile.Rules[0].Keyword);
    log.Expect("ejes-delte-description", profile.Rules[8].Description == "Delte", profile.Rules[8].Description);

    using var store = new SqliteTerminalStore(dbPath);
    store.SaveHighlightProfile(profile);
    var loaded = store.LoadHighlightProfile("ejes-original");
    var storedMismatch = loaded.Rules.Count != profile.Rules.Count ||
        loaded.Rules.Where((rule, i) => rule.Keyword != profile.Rules[i].Keyword || rule.Description != profile.Rules[i].Description).Any();
    log.Expect("ejes-sqlite-roundtrip", !storedMismatch && loaded.Kind == HighlightProfileKind.Original,
        $"stored={loaded.Rules.Count} sha={loaded.SourceSha256}");
    var ejesSpans = new HighlightEngine(loaded).HighlightVisible("enable 10.0.0.1");
    log.Expect("ejes-no-forced-background", ejesSpans.Count > 0 && ejesSpans.All(span => span.BackgroundHex is null),
        "spans=" + ejesSpans.Count);
}

static void TestUserHighlight(CheckLog log, string dbPath)
{
    using var store = new SqliteTerminalStore(dbPath);
    var rule = new HighlightRule
    {
        Number = 1,
        Keyword = "USERHIT",
        Description = "user",
        Enable = "1",
        UseRegex = "0",
        CaseSens = "0",
        TermBackColor = "1",
        TextColorIndex = "#12AB34",
        BackColorIndex = "0",
        Bold = "0",
        Italic = "0",
        Underline = "0",
        Strikeout = "0"
    };
    store.SaveHighlightProfile(HighlightProfiles.UserCustom([rule]));
    var loaded = store.LoadHighlightProfile(HighlightProfiles.UserProfileId);
    log.Expect("user-highlight-roundtrip", loaded.Rules.Count == 1 && loaded.Rules[0].Keyword == "USERHIT" && loaded.Rules[0].TextColorIndex == "#12AB34",
        loaded.Rules.Count + " " + (loaded.Rules.Count == 0 ? "" : loaded.Rules[0].Keyword));
    var spans = new HighlightEngine(loaded).HighlightVisible("aa USERHIT bb");
    log.Expect("user-highlight-hex-color", spans.Count == 1 && spans[0].Keyword == "USERHIT" && spans[0].ColorHex == "#12AB34" && spans[0].BackgroundHex is null,
        spans.Count == 0 ? "none" : spans[0].ColorHex);
    var lightWhite = HighlightEngine.EnsureContrast("#FFFFFF", "#F7F9FA");
    log.Expect("highlight-light-contrast", lightWhite != "#FFFFFF" && HighlightEngine.EnsureContrast("#1B2830", "#F7F9FA") == "#1B2830", lightWhite);
    store.SaveHighlightProfile(HighlightProfiles.UserCustom());
    store.DeleteHighlightProfile("user-temp");
    log.Expect("user-highlight-cleared", store.LoadHighlightProfile(HighlightProfiles.UserProfileId).Rules.Count == 0, "cleared");
}

static void TestSessionStore(CheckLog log, string dbPath)
{
    using var store = new SqliteTerminalStore(dbPath);
    var now = DateTimeOffset.UtcNow;
    store.SaveSession(new SessionProfile
    {
        Id = "local-lab",
        Name = "로컬 시험",
        Folder = "시험",
        Host = "127.0.0.1",
        Port = 2222,
        Username = "ncuritytest",
        AuthMethod = SessionAuthMethod.PublicKey,
        PrivateKeyPath = Environment.GetEnvironmentVariable("NCURITY_PHASE0_KEY") ?? "/tmp/ncurity-phase0/client/id_ed25519",
        CreatedUtc = now,
        UpdatedUtc = now
    });
    store.SaveSession(new SessionProfile
    {
        Id = "local-lab-password",
        Name = "로컬 시험 비밀번호",
        Host = "127.0.0.1",
        Port = 2222,
        Username = "ncuritytest",
        AuthMethod = SessionAuthMethod.Password,
        CreatedUtc = now,
        UpdatedUtc = now
    });

    var sessions = store.ListSessions();
    log.Expect("sqlite-session-roundtrip", sessions.Count == 2 && sessions.Any(s => s.Name == "로컬 시험"), "count=" + sessions.Count);
    var columns = store.SessionColumnNames();
    var secretColumns = columns.Where(c => c.Contains("password", StringComparison.OrdinalIgnoreCase) || c.Contains("secret", StringComparison.OrdinalIgnoreCase)).ToList();
    log.Expect("sqlite-no-password-column", secretColumns.Count == 0, string.Join(",", columns));
}

static void TestFolderDelete(CheckLog log, string dbPath)
{
    using var store = new SqliteTerminalStore(dbPath);
    var now = DateTimeOffset.UtcNow;
    store.SaveFolder("빈폴더");
    store.SaveSession(new SessionProfile
    {
        Id = "keep",
        Name = "유지",
        Folder = "시험",
        Host = "127.0.0.1",
        Port = 2222,
        Username = "ncuritytest",
        CreatedUtc = now,
        UpdatedUtc = now
    });
    store.SaveSession(new SessionProfile
    {
        Id = "move-me",
        Name = "이동",
        Folder = "현장",
        Host = "127.0.0.1",
        Port = 2222,
        Username = "ncuritytest",
        CreatedUtc = now,
        UpdatedUtc = now
    });
    store.SaveSession(new SessionProfile
    {
        Id = "drop-me",
        Name = "삭제",
        Folder = "",
        Host = "127.0.0.1",
        Port = 2222,
        Username = "ncuritytest",
        CreatedUtc = now,
        UpdatedUtc = now
    });

    store.DeleteFolder("빈폴더", null, false);
    log.Expect("folder-delete-empty", !store.ListFolders().Contains("빈폴더"), string.Join(",", store.ListFolders()));

    var blocked = false;
    try { store.DeleteFolder("현장", null, false); }
    catch (InvalidOperationException) { blocked = true; }
    log.Expect("folder-delete-requires-session-action", blocked && store.ListSessionsInFolder("현장").Count == 1, "blocked=" + blocked);

    store.DeleteFolder("현장", "시험", false);
    log.Expect("folder-delete-moves-sessions",
        store.ListSessionsInFolder("현장").Count == 0
        && store.ListSessions().Any(s => s.Id == "move-me" && s.Folder == "시험")
        && !store.ListFolders().Contains("현장"),
        string.Join(",", store.ListFolders()));

    store.DeleteFolder("기본", null, true);
    log.Expect("folder-delete-with-sessions",
        store.ListSessions().All(s => s.Id != "drop-me")
        && store.ListSessionsInFolder("기본").Count == 0
        && store.ListSessions().Any(s => s.Id == "keep"),
        "count=" + store.ListSessions().Count);
}

static void TestFolderOrder(CheckLog log, string dbPath)
{
    using var store = new SqliteTerminalStore(dbPath);
    store.SaveFolder("가");
    store.SaveFolder("나");
    store.SaveFolder("다");
    log.Expect("folder-order-created", string.Join(",", store.ListFolders()) == "가,나,다", string.Join(",", store.ListFolders()));
    store.MoveFolder("다", 0);
    log.Expect("folder-order-moved", string.Join(",", store.ListFolders()) == "다,가,나", string.Join(",", store.ListFolders()));
    store.RenameFolder("가", "이름");
    log.Expect("folder-order-rename-keeps-place", string.Join(",", store.ListFolders()) == "다,이름,나", string.Join(",", store.ListFolders()));
}

static void TestSessionExtras(CheckLog log, string dbPath)
{
    using var store = new SqliteTerminalStore(dbPath);
    var now = DateTimeOffset.UtcNow;
    store.SaveSession(new SessionProfile
    {
        Id = "fav",
        Name = "즐겨찾기 세션",
        Folder = "현장",
        Host = "127.0.0.1",
        Port = 2222,
        Username = "ncuritytest",
        Favorite = true,
        Encoding = "cp949",
        Theme = "SjongBlack",
        JumpHost = "127.0.0.1",
        JumpPort = 2222,
        AuthMethod = SessionAuthMethod.SshAgent,
        CreatedUtc = now,
        UpdatedUtc = now
    });
    var loaded = store.ListSessions().Single(s => s.Id == "fav");
    log.Expect("session-favorite-encoding-jump",
        loaded.Favorite && loaded.Encoding == "cp949" && loaded.JumpHost == "127.0.0.1" && loaded.AuthMethod == SessionAuthMethod.SshAgent && loaded.Theme == "SjongBlack",
        loaded.Encoding + " " + loaded.JumpHost + " " + loaded.Theme);
    store.SetFavorite("fav", false);
    log.Expect("session-favorite-toggle", !store.ListSessions().Single(s => s.Id == "fav").Favorite, "favorite=false");
    var json = store.ExportSessionsJson();
    log.Expect("session-export-no-password", !json.Contains("password", StringComparison.OrdinalIgnoreCase), "export-bytes=" + json.Length);
    using var imported = new SqliteTerminalStore(Path.Combine(Path.GetDirectoryName(dbPath)!, "import.db"));
    var count = imported.ImportSessionsJson(json);
    log.Expect("session-import-roundtrip", count == 1 && imported.ListSessions().Any(s => s.Name == "즐겨찾기 세션" && s.Theme == "SjongBlack"), "count=" + count);
    var columns = store.SessionColumnNames();
    log.Expect("sqlite-no-password-column-extras", columns.All(c => !c.Contains("password", StringComparison.OrdinalIgnoreCase)), string.Join(",", columns));
}

static void TestScpPath(CheckLog log)
{
    log.Expect("scp-quote-plain", ScpPath.QuoteRemote("/tmp/a b") == "'/tmp/a b'", ScpPath.QuoteRemote("/tmp/a b"));
    var rejected = false;
    try { ScpPath.QuoteRemote("bad\npath"); }
    catch (InvalidOperationException) { rejected = true; }
    log.Expect("scp-quote-rejects-newline", rejected, "newline");
    log.Expect("forward-parse", ScpPath.TryParseForward("8080:127.0.0.1:80", out _, out var bind, out var dest, out var destPort) && bind == 8080 && dest == "127.0.0.1" && destPort == 80, "8080");
}

static void TestNoAutoConnect(CheckLog log, string dbPath)
{
    var before = CountLocalSockets();
    using var store = new SqliteTerminalStore(dbPath);
    _ = store.ListSessions();
    _ = store.LoadHighlightProfile("ejes-original");
    var after = CountLocalSockets();
    log.Expect("no-auto-connect-on-store-open", after == before, $"sockets before={before} after={after}");
}

static async Task TestShellAsync(CheckLog log, string dbPath)
{
    using var store = new SqliteTerminalStore(dbPath);
    var keySession = store.ListSessions().Single(s => s.Id == "local-lab");
    var passwordSession = store.ListSessions().Single(s => s.Id == "local-lab-password");
    EnsureLocal(keySession);
    EnsureLocal(passwordSession);

    await ProbeShellAsync(log, store, keySession, password: null, "ssh-shell-publickey");
    var password = Environment.GetEnvironmentVariable("NCURITY_PHASE0_PASSWORD");
    if (string.IsNullOrEmpty(password))
    {
        log.Fail("ssh-shell-password", "NCURITY_PHASE0_PASSWORD is not set");
    }
    else
    {
        await ProbeShellAsync(log, store, passwordSession, password, "ssh-shell-password");
    }
}

static async Task ProbeShellAsync(CheckLog log, SqliteTerminalStore store, SessionProfile session, string? password, string name)
{
    var trusted = store.GetKnownHostFingerprint(session.Host, session.Port);
    await using var connection = await SshShellConnection.ConnectAsync(new SshConnectRequest
    {
        Session = session,
        Password = password,
        TrustedFingerprintSha256 = trusted,
        AcceptUnknownHostKey = trusted is null
    });
    if (trusted is null) store.SaveKnownHost(session.Host, session.Port, connection.ServerFingerprintSha256);

    await connection.OpenShellAsync();
    var marker = "NCURITY_" + name.Replace('-', '_').ToUpperInvariant();
    await connection.WriteLineAsync("echo " + marker);
    var output = await connection.ReadUntilAsync(marker, TimeSpan.FromSeconds(5));
    await connection.WriteLineAsync("printf '%s\\n' '한글셸확인'");
    var korean = await connection.ReadUntilAsync("한글셸확인", TimeSpan.FromSeconds(5));
    log.Expect(name, output.Contains(marker, StringComparison.Ordinal) && korean.Contains("한글셸확인", StringComparison.Ordinal),
        $"pty={connection.IsShellOpen} fingerprint={connection.ServerFingerprintSha256}");
}

static async Task TestHostKeyChangeAsync(CheckLog log, string dbPath)
{
    using var store = new SqliteTerminalStore(dbPath);
    var session = store.ListSessions().Single(s => s.Id == "local-lab");
    var actual = store.GetKnownHostFingerprint(session.Host, session.Port);
    if (actual is null)
    {
        log.Fail("ssh-host-key-change-blocked", "known host fingerprint was not stored");
        return;
    }

    store.SaveKnownHost(session.Host, session.Port, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");
    try
    {
        await using var connection = await SshShellConnection.ConnectAsync(new SshConnectRequest
        {
            Session = session,
            TrustedFingerprintSha256 = store.GetKnownHostFingerprint(session.Host, session.Port),
            AcceptUnknownHostKey = false
        });
        log.Fail("ssh-host-key-change-blocked", "connection succeeded with a mismatched fingerprint");
    }
    catch (HostKeyChangedException ex)
    {
        log.Pass("ssh-host-key-change-blocked", ex.Message);
    }
    catch (Exception ex)
    {
        log.Fail("ssh-host-key-change-blocked", ex.GetType().Name + ": " + ex.Message);
    }
    finally
    {
        store.SaveKnownHost(session.Host, session.Port, actual);
    }
}

static void TestNonLocalRejected(CheckLog log)
{
    try
    {
        EnsureLocal(new SessionProfile
        {
            Id = "blocked",
            Name = "blocked",
            Host = "myvm.com",
            Port = 22,
            Username = "root"
        });
        log.Fail("refuse-non-local-host", "myvm.com was accepted");
    }
    catch (InvalidOperationException ex)
    {
        log.Pass("refuse-non-local-host", ex.Message);
    }
}

static void EnsureLocal(SessionProfile session)
{
    if (session.Host != "127.0.0.1" || session.Port != 2222)
        throw new InvalidOperationException($"Phase 1 tests may connect only to 127.0.0.1:2222. Refused {session.Host}:{session.Port}.");
}

static List<(string Keyword, string Description, string UseRegex)> ReadKeywordsIndependently(string path)
{
    var bytes = File.ReadAllBytes(path);
    var text = new UnicodeEncoding(false, true, true).GetString(bytes, 2, bytes.Length - 2);
    var sections = new SortedDictionary<int, Dictionary<string, string>>();
    Dictionary<string, string>? current = null;
    using var reader = new StringReader(text);
    while (reader.ReadLine() is { } line)
    {
        if (line.StartsWith("[Keyword_", StringComparison.Ordinal) && line.EndsWith(']'))
        {
            var number = int.Parse(line["[Keyword_".Length..^1]);
            current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            sections[number] = current;
            continue;
        }
        if (line.StartsWith('['))
        {
            current = null;
            continue;
        }
        if (current is null) continue;
        var eq = line.IndexOf('=');
        if (eq < 0) continue;
        current[line[..eq]] = line[(eq + 1)..];
    }

    return sections.Values.Select(fields => (fields["Keyword"], fields.GetValueOrDefault("Description") ?? "", fields.GetValueOrDefault("UseRegex") ?? "")).ToList();
}

static int CountLocalSockets()
{
    var count = 0;
    count += CountProc("/proc/net/tcp", false);
    count += CountProc("/proc/net/tcp6", true);
    return count;
}

static int CountProc(string path, bool ipv6)
{
    if (!File.Exists(path)) return 0;
    var count = 0;
    foreach (var line in File.ReadAllLines(path).Skip(1))
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4 || parts[3] != "01") continue;
        var split = parts[2].Split(':');
        if (split.Length != 2 || !split[1].Equals("08AE", StringComparison.OrdinalIgnoreCase)) continue;
        var addr = split[0];
        var loopback = ipv6
            ? addr.Equals("00000000000000000000000001000000", StringComparison.OrdinalIgnoreCase) ||
              addr.Equals("0000000000000000FFFF00000100007F", StringComparison.OrdinalIgnoreCase)
            : addr.Equals("0100007F", StringComparison.OrdinalIgnoreCase);
        if (loopback) count++;
    }
    return count;
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "NcurityTerminal.sln"))) return dir.FullName;
        dir = dir.Parent;
    }
    return "/workspace";
}

sealed class CheckLog
{
    private readonly List<string> _lines = [];
    public int Failed { get; private set; }
    public void Pass(string name, string detail) { _lines.Add($"PASS  {name}: {detail}"); Console.WriteLine(_lines[^1]); }
    public void Fail(string name, string detail) { Failed++; _lines.Add($"FAIL  {name}: {detail}"); Console.WriteLine(_lines[^1]); }
    public void Expect(string name, bool ok, string detail) { if (ok) Pass(name, detail); else Fail(name, detail); }
    public string Dump() => string.Join(Environment.NewLine, _lines) + Environment.NewLine;
    public int ExitCode => Failed == 0 ? 0 : 1;
}
