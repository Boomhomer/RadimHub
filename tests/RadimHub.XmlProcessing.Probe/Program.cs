using System.Diagnostics;
using System.Text.Json;
using static Database;

var root = Directory.GetCurrentDirectory();
if (!File.Exists(Path.Combine(root, "AGENTS.md")) || !Directory.Exists(Path.Combine(root, ".git")))
    throw new InvalidOperationException("Run from the repository root");
bool child = args.Length == 2 && args[0] == "crash-writer" && Guid.TryParseExact(args[1], "N", out _);
if (!child && args.Length != 1) throw new ArgumentException("Supply a byte count or check, from the repository root.");
var dir = root;
foreach (string part in new[] { "artifacts", "xml-probe", child ? args[1] : Guid.NewGuid().ToString("N") })
{
    dir = Path.Combine(dir, part);
    if (Directory.CreateDirectory(dir).Attributes.HasFlag(FileAttributes.ReparsePoint))
        throw new IOException("Reparse point in work path");
}
if (child)
{
    Checks.CrashWriter(Path.Combine(dir, "crash.db"));
    return;
}
try
{
    if (args[0] == "check") Checks.Run(dir);
    else
    {
        long bytes = long.Parse(args[0]);
        if (bytes < 1000 || bytes > 2147483648L) throw new ArgumentOutOfRangeException(nameof(bytes));
        string file = Path.Combine(dir, "input.xml"), path = Path.Combine(dir, "index.db");
        // Process peak includes generation and all three passes.
        using var process = Process.GetCurrentProcess();
        long baseline = process.WorkingSet64;
        XmlScan.Generate(file, bytes);
        XmlScan.Result Scan(bool profile, Action<string,string>? row = null)
        {
            using var stream = File.OpenRead(file);
            return XmlScan.Read(stream, profile, row);
        }
        var plain = Scan(false);
        var structure = Scan(true);
        using var db = Open(path);
        var elapsed = Stopwatch.StartNew();
        Create(db);
        using (var tx = db.BeginTransaction())
        using (var cmd = Writer(db, tx))
        {
            var indexed = Scan(true, (key, title) =>
            {
                cmd.Parameters[0].Value = key;
                cmd.Parameters[1].Value = title;
                cmd.ExecuteNonQuery();
            });
            Require(indexed.Hash == plain.Hash && indexed.Records == structure.Records);
            tx.Commit();
        }
        double indexMs = elapsed.Elapsed.TotalMilliseconds;
        double Search(string sql)
        {
            elapsed.Restart();
            Require(Convert.ToInt64(db.Query(sql)) == 1);
            return elapsed.Elapsed.TotalMilliseconds;
        }
        var exactMs = Search("SELECT id FROM records WHERE code='00000000'");
        var ftsMs = Search("SELECT rowid FROM search WHERE search MATCH '00000000'");
        process.Refresh();
        Console.WriteLine(JsonSerializer.Serialize(new { bytes, plain.Records, structure.Paths, plain.Hash,
            plain.PreviewMs, parseMs = plain.TotalMs, MBps = bytes / plain.TotalMs / 1000,
            profilePassMs = structure.TotalMs, indexMs, baseline, peakWorkingSet = process.PeakWorkingSet64,
            dbBytes = new FileInfo(path).Length, sidecarBytes = Directory.GetFiles(dir,"index.db-*").Sum(p => new FileInfo(p).Length),
            exactMs, ftsMs }));
    }
}
finally
{
    // This fresh, private directory contains only regenerated probe inputs and SQLite files.
    for (var parent = new DirectoryInfo(dir); parent is not null; parent = parent.Parent)
        if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Refusing cleanup through a redirected path");
    foreach (var entry in new DirectoryInfo(dir).GetFiles())
    {
        string name = entry.Name;
        if (name.EndsWith("-wal", StringComparison.Ordinal) || name.EndsWith("-shm", StringComparison.Ordinal))
            name = name[..^4];
        if (name is not ("input.xml" or "cancel.xml" or "index.db" or "checks.db" or "crash.db")
            || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Unexpected entry in probe output");
        entry.Delete();
    }
    Directory.Delete(dir);
}
