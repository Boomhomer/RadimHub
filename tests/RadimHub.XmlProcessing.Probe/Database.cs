using Microsoft.Data.Sqlite;

internal static class Database
{
    public static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    public static object? Query(this SqliteConnection db, string sql, SqliteTransaction? tx = null)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.Transaction = tx;
        return command.ExecuteScalar();
    }

    public static void Create(SqliteConnection db)
    {
        Require(Equals(db.Query("PRAGMA journal_mode=WAL"), "wal"));
        db.Query("""
            CREATE TABLE records(id INTEGER PRIMARY KEY, code TEXT UNIQUE, title TEXT);
            CREATE VIRTUAL TABLE search USING fts5(title);
            """);
    }

    public static void Require(bool test)
    {
        if (!test) throw new InvalidDataException("Probe assertion failed");
    }

    public static SqliteCommand Writer(SqliteConnection db, SqliteTransaction? tx)
    {
        var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO records(code,title) VALUES ($code,$title);
            INSERT INTO search(rowid,title) VALUES (last_insert_rowid(),$title);
            """;
        cmd.Parameters.Add("$code", SqliteType.Text);
        cmd.Parameters.Add("$title", SqliteType.Text);
        cmd.Prepare();
        return cmd;
    }
}
