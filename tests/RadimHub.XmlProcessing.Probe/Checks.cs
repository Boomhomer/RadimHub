using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.XPath;
using Microsoft.Data.Sqlite;
using static Database;

internal static class Checks
{
    static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidDataException($"Expected {typeof(T).Name}");
    }

    static void Xml()
    {
        string xml = "<feed xmlns='urn:probe' xmlns:p='urn:other'><r code='0007'><title>ab<![CDATA[&]]><b>cd</b></title><p:title/><body>"
            + new string('z', 4_000_000) + "</body></r></feed>";
        byte[] bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(xml)).ToArray();
        using var data = new MemoryStream(bytes);
        var result = XmlScan.Read(data, true, (code, title) => Require(code == "0007" && title == "ab&cd"));
        Require(result.Records == 1 && result.Paths == 9 && result.Hash == Convert.ToHexString(SHA256.HashData(bytes)));
        void Parse(string text) => XmlScan.Read(new MemoryStream(Encoding.UTF8.GetBytes(text)), true);
        Expect<XmlException>(() => Parse("<!DOCTYPE a [<!ENTITY x SYSTEM 'file:///unused'>]><a>&x;</a>"));
        Expect<XmlException>(() => Parse("<!DOCTYPE a [<!ENTITY x 'abc'>]><a>&x;</a>"));
        Expect<InvalidDataException>(() => Parse(string.Concat(Enumerable.Repeat("<a>",130)) + string.Concat(Enumerable.Repeat("</a>",130))));
        Expect<InvalidDataException>(() => Parse("<feed xmlns='urn:probe'><r><title>" + new string('a',5000) + "</title></r></feed>"));

        // A bounded record is the only materialization boundary for fallback XPath.
        static XPathNavigator Map(byte[] record)
        {
            if (record.Length > 65536) throw new InvalidDataException("XPath subtree quota");
            using var reader = XmlReader.Create(new MemoryStream(record), XmlScan.Settings());
            return new XPathDocument(reader).CreateNavigator().SelectSingleNode("/*")!;
        }
        var node = Map("<r code='0007'><v type='a'>01</v><v type='a'>02</v><v type='b'>03</v></r>"u8.ToArray());
        Require(node.SelectSingleNode("@code")!.Value == "0007");
        Require(node.Select("v[@type='a']").Count == 2 && node.SelectSingleNode("v[last()]")!.Value == "03");
        Expect<InvalidDataException>(() => Map(bytes));
    }

    internal static void CrashWriter(string path)
    {
        using (File.Open(path, FileMode.CreateNew)) { }
        using var db = Open(path);
        db.Query("PRAGMA journal_mode=WAL");
        db.Query("CREATE TABLE active(g INTEGER); INSERT INTO active VALUES(1)");
        using var tx = db.BeginTransaction();
        db.Query("UPDATE active SET g=2", tx);
        Environment.Exit(73); // End without disposing the writer or committing activation.
    }

    static void CrashRecovery(string dir)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add("crash-writer");
        start.ArgumentList.Add(Path.GetFileName(dir));
        using var child = Process.Start(start)!;
        child.WaitForExit();
        Require(child.ExitCode == 73);
        using var reopened = Open(Path.Combine(dir, "crash.db"));
        Require((long)reopened.Query("SELECT g FROM active")! == 1);
        Require(Equals(reopened.Query("PRAGMA integrity_check"), "ok"));
    }

    public static void Run(string dir)
    {
        Xml();
        CrashRecovery(dir);
        string path = Path.Combine(dir, "checks.db");
        using var db = Open(path);
        Create(db);
        using var observer = Open(path);
        db.Query("CREATE TABLE active(g INTEGER); INSERT INTO active VALUES(1)");
        using (var tx = db.BeginTransaction())
        {
            db.Query("UPDATE active SET g=2", tx);
            Require((long)observer.Query("SELECT g FROM active")! == 1);
            tx.Rollback();
        }
        using (var tx = db.BeginTransaction())
        {
            db.Query("UPDATE active SET g=2", tx);
            using var snapshot = observer.BeginTransaction(deferred: true);
            Require((long)observer.Query("SELECT g FROM active", snapshot)! == 1);
            tx.Commit();
            Require((long)observer.Query("SELECT g FROM active", snapshot)! == 1);
            snapshot.Commit();
        }
        Require((long)observer.Query("SELECT g FROM active")! == 2);
        long pages = (long)db.Query("PRAGMA page_count")!;
        db.Query($"PRAGMA max_page_count={pages}");
        try
        {
            using var update = db.BeginTransaction();
            db.Query("UPDATE active SET g=3", update);
            db.Query("INSERT INTO records(code,title) VALUES ('full',zeroblob(1048576))", update);
            throw new InvalidDataException("Expected SQLITE_FULL");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 13) { }
        using (var reopened = Open(path))
            Require((long)reopened.Query("SELECT g FROM active")! == 2 && Equals(reopened.Query("PRAGMA integrity_check"),"ok"));
        db.Query("PRAGMA max_page_count=1073741823");
        double Write(bool batch)
        {
            var clock = Stopwatch.StartNew();
            using var tx = batch ? db.BeginTransaction() : null;
            using var cmd = Writer(db, tx);
            for (int i = 0; i < 500; i++)
            {
                cmd.Parameters[0].Value = $"{batch}-{i}";
                cmd.Parameters[1].Value = "blueberry product";
                cmd.ExecuteNonQuery();
            }
            tx?.Commit();
            return clock.Elapsed.TotalMilliseconds;
        }
        double individualMs = Write(false), batchMs = Write(true);
        Require((long)db.Query("SELECT count(*) FROM search WHERE search MATCH 'blue*'")! == 1000);
        Require((long)db.Query("SELECT count(*) FROM records WHERE instr(title,'ueber')>0")! == 1000);
        db.Query("CREATE VIRTUAL TABLE tri USING fts5(title,tokenize='trigram'); INSERT INTO tri VALUES ('blueberry')");
        Require((long)db.Query("SELECT count(*) FROM tri WHERE tri MATCH 'ueber'")! == 1);

        string file = Path.Combine(dir, "cancel.xml");
        XmlScan.Generate(file, 10_000_000);
        // Replay an ordinal against the same immutable open snapshot, independent of the source path.
        using (var snapshot = File.OpenRead(file))
        using (var reader = XmlReader.Create(snapshot, XmlScan.Settings()))
        {
            int ordinal = 0;
            while (reader.Read())
                if (reader.Depth == 1 && reader.IsStartElement("r", XmlScan.FeedNs) && ++ordinal == 1000)
                    break;
            Require(ordinal == 1000 && reader.GetAttribute("code") == "00000999");
        }
        using var cancel = new CancellationTokenSource();
        using var started = new ManualResetEventSlim();
        var worker = Task.Run(() =>
        {
            using var connection = Open(path);
            using var tx = connection.BeginTransaction();
            using var cmd = Writer(connection, tx);
            using var input = File.OpenRead(file);
            XmlScan.Read(input, true, (code,title) =>
            {
                cmd.Parameters[0].Value = code;
                cmd.Parameters[1].Value = title;
                cmd.ExecuteNonQuery();
                started.Set();
            }, cancel.Token);
            tx.Commit();
        });
        Require(started.Wait(TimeSpan.FromSeconds(5)));
        var stop = Stopwatch.StartNew();
        cancel.Cancel();
        Expect<OperationCanceledException>(() => worker.GetAwaiter().GetResult());
        double cancelMs = stop.Elapsed.TotalMilliseconds;
        Require((long)db.Query("SELECT count(*) FROM records")! == 1000);
        Console.WriteLine(JsonSerializer.Serialize(new { checks = "passed", sqlite = db.ServerVersion,
            nativeSource = db.Query("SELECT sqlite_source_id()"), individualMs, batchMs, cancelMs }));
    }
}
