using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using RadimHub.Restore;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>A content to store: its bytes and, for an image too large to be drawn directly, a reduced preview.</summary>
public sealed record MediaContent(string Type, byte[] Data, byte[]? Preview = null)
{
    public string Sha256 { get; } = Convert.ToHexStringLower(SHA256.HashData(Data));
}

/// <summary>
/// The images and files of the notes in one SQLite file, each content once under its SHA-256 (MEM-RC). It lies in its own folder, so a
/// restore can replace that folder as a whole, below a parent private to the user as Backup V2 requires. The file is created
/// with the first content. Every operation opens and closes it and the DELETE journal leaves nothing beside it. A damaged,
/// unknown or newer file is never changed: reads return nothing, writes say why.
/// A content is written before the note that uses it, so an interruption leaves at most an unused content.
/// </summary>
public sealed class MemoirMediaStore
{
    public const string FolderName = "media", FileName = "media.db";
    public const int SchemaVersion = 1;
    /// <summary>An unused content stays this long, so an undo and a restore of older notes still find it.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    private const string Schema = """
        CREATE TABLE content(sha256 TEXT PRIMARY KEY, type TEXT NOT NULL, data BLOB NOT NULL, preview BLOB, unused_since INTEGER);
        PRAGMA user_version = 1;
        """;
    private readonly Func<IDisposable>? _enterWriter;

    /// <param name="directory">The module's data directory.</param>
    /// <param name="enterWriter">The shared restore gate; a busy gate refuses only the current write.</param>
    public MemoirMediaStore(string directory, Func<IDisposable>? enterWriter = null)
        : this(new FileInfo(Path.Combine(ParentOf(directory), FolderName, FileName))) => _enterWriter = enterWriter;

    private MemoirMediaStore(FileInfo file) => FilePath = file.FullName;

    /// <summary>The private folder that holds the database folder, and the snapshots of running backups.</summary>
    internal static string ParentOf(string directory) => Path.Combine(directory, "managed");

    public string FilePath { get; }
    private bool Exists => File.Exists(FilePath) && new FileInfo(FilePath).Length > 0;

    /// <summary>A restore may replace the file now: nothing is read or written until it ends.</summary>
    internal bool Paused { get; set; }
    /// <summary>Test seam: throws before the commit to simulate a failing disk.</summary>
    internal Func<Exception?>? FailNextWrite { get; set; }

    /// <summary>Stores a content; one that is there already is only marked as used. False with a reason when it cannot be written.</summary>
    public bool Put(MediaContent content, out string? error) => Write(connection => Execute(connection,
        "INSERT INTO content(sha256, type, data, preview) VALUES($1, $2, $3, $4) ON CONFLICT(sha256) DO UPDATE SET unused_since = NULL",
        content.Sha256, content.Type, content.Data, content.Preview), out error);

    /// <summary>The whole content or its preview (the content itself when it needs none). Null when it is missing or cannot be read.</summary>
    public byte[]? Read(string sha256, bool preview = false)
    {
        if (Paused || !Exists) return null;
        try
        {
            using SqliteConnection connection = Connect(SqliteOpenMode.ReadOnly);
            if (Version(connection) != SchemaVersion) return null;
            using SqliteCommand command = Command(connection, preview ? "SELECT ifnull(preview, data) FROM content WHERE sha256 = $1"
                : "SELECT data FROM content WHERE sha256 = $1", sha256);
            return command.ExecuteScalar() as byte[];
        }
        catch (Exception exception) when (IsStorageError(exception)) { return null; }
    }

    /// <summary>False only when the content is surely missing; nothing is known while a restore runs.</summary>
    public bool Has(string sha256) => Paused || Ask("SELECT count(*) FROM content WHERE sha256 = $1", 0, sha256) > 0;

    /// <summary>The size of all stored contents in bytes.</summary>
    public long TotalBytes() => Ask("SELECT ifnull(sum(length(data)), 0) FROM content", 0);

    private long Ask(string sql, long otherwise, params object?[] values)
    {
        if (Paused || !Exists) return otherwise;
        try
        {
            using SqliteConnection connection = Connect(SqliteOpenMode.ReadOnly);
            if (Version(connection) != SchemaVersion) return otherwise;
            using SqliteCommand command = Command(connection, sql, values);
            return command.ExecuteScalar() is long value ? value : otherwise;
        }
        catch (Exception exception) when (IsStorageError(exception)) { return otherwise; }
    }

    /// <summary>
    /// Marks the contents no note uses and removes those that were unused for the whole <see cref="Retention"/>. The caller
    /// passes the contents of notes that were read without an error. Returns the number of removed contents.
    /// </summary>
    internal int Clean(IReadOnlySet<string> used, DateTimeOffset now)
    {
        if (Paused || !Exists) return 0;
        try
        {
            List<(string Sha, long? Since)> all;
            using (SqliteConnection connection = Connect(SqliteOpenMode.ReadOnly))
            {
                if (Version(connection) != SchemaVersion) return 0;
                all = Query(connection, "SELECT sha256, unused_since FROM content", row => (row.GetString(0), row.IsDBNull(1) ? (long?)null : row.GetInt64(1)));
            }
            long time = now.ToUnixTimeSeconds(), limit = time - (long)Retention.TotalSeconds;
            string[] back = [.. all.Where(item => item.Since is not null && used.Contains(item.Sha)).Select(item => item.Sha)],
                left = [.. all.Where(item => item.Since is null && !used.Contains(item.Sha)).Select(item => item.Sha)],
                old = [.. all.Where(item => item.Since < limit && !used.Contains(item.Sha)).Select(item => item.Sha)];
            if (back.Length + left.Length + old.Length == 0) return 0;
            int removed = 0;
            bool done = Write(connection =>
            {
                removed = 0;
                foreach (string sha in back) Execute(connection, "UPDATE content SET unused_since = NULL WHERE sha256 = $1", sha);
                foreach (string sha in left) Execute(connection, "UPDATE content SET unused_since = $2 WHERE sha256 = $1", sha, time);
                // The condition again: the content may have been used since it was listed.
                foreach (string sha in old) removed += Execute(connection, "DELETE FROM content WHERE sha256 = $1 AND unused_since < $2", sha, limit);
            }, out _);
            if (!done) return 0;
            // The file and every backup shrink by the removed contents.
            if (removed > 0) Maintain(connection => Execute(connection, "VACUUM"));
            return removed;
        }
        catch (Exception exception) when (IsStorageError(exception)) { return 0; }
    }

    // ---- Backup and restore ----------------------------------------------------------------------------------------

    /// <summary>
    /// Writes a consistent snapshot into a new file, also while another write runs; without any content an empty database.
    /// Throws <see cref="InvalidDataException"/> when the file is damaged.
    /// </summary>
    internal void CopyTo(string path)
    {
        var copy = new MemoirMediaStore(new FileInfo(path));
        try
        {
            using SqliteConnection target = copy.Connect(SqliteOpenMode.ReadWriteCreate);
            if (!Exists) Execute(target, Schema);
            else
            {
                // Writable, because only that lets SQLite roll back a write interrupted by a crash.
                using (SqliteConnection check = Connect(SqliteOpenMode.ReadWrite)) RequireUsable(check);
                using SqliteConnection source = Connect(SqliteOpenMode.ReadOnly);
                // The copy itself does not wait for a running write, so a read lock is taken first; the first read waits for it.
                using SqliteTransaction transaction = source.BeginTransaction(deferred: true);
                Version(source);
                source.BackupDatabase(target);
            }
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is 11 or 26) { throw new InvalidDataException(Damaged, exception); } // SQLITE_CORRUPT, SQLITE_NOTADB
        catch (Exception exception) when (IsStorageError(exception)) { throw new IOException("Obrázky Memoiru se nepodařilo přečíst. " + exception.Message, exception); }
        _ = Contents(path);
    }

    /// <summary>
    /// The contents of a file that is only read, after the complete check a file from a backup needs: version, integrity,
    /// exactly the expected table and data that match their SHA-256. Throws <see cref="InvalidDataException"/> otherwise.
    /// </summary>
    internal static IReadOnlyList<(string Sha256, string Type, long Bytes)> Contents(string path)
    {
        var store = new MemoirMediaStore(new FileInfo(path));
        try
        {
            using SqliteConnection connection = store.Connect(SqliteOpenMode.ReadOnly), model = new("Data Source=:memory:;Pooling=False");
            RequireUsable(connection);
            model.Open();
            Execute(model, Schema);
            if (!Tables(connection).SequenceEqual(Tables(model))) throw new InvalidDataException("Databáze obrázků Memoiru nemá očekávané tabulky.");
            var contents = new List<(string, string, long)>();
            using SqliteCommand command = Command(connection, "SELECT sha256, type, data FROM content ORDER BY sha256");
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                byte[] data = reader.GetFieldValue<byte[]>(2);
                if (Convert.ToHexStringLower(SHA256.HashData(data)) != reader.GetString(0)) throw new InvalidDataException(Damaged);
                contents.Add((reader.GetString(0), reader.GetString(1), data.Length));
            }
            return contents;
        }
        catch (Exception exception) when (exception is SqliteException or InvalidCastException) { throw new InvalidDataException(Damaged, exception); }
    }

    private const string Damaged = "Databáze obrázků Memoiru je poškozená.";

    private static void RequireUsable(SqliteConnection connection)
    {
        long version = Version(connection);
        if (version > SchemaVersion) throw new InvalidDataException("Obrázky uložila novější verze Memoiru.");
        if (version < 1) throw new InvalidDataException("Soubor není databáze obrázků Memoiru.");
        using SqliteCommand check = Command(connection, "PRAGMA quick_check(1)");
        if (check.ExecuteScalar() as string != "ok") throw new InvalidDataException(Damaged);
    }

    private static List<string> Tables(SqliteConnection connection) =>
        Query(connection, "SELECT type || ' ' || name || ' ' || ifnull(sql, '') FROM sqlite_master ORDER BY type, name", row => row.GetString(0));

    // ---- SQLite ----------------------------------------------------------------------------------------------------

    private bool Write(Action<SqliteConnection> write, out string? error)
    {
        const string busy = "Zápis obrázků je zablokovaný probíhající nebo dokončenou obnovou dat.";
        if (Paused) { error = busy; return false; }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException) { error = busy; return false; }
        using (lease)
        {
            try
            {
                CreateFolders();
                using SqliteConnection connection = Connect(SqliteOpenMode.ReadWriteCreate);
                using SqliteTransaction transaction = connection.BeginTransaction();
                // user_version is written in the same transaction, so an interrupted creation leaves an empty file that is created again.
                if (Version(connection) == 0 && Tables(connection).Count == 0) Execute(connection, Schema);
                if (Version(connection) != SchemaVersion) { error = "Databázi obrázků uložila jiná verze Memoiru. Soubor zůstal beze změny: " + FilePath; return false; }
                write(connection);
                if (FailNextWrite?.Invoke() is { } failure) { FailNextWrite = null; throw failure; }
                transaction.Commit();
                error = null;
                return true;
            }
            catch (Exception exception) when (IsStorageError(exception))
            {
                error = "Obsah se nepodařilo uložit. " + exception.Message;
                return false;
            }
        }
    }

    /// <summary>A command that cannot run in a transaction.</summary>
    private void Maintain(Action<SqliteConnection> run)
    {
        try
        {
            using IDisposable? lease = _enterWriter?.Invoke();
            using SqliteConnection connection = Connect(SqliteOpenMode.ReadWrite);
            run(connection);
        }
        catch (Exception exception) when (IsStorageError(exception) || exception is InvalidOperationException) { }
    }

    private void CreateFolders()
    {
        string folder = Path.GetDirectoryName(FilePath)!;
        if (Directory.Exists(folder)) return;
        // Private from the beginning, because a restore cannot change the permissions of a folder that already exists.
        string parent = Path.GetDirectoryName(folder)!;
        if (!Directory.Exists(parent))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(parent)!);
            RestoreGate.EnsurePrivateRoot(parent);
        }
        Directory.CreateDirectory(folder);
    }

    private static bool IsStorageError(Exception exception) =>
        exception is SqliteException or IOException or UnauthorizedAccessException or System.Security.SecurityException;

    private SqliteConnection Connect(SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = FilePath, Mode = mode, Pooling = false, DefaultTimeout = 5
        }.ToString());
        try
        {
            connection.Open();
            if (mode == SqliteOpenMode.ReadWriteCreate) Execute(connection, "PRAGMA journal_mode = DELETE");
            return connection;
        }
        catch { connection.Dispose(); throw; }
    }

    private static long Version(SqliteConnection connection)
    {
        using SqliteCommand command = Command(connection, "PRAGMA user_version");
        return (long)command.ExecuteScalar()!;
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, params object?[] values)
    {
        // CreateCommand also takes over the running transaction of the connection.
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        for (int i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$" + (i + 1), values[i] ?? DBNull.Value);
        return command;
    }

    private static int Execute(SqliteConnection connection, string sql, params object?[] values)
    {
        using SqliteCommand command = Command(connection, sql, values);
        return command.ExecuteNonQuery();
    }

    private static List<T> Query<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> map)
    {
        using SqliteCommand command = Command(connection, sql);
        using SqliteDataReader reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }
}
