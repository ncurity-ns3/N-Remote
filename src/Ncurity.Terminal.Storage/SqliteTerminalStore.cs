using System.Text.Json;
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
            INSERT INTO sessions (id, name, folder, host, port, username, auth_method, private_key_path, protocol, serial_port, baud_rate, favorite, encoding, jump_host, jump_port, jump_username, proxy_host, proxy_port, local_forward, remote_forward, theme, created_utc, updated_utc)
            VALUES ($id, $name, $folder, $host, $port, $username, $auth, $key, $protocol, $serial, $baud, $favorite, $encoding, $jumpHost, $jumpPort, $jumpUser, $proxyHost, $proxyPort, $localForward, $remoteForward, $theme, $created, $updated)
            ON CONFLICT(id) DO UPDATE SET
              name=$name, folder=$folder, host=$host, port=$port, username=$username,
              auth_method=$auth, private_key_path=$key, protocol=$protocol, serial_port=$serial, baud_rate=$baud,
              favorite=$favorite, encoding=$encoding, jump_host=$jumpHost, jump_port=$jumpPort, jump_username=$jumpUser,
              proxy_host=$proxyHost, proxy_port=$proxyPort, local_forward=$localForward, remote_forward=$remoteForward, theme=$theme, updated_utc=$updated;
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
        cmd.Parameters.AddWithValue("$baud", session.BaudRate <= 0 ? 19200 : session.BaudRate);
        cmd.Parameters.AddWithValue("$favorite", session.Favorite ? 1 : 0);
        cmd.Parameters.AddWithValue("$encoding", string.IsNullOrWhiteSpace(session.Encoding) ? "utf-8" : session.Encoding);
        cmd.Parameters.AddWithValue("$jumpHost", session.JumpHost ?? "");
        cmd.Parameters.AddWithValue("$jumpPort", session.JumpPort <= 0 ? 22 : session.JumpPort);
        cmd.Parameters.AddWithValue("$jumpUser", session.JumpUsername ?? "");
        cmd.Parameters.AddWithValue("$proxyHost", session.ProxyHost ?? "");
        cmd.Parameters.AddWithValue("$proxyPort", session.ProxyPort);
        cmd.Parameters.AddWithValue("$localForward", session.LocalForward ?? "");
        cmd.Parameters.AddWithValue("$remoteForward", session.RemoteForward ?? "");
        cmd.Parameters.AddWithValue("$theme", session.Theme ?? "");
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
            SELECT id, name, folder, host, port, username, auth_method, private_key_path, created_utc, updated_utc, protocol, serial_port, baud_rate,
                   favorite, encoding, jump_host, jump_port, jump_username, proxy_host, proxy_port, local_forward, remote_forward, theme
            FROM sessions ORDER BY favorite DESC, name;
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
                BaudRate = reader.FieldCount > 12 && !reader.IsDBNull(12) ? reader.GetInt32(12) : 19200,
                Favorite = reader.FieldCount > 13 && !reader.IsDBNull(13) && reader.GetInt32(13) != 0,
                Encoding = reader.FieldCount > 14 && !reader.IsDBNull(14) && !string.IsNullOrWhiteSpace(reader.GetString(14)) ? reader.GetString(14) : "utf-8",
                JumpHost = reader.FieldCount > 15 && !reader.IsDBNull(15) ? reader.GetString(15) : "",
                JumpPort = reader.FieldCount > 16 && !reader.IsDBNull(16) ? reader.GetInt32(16) : 22,
                JumpUsername = reader.FieldCount > 17 && !reader.IsDBNull(17) ? reader.GetString(17) : "",
                ProxyHost = reader.FieldCount > 18 && !reader.IsDBNull(18) ? reader.GetString(18) : "",
                ProxyPort = reader.FieldCount > 19 && !reader.IsDBNull(19) ? reader.GetInt32(19) : 0,
                LocalForward = reader.FieldCount > 20 && !reader.IsDBNull(20) ? reader.GetString(20) : "",
                RemoteForward = reader.FieldCount > 21 && !reader.IsDBNull(21) ? reader.GetString(21) : "",
                Theme = reader.FieldCount > 22 && !reader.IsDBNull(22) ? reader.GetString(22) : ""
            });
        }
        return list;
    }

    public IReadOnlyList<string> ListFolders()
    {
        var ordered = new List<string>();
        var seen = new HashSet<string>(StringComparer.CurrentCulture);
        using (var folderCmd = _connection.CreateCommand())
        {
            folderCmd.CommandText = "SELECT name FROM folders ORDER BY sort_order, name;";
            using var reader = folderCmd.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(0);
                if (seen.Add(name)) ordered.Add(name);
            }
        }

        var extras = new List<string>();
        foreach (var session in ListSessions())
        {
            if (string.IsNullOrWhiteSpace(session.Folder)) continue;
            if (seen.Add(session.Folder)) extras.Add(session.Folder);
        }
        extras.Sort(StringComparer.CurrentCulture);
        ordered.AddRange(extras);
        return ordered;
    }

    public void SaveFolder(string name)
    {
        var folder = name.Trim();
        if (folder.Length == 0) throw new InvalidOperationException("폴더 이름이 비어 있습니다.");
        using var cmd = _connection.CreateCommand();
        cmd.CommandText =
            """
            INSERT OR IGNORE INTO folders (name, sort_order)
            VALUES ($name, (SELECT COALESCE(MAX(sort_order), -1) + 1 FROM folders));
            """;
        cmd.Parameters.AddWithValue("$name", folder);
        cmd.ExecuteNonQuery();
    }

    public void MoveFolder(string name, int newIndex)
    {
        var folder = name.Trim();
        if (folder.Length == 0) throw new InvalidOperationException("폴더 이름이 비어 있습니다.");
        SaveFolder(folder);
        var names = ListFolders().ToList();
        var current = names.FindIndex(item => string.Equals(item, folder, StringComparison.CurrentCulture));
        if (current < 0) throw new InvalidOperationException("폴더를 찾지 못했습니다.");
        names.RemoveAt(current);
        var target = Math.Clamp(newIndex, 0, names.Count);
        names.Insert(target, folder);
        SetFolderOrder(names);
    }

    public void SetFolderOrder(IReadOnlyList<string> names)
    {
        using var tx = _connection.BeginTransaction();
        for (var i = 0; i < names.Count; i++)
        {
            var folder = names[i].Trim();
            if (folder.Length == 0) continue;
            using (var insert = _connection.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = "INSERT OR IGNORE INTO folders (name, sort_order) VALUES ($name, $order);";
                insert.Parameters.AddWithValue("$name", folder);
                insert.Parameters.AddWithValue("$order", i);
                insert.ExecuteNonQuery();
            }
            using var update = _connection.CreateCommand();
            update.Transaction = tx;
            update.CommandText = "UPDATE folders SET sort_order=$order WHERE name=$name;";
            update.Parameters.AddWithValue("$order", i);
            update.Parameters.AddWithValue("$name", folder);
            update.ExecuteNonQuery();
        }
        tx.Commit();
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
        using (var rename = _connection.CreateCommand())
        {
            rename.Transaction = tx;
            rename.CommandText = "UPDATE folders SET name=$to WHERE name=$from;";
            rename.Parameters.AddWithValue("$to", to);
            rename.Parameters.AddWithValue("$from", from);
            if (rename.ExecuteNonQuery() == 0)
            {
                using var insert = _connection.CreateCommand();
                insert.Transaction = tx;
                insert.CommandText =
                    """
                    INSERT OR IGNORE INTO folders (name, sort_order)
                    VALUES ($to, (SELECT COALESCE(MAX(sort_order), -1) + 1 FROM folders));
                    """;
                insert.Parameters.AddWithValue("$to", to);
                insert.ExecuteNonQuery();
            }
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
                insert.CommandText =
                    """
                    INSERT OR IGNORE INTO folders (name, sort_order)
                    VALUES ($name, (SELECT COALESCE(MAX(sort_order), -1) + 1 FROM folders));
                    """;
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

    public void DeleteHighlightProfile(string profileId)
    {
        using var tx = _connection.BeginTransaction();
        using (var deleteRules = _connection.CreateCommand())
        {
            deleteRules.Transaction = tx;
            deleteRules.CommandText = "DELETE FROM highlight_rules WHERE profile_id=$id;";
            deleteRules.Parameters.AddWithValue("$id", profileId);
            deleteRules.ExecuteNonQuery();
        }
        using (var deleteProfile = _connection.CreateCommand())
        {
            deleteProfile.Transaction = tx;
            deleteProfile.CommandText = "DELETE FROM highlight_profiles WHERE id=$id;";
            deleteProfile.Parameters.AddWithValue("$id", profileId);
            deleteProfile.ExecuteNonQuery();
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
              name TEXT PRIMARY KEY,
              sort_order INTEGER NOT NULL DEFAULT 0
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
        EnsureSessionColumn("favorite", "INTEGER NOT NULL DEFAULT 0");
        EnsureSessionColumn("encoding", "TEXT NOT NULL DEFAULT 'utf-8'");
        EnsureSessionColumn("jump_host", "TEXT NOT NULL DEFAULT ''");
        EnsureSessionColumn("jump_port", "INTEGER NOT NULL DEFAULT 22");
        EnsureSessionColumn("jump_username", "TEXT NOT NULL DEFAULT ''");
        EnsureSessionColumn("proxy_host", "TEXT NOT NULL DEFAULT ''");
        EnsureSessionColumn("proxy_port", "INTEGER NOT NULL DEFAULT 0");
        EnsureSessionColumn("local_forward", "TEXT NOT NULL DEFAULT ''");
        EnsureSessionColumn("remote_forward", "TEXT NOT NULL DEFAULT ''");
        EnsureSessionColumn("theme", "TEXT NOT NULL DEFAULT ''");
        EnsureFolderOrder();
    }

    private void EnsureFolderOrder()
    {
        if (!FolderColumnNames().Any(c => string.Equals(c, "sort_order", StringComparison.OrdinalIgnoreCase)))
        {
            using var alter = _connection.CreateCommand();
            alter.CommandText = "ALTER TABLE folders ADD COLUMN sort_order INTEGER NOT NULL DEFAULT 0;";
            alter.ExecuteNonQuery();
        }

        var names = new List<string>();
        using (var cmd = _connection.CreateCommand())
        {
            cmd.CommandText = "SELECT name, sort_order FROM folders ORDER BY name;";
            using var reader = cmd.ExecuteReader();
            var orders = new HashSet<int>();
            var needsBackfill = false;
            while (reader.Read())
            {
                names.Add(reader.GetString(0));
                var order = reader.GetInt32(1);
                if (!orders.Add(order)) needsBackfill = true;
            }
            if (names.Count > 1 && orders.Count == 1 && orders.Contains(0)) needsBackfill = true;
            if (!needsBackfill) return;
        }

        names.Sort(StringComparer.CurrentCulture);
        SetFolderOrder(names);
    }

    private IReadOnlyList<string> FolderColumnNames()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "PRAGMA table_info(folders);";
        using var reader = cmd.ExecuteReader();
        var names = new List<string>();
        while (reader.Read()) names.Add(reader.GetString(1));
        return names;
    }

    public void SetFavorite(string sessionId, bool favorite)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "UPDATE sessions SET favorite=$favorite, updated_utc=$updated WHERE id=$id;";
        cmd.Parameters.AddWithValue("$favorite", favorite ? 1 : 0);
        cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$id", sessionId);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("세션을 찾지 못했습니다.");
    }

    public string ExportSessionsJson()
    {
        var payload = new SessionExportFile
        {
            Folders = ListFolders().ToList(),
            Sessions = ListSessions().Select(SessionExportItem.From).ToList()
        };
        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    public int ImportSessionsJson(string json)
    {
        var payload = JsonSerializer.Deserialize<SessionExportFile>(json)
            ?? throw new InvalidOperationException("세션 파일을 읽지 못했습니다.");
        foreach (var folder in payload.Folders)
        {
            if (!string.IsNullOrWhiteSpace(folder)) SaveFolder(folder);
        }

        var count = 0;
        foreach (var item in payload.Sessions)
        {
            SaveSession(item.ToProfile());
            count++;
        }
        return count;
    }

    private void EnsureSessionColumn(string name, string definition)
    {
        if (SessionColumnNames().Any(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase))) return;
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "ALTER TABLE sessions ADD COLUMN " + name + " " + definition + ";";
        cmd.ExecuteNonQuery();
    }
}

