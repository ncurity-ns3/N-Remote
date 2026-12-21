using Microsoft.Data.Sqlite;
using Ncurity.Terminal;

namespace Ncurity.Terminal.Storage;

public sealed class SqliteTerminalStore : IDisposable
{
    private readonly SqliteConnection _connection;

    public SqliteTerminalStore(string databasePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString());
        _connection.Open();
        Initialize();
    }

    public void Dispose() => _connection.Dispose();

    public void DeleteSession(string id)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "DELETE FROM sessions WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void SaveSession(SessionProfile session)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText =
            """
            INSERT INTO sessions (id, name, folder, host, port, username, auth_method, private_key_path, protocol, serial_port, baud_rate, created_utc, updated_utc)
            VALUES ($id, $name, $folder, $host, $port, $username, $auth, $key, $protocol, $serial, $baud, $created, $updated)
            ON CONFLICT(id) DO UPDATE SET
              name=$name, folder=$folder, host=$host, port=$port, username=$username,
              auth_method=$auth, private_key_path=$key, protocol=$protocol, serial_port=$serial, baud_rate=$baud, updated_utc=$updated;
            """;
        cmd.Parameters.AddWithValue("$id", session.Id);
        cmd.Parameters.AddWithValue("$name", session.Name);
        cmd.Parameters.AddWithValue("$folder", session.Folder);
        cmd.Parameters.AddWithValue("$host", session.Host);
        cmd.Parameters.AddWithValue("$port", session.Port);
        cmd.Parameters.AddWithValue("$username", session.Username);
        cmd.Parameters.AddWithValue("$auth", session.AuthMethod.ToString());
        cmd.Parameters.AddWithValue("$key", (object?)session.PrivateKeyPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$protocol", session.Protocol.ToString());
        cmd.Parameters.AddWithValue("$serial", session.SerialPort ?? "");
        cmd.Parameters.AddWithValue("$baud", session.BaudRate <= 0 ? 115200 : session.BaudRate);
        cmd.Parameters.AddWithValue("$created", session.CreatedUtc.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$updated", session.UpdatedUtc.UtcDateTime.ToString("O"));
        cmd.ExecuteNonQuery();
        if (!string.IsNullOrWhiteSpace(session.Folder)) SaveFolder(session.Folder);
    }

    public IReadOnlyList<SessionProfile> ListSessions()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText =
            """
            SELECT id, name, folder, host, port, username, auth_method, private_key_path, created_utc, updated_utc, protocol, serial_port, baud_rate
            FROM sessions ORDER BY name;
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<SessionProfile>();
        while (reader.Read())
        {
            list.Add(new SessionProfile
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Folder = reader.GetString(2),
                Host = reader.GetString(3),
                Port = reader.GetInt32(4),
                Username = reader.GetString(5),
                AuthMethod = Enum.Parse<SessionAuthMethod>(reader.GetString(6)),
                PrivateKeyPath = reader.IsDBNull(7) ? null : reader.GetString(7),
                CreatedUtc = DateTimeOffset.Parse(reader.GetString(8)),
                UpdatedUtc = DateTimeOffset.Parse(reader.GetString(9)),
                Protocol = reader.FieldCount > 10 && !reader.IsDBNull(10) && Enum.TryParse<SessionProtocol>(reader.GetString(10), out var protocol)
                    ? protocol
                    : SessionProtocol.Ssh,
                SerialPort = reader.FieldCount > 11 && !reader.IsDBNull(11) ? reader.GetString(11) : "",
                BaudRate = reader.FieldCount > 12 && !reader.IsDBNull(12) ? reader.GetInt32(12) : 115200
            });
        }
        return list;
    }

    public IReadOnlyList<string> ListFolders()
    {
        var names = new HashSet<string>(StringComparer.CurrentCulture);
        using (var folderCmd = _connection.CreateCommand())
        {
            folderCmd.CommandText = "SELECT name FROM folders;";
            using var reader = folderCmd.ExecuteReader();
            while (reader.Read()) names.Add(reader.GetString(0));
        }
        foreach (var session in ListSessions())
        {
            if (!string.IsNullOrWhiteSpace(session.Folder)) names.Add(session.Folder);
        }
        return names.OrderBy(n => n, StringComparer.CurrentCulture).ToList();
    }

    public void SaveFolder(string name)
    {
        var folder = name.Trim();
        if (folder.Length == 0) throw new InvalidOperationException("폴더 이름이 비어 있습니다.");
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO folders (name) VALUES ($name);";
        cmd.Parameters.AddWithValue("$name", folder);
        cmd.ExecuteNonQuery();
    }

    public void RenameFolder(string currentName, string newName)
    {
        var from = currentName.Trim();
        var to = newName.Trim();
        if (from.Length == 0 || to.Length == 0) throw new InvalidOperationException("폴더 이름이 비어 있습니다.");
        if (string.Equals(from, to, StringComparison.CurrentCulture)) return;
        if (ListFolders().Any(name => string.Equals(name, to, StringComparison.CurrentCulture) && !string.Equals(name, from, StringComparison.CurrentCulture)))
            throw new InvalidOperationException("같은 이름의 폴더가 있습니다.");

        using var tx = _connection.BeginTransaction();
        using (var sessions = _connection.CreateCommand())
        {
            sessions.Transaction = tx;
            sessions.CommandText = "UPDATE sessions SET folder=$to, updated_utc=$updated WHERE folder=$from;";
            sessions.Parameters.AddWithValue("$to", to);
            sessions.Parameters.AddWithValue("$from", from);
            sessions.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.UtcDateTime.ToString("O"));
            sessions.ExecuteNonQuery();
        }
        using (var remove = _connection.CreateCommand())
        {
            remove.Transaction = tx;
            remove.CommandText = "DELETE FROM folders WHERE name=$from;";
            remove.Parameters.AddWithValue("$from", from);
            remove.ExecuteNonQuery();
        }
        using (var insert = _connection.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = "INSERT OR IGNORE INTO folders (name) VALUES ($to);";
            insert.Parameters.AddWithValue("$to", to);
            insert.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void MoveSessionToFolder(string sessionId, string folder)
    {
        var destination = folder.Trim();
        if (destination.Length == 0) throw new InvalidOperationException("폴더 이름이 비어 있습니다.");
        SaveFolder(destination);
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "UPDATE sessions SET folder=$folder, updated_utc=$updated WHERE id=$id;";
        cmd.Parameters.AddWithValue("$folder", destination);
        cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$id", sessionId);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("세션을 찾지 못했습니다.");
    }

    public static string DisplayFolderName(string? folder) =>
        string.IsNullOrWhiteSpace(folder) ? "기본" : folder.Trim();

    public IReadOnlyList<SessionProfile> ListSessionsInFolder(string folder)
    {
        var target = DisplayFolderName(folder);
        return ListSessions()
            .Where(session => string.Equals(DisplayFolderName(session.Folder), target, StringComparison.CurrentCulture))
            .ToList();
    }

    public void DeleteFolder(string name, string? moveSessionsTo, bool deleteSessions)
    {
        var from = DisplayFolderName(name);
        var sessions = ListSessionsInFolder(from);
        if (sessions.Count > 0 && string.IsNullOrWhiteSpace(moveSessionsTo) && !deleteSessions)
            throw new InvalidOperationException("폴더에 세션이 있습니다. 세션을 옮기거나 함께 삭제해야 합니다.");
        if (sessions.Count > 0 && !string.IsNullOrWhiteSpace(moveSessionsTo) && deleteSessions)
            throw new InvalidOperationException("세션을 옮길지 삭제할지 하나만 선택하십시오.");

        string? destination = null;
        if (sessions.Count > 0 && !string.IsNullOrWhiteSpace(moveSessionsTo))
        {
            destination = DisplayFolderName(moveSessionsTo);
            if (string.Equals(destination, from, StringComparison.CurrentCulture))
                throw new InvalidOperationException("같은 폴더로는 옮길 수 없습니다.");
        }

        using var tx = _connection.BeginTransaction();
        if (destination is not null)
        {
            using (var insert = _connection.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = "INSERT OR IGNORE INTO folders (name) VALUES ($name);";
                insert.Parameters.AddWithValue("$name", destination);
                insert.ExecuteNonQuery();
            }
            using var move = _connection.CreateCommand();
            move.Transaction = tx;
            move.CommandText =
                """
                UPDATE sessions
                SET folder=$to, updated_utc=$updated
                WHERE folder=$from OR ($from='기본' AND trim(folder)='');
                """;
            move.Parameters.AddWithValue("$to", destination);
            move.Parameters.AddWithValue("$from", from);
            move.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.UtcDateTime.ToString("O"));
            move.ExecuteNonQuery();
        }
        else if (deleteSessions && sessions.Count > 0)
        {
            using var removeSessions = _connection.CreateCommand();
            removeSessions.Transaction = tx;
            removeSessions.CommandText =
                """
                DELETE FROM sessions
                WHERE folder=$from OR ($from='기본' AND trim(folder)='');
                """;
            removeSessions.Parameters.AddWithValue("$from", from);
            removeSessions.ExecuteNonQuery();
        }

        using (var removeFolder = _connection.CreateCommand())
        {
            removeFolder.Transaction = tx;
            removeFolder.CommandText = "DELETE FROM folders WHERE name=$from OR ($from='기본' AND trim(name)='');";
            removeFolder.Parameters.AddWithValue("$from", from);
            removeFolder.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public IReadOnlyList<string> SessionColumnNames()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "PRAGMA table_info(sessions);";
        using var reader = cmd.ExecuteReader();
        var names = new List<string>();
        while (reader.Read()) names.Add(reader.GetString(1));
        return names;
    }

    public string? GetKnownHostFingerprint(string host, int port)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT fingerprint_sha256 FROM known_hosts WHERE host=$host AND port=$port;";
        cmd.Parameters.AddWithValue("$host", host);
        cmd.Parameters.AddWithValue("$port", port);
        return cmd.ExecuteScalar() as string;
    }

    public void SaveKnownHost(string host, int port, string fingerprintSha256)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText =
            """
            INSERT INTO known_hosts (host, port, fingerprint_sha256, updated_utc)
            VALUES ($host, $port, $fp, $updated)
            ON CONFLICT(host, port) DO UPDATE SET fingerprint_sha256=$fp, updated_utc=$updated;
            """;
        cmd.Parameters.AddWithValue("$host", host);
        cmd.Parameters.AddWithValue("$port", port);
        cmd.Parameters.AddWithValue("$fp", fingerprintSha256);
        cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.UtcDateTime.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void SaveHighlightProfile(HighlightProfile profile)
    {
        using var tx = _connection.BeginTransaction();
        using (var deleteRules = _connection.CreateCommand())
        {
            deleteRules.Transaction = tx;
            deleteRules.CommandText = "DELETE FROM highlight_rules WHERE profile_id=$id;";
            deleteRules.Parameters.AddWithValue("$id", profile.Id);
            deleteRules.ExecuteNonQuery();
        }

        using (var upsert = _connection.CreateCommand())
        {
            upsert.Transaction = tx;
            upsert.CommandText =
                """
                INSERT INTO highlight_profiles (id, name, kind, source_file_name, source_sha256, version, count, colors)
                VALUES ($id, $name, $kind, $file, $sha, $version, $count, $colors)
                ON CONFLICT(id) DO UPDATE SET
                  name=$name, kind=$kind, source_file_name=$file, source_sha256=$sha,
                  version=$version, count=$count, colors=$colors;
                """;
            upsert.Parameters.AddWithValue("$id", profile.Id);
            upsert.Parameters.AddWithValue("$name", profile.Name);
            upsert.Parameters.AddWithValue("$kind", profile.Kind.ToString());
            upsert.Parameters.AddWithValue("$file", profile.SourceFileName);
            upsert.Parameters.AddWithValue("$sha", profile.SourceSha256);
            upsert.Parameters.AddWithValue("$version", profile.Version);
            upsert.Parameters.AddWithValue("$count", profile.Count);
            upsert.Parameters.AddWithValue("$colors", profile.Colors);
            upsert.ExecuteNonQuery();
        }

        foreach (var rule in profile.Rules)
        {
            using var insert = _connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText =
                """
                INSERT INTO highlight_rules (
                  profile_id, number, keyword, description, enable, use_regex, case_sens, term_back_color,
                  text_color_index, back_color_index, bold, italic, underline, strikeout)
                VALUES (
                  $profile, $number, $keyword, $description, $enable, $regex, $case, $term,
                  $text, $back, $bold, $italic, $underline, $strike);
                """;
            insert.Parameters.AddWithValue("$profile", profile.Id);
            insert.Parameters.AddWithValue("$number", rule.Number);
            insert.Parameters.AddWithValue("$keyword", rule.Keyword);
            insert.Parameters.AddWithValue("$description", rule.Description);
            insert.Parameters.AddWithValue("$enable", rule.Enable);
            insert.Parameters.AddWithValue("$regex", rule.UseRegex);
            insert.Parameters.AddWithValue("$case", rule.CaseSens);
            insert.Parameters.AddWithValue("$term", rule.TermBackColor);
            insert.Parameters.AddWithValue("$text", rule.TextColorIndex);
            insert.Parameters.AddWithValue("$back", rule.BackColorIndex);
            insert.Parameters.AddWithValue("$bold", rule.Bold);
            insert.Parameters.AddWithValue("$italic", rule.Italic);
            insert.Parameters.AddWithValue("$underline", rule.Underline);
            insert.Parameters.AddWithValue("$strike", rule.Strikeout);
            insert.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public IReadOnlyList<(string Id, string Name)> ListHighlightProfiles()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT id, name FROM highlight_profiles ORDER BY name;";
        using var reader = cmd.ExecuteReader();
        var list = new List<(string Id, string Name)>();
        while (reader.Read()) list.Add((reader.GetString(0), reader.GetString(1)));
        return list;
    }

    public HighlightProfile LoadHighlightProfile(string profileId)
    {
        using var profileCmd = _connection.CreateCommand();
        profileCmd.CommandText =
            """
            SELECT id, name, kind, source_file_name, source_sha256, version, count, colors
            FROM highlight_profiles WHERE id=$id;
            """;
        profileCmd.Parameters.AddWithValue("$id", profileId);
        string id, name, kind, sourceFile, sha, version, count, colors;
        using (var profileReader = profileCmd.ExecuteReader())
        {
            if (!profileReader.Read()) throw new InvalidOperationException("Highlight profile not found: " + profileId);
            id = profileReader.GetString(0);
            name = profileReader.GetString(1);
            kind = profileReader.GetString(2);
            sourceFile = profileReader.GetString(3);
            sha = profileReader.GetString(4);
            version = profileReader.GetString(5);
            count = profileReader.GetString(6);
            colors = profileReader.GetString(7);
        }

        var rules = new List<HighlightRule>();
        using var ruleCmd = _connection.CreateCommand();
        ruleCmd.CommandText =
            """
            SELECT number, keyword, description, enable, use_regex, case_sens, term_back_color,
                   text_color_index, back_color_index, bold, italic, underline, strikeout
            FROM highlight_rules WHERE profile_id=$id ORDER BY number;
            """;
        ruleCmd.Parameters.AddWithValue("$id", profileId);
        using var ruleReader = ruleCmd.ExecuteReader();
        while (ruleReader.Read())
        {
            rules.Add(new HighlightRule
            {
                Number = ruleReader.GetInt32(0),
                Keyword = ruleReader.GetString(1),
                Description = ruleReader.GetString(2),
                Enable = ruleReader.GetString(3),
                UseRegex = ruleReader.GetString(4),
                CaseSens = ruleReader.GetString(5),
                TermBackColor = ruleReader.GetString(6),
                TextColorIndex = ruleReader.GetString(7),
                BackColorIndex = ruleReader.GetString(8),
                Bold = ruleReader.GetString(9),
                Italic = ruleReader.GetString(10),
                Underline = ruleReader.GetString(11),
                Strikeout = ruleReader.GetString(12)
            });
        }

        return new HighlightProfile
        {
            Id = id,
            Name = name,
            Kind = Enum.Parse<HighlightProfileKind>(kind),
            SourceFileName = sourceFile,
            SourceSha256 = sha,
            Version = version,
            Count = count,
            Colors = colors,
            Rules = rules
        };
    }

    private void Initialize()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText =
            """
            CREATE TABLE IF NOT EXISTS sessions (
              id TEXT PRIMARY KEY,
              name TEXT NOT NULL,
              folder TEXT NOT NULL,
              host TEXT NOT NULL,
              port INTEGER NOT NULL,
              username TEXT NOT NULL,
              auth_method TEXT NOT NULL,
              private_key_path TEXT,
              created_utc TEXT NOT NULL,
              updated_utc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS folders (
              name TEXT PRIMARY KEY
            );
            CREATE TABLE IF NOT EXISTS known_hosts (
              host TEXT NOT NULL,
              port INTEGER NOT NULL,
              fingerprint_sha256 TEXT NOT NULL,
              updated_utc TEXT NOT NULL,
              PRIMARY KEY (host, port)
            );
            CREATE TABLE IF NOT EXISTS highlight_profiles (
              id TEXT PRIMARY KEY,
              name TEXT NOT NULL,
              kind TEXT NOT NULL,
              source_file_name TEXT NOT NULL,
              source_sha256 TEXT NOT NULL,
              version TEXT NOT NULL,
              count TEXT NOT NULL,
              colors TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS highlight_rules (
              profile_id TEXT NOT NULL,
              number INTEGER NOT NULL,
              keyword TEXT NOT NULL,
              description TEXT NOT NULL,
              enable TEXT NOT NULL,
              use_regex TEXT NOT NULL,
              case_sens TEXT NOT NULL,
              term_back_color TEXT NOT NULL,
              text_color_index TEXT NOT NULL,
              back_color_index TEXT NOT NULL,
              bold TEXT NOT NULL,
              italic TEXT NOT NULL,
              underline TEXT NOT NULL,
              strikeout TEXT NOT NULL,
              PRIMARY KEY (profile_id, number)
            );
            """;
        cmd.ExecuteNonQuery();
        EnsureSessionColumn("protocol", "TEXT NOT NULL DEFAULT 'Ssh'");
        EnsureSessionColumn("serial_port", "TEXT NOT NULL DEFAULT ''");
        EnsureSessionColumn("baud_rate", "INTEGER NOT NULL DEFAULT 115200");
    }

    private void EnsureSessionColumn(string name, string definition)
    {
        if (SessionColumnNames().Any(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase))) return;
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "ALTER TABLE sessions ADD COLUMN " + name + " " + definition + ";";
        cmd.ExecuteNonQuery();
    }
}