internal sealed class SessionExportFile
{
    public List<string> Folders { get; set; } = [];
    public List<SessionExportItem> Sessions { get; set; } = [];
}

internal sealed class SessionExportItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string Username { get; set; } = "";
    public string AuthMethod { get; set; } = "KeyboardInteractiveThenPassword";
    public string? PrivateKeyPath { get; set; }
    public string Protocol { get; set; } = "Ssh";
    public string SerialPort { get; set; } = "";
    public int BaudRate { get; set; } = 19200;
    public bool Favorite { get; set; }
    public string Encoding { get; set; } = "utf-8";
    public string JumpHost { get; set; } = "";
    public int JumpPort { get; set; } = 22;
    public string JumpUsername { get; set; } = "";
    public string ProxyHost { get; set; } = "";
    public int ProxyPort { get; set; }
    public string LocalForward { get; set; } = "";
    public string RemoteForward { get; set; } = "";
    public string Theme { get; set; } = "";

    public static SessionExportItem From(SessionProfile session) => new()
    {
        Id = session.Id,
        Name = session.Name,
        Folder = session.Folder,
        Host = session.Host,
        Port = session.Port,
        Username = session.Username,
        AuthMethod = session.AuthMethod.ToString(),
        PrivateKeyPath = session.PrivateKeyPath,
        Protocol = session.Protocol.ToString(),
        SerialPort = session.SerialPort,
        BaudRate = session.BaudRate,
        Favorite = session.Favorite,
        Encoding = session.Encoding,
        JumpHost = session.JumpHost,
        JumpPort = session.JumpPort,
        JumpUsername = session.JumpUsername,
        ProxyHost = session.ProxyHost,
        ProxyPort = session.ProxyPort,
        LocalForward = session.LocalForward,
        RemoteForward = session.RemoteForward,
        Theme = session.Theme
    };

    public SessionProfile ToProfile()
    {
        var now = DateTimeOffset.UtcNow;
        return new SessionProfile
        {
            Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id,
            Name = Name,
            Folder = Folder,
            Host = Host,
            Port = Port,
            Username = Username,
            AuthMethod = Enum.TryParse<SessionAuthMethod>(AuthMethod, out var auth) ? auth : SessionAuthMethod.KeyboardInteractiveThenPassword,
            PrivateKeyPath = PrivateKeyPath,
            Protocol = Enum.TryParse<SessionProtocol>(Protocol, out var protocol) ? protocol : SessionProtocol.Ssh,
            SerialPort = SerialPort,
            BaudRate = BaudRate <= 0 ? 19200 : BaudRate,
            Favorite = Favorite,
            Encoding = string.IsNullOrWhiteSpace(Encoding) ? "utf-8" : Encoding,
            JumpHost = JumpHost,
            JumpPort = JumpPort <= 0 ? 22 : JumpPort,
            JumpUsername = JumpUsername,
            ProxyHost = ProxyHost,
            ProxyPort = ProxyPort,
            LocalForward = LocalForward,
            RemoteForward = RemoteForward,
            Theme = Theme ?? "",
            CreatedUtc = now,
            UpdatedUtc = now
        };
    }
}
