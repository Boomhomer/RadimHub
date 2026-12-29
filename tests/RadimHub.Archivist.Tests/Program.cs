using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

[assembly: SupportedOSPlatform("windows")]

/// <summary>AR-03. Only synthetic data; every test works in its own folder below the given work directory.</summary>
internal static partial class Program
{
    private static string _kit = "", _root = "";

    private sealed class SkipException(string reason) : Exception(reason);

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is [var child] && child.StartsWith("--media-", StringComparison.Ordinal)) return MediaChild(child);
        string? work = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        if (work == null || !Directory.Exists(work)) { Console.Error.WriteLine("Provide an existing test work directory on a local fixed drive. Options: --bench, --save-profile=<export>"); return 2; }
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "RadimHub.slnx"))) { _kit = Path.Combine(folder.FullName, "migration", "archivist"); break; }
        if (args.Contains("--bench")) { Bench(work); return 0; }
        if (args.FirstOrDefault(a => a.StartsWith("--bench-media=", StringComparison.Ordinal)) is { } media) { MediaBench(work, int.Parse(media[14..], System.Globalization.CultureInfo.InvariantCulture), 2560L << 20); return 0; } // 2.5 GiB
        if (args.FirstOrDefault(a => a.StartsWith("--save-profile=", StringComparison.Ordinal)) is { } profile) { SaveProfile(work, profile[15..]); return 0; }

        (string Name, Action Run)[] tests = [.. DocumentTests, .. ImportTests, .. PathTests, .. MediaTests, .. RelinkTests, .. LegacyTests, .. ReviewTests, .. StoreTests, .. SaveSafetyTests, .. SearchTests, .. EditTests, .. WorkflowTests, .. StatsTests, .. ImageLayerTests, .. MapGeoTests, .. LabelPrintTests, .. BackupTests, .. TurnTests, .. JournalTests, .. MediaBackupTests, .. MediaRestoreTests, .. MediaReviewTests, .. MediaStateTests, .. PageTests];
        int failed = 0, skipped = 0;
        string? only = args.FirstOrDefault(a => a.StartsWith("--only=", StringComparison.Ordinal))?[7..];
        if (only != null) tests = [.. tests.Where(t => t.Name.Contains(only, StringComparison.Ordinal))];
        foreach (var (name, run) in tests)
        {
            _root = Path.Combine(Path.GetFullPath(work), "archivist-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            try { run(); Console.WriteLine("PASS: " + name); }
            catch (SkipException skip) { skipped++; Console.WriteLine($"SKIP: {name} ({skip.Message})"); }
            catch (Exception error) { failed++; Console.WriteLine($"FAIL: {name}\n{error}"); }
            finally { Remove(_root); }
        }
        Console.WriteLine($"RESULT: {tests.Length - failed - skipped} passed, {failed} failed, {skipped} skipped");
        return failed == 0 ? 0 : 1;
    }

    // Links are removed as links, so a test never deletes what they point to.
    private static void Remove(string folder)
    {
        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
        {
            if (entry is DirectoryInfo && (entry.Attributes & FileAttributes.ReparsePoint) == 0) Remove(entry.FullName);
            else { entry.Attributes = FileAttributes.Normal; entry.Delete(); }
        }
        Directory.Delete(folder);
    }

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(_kit, "fixtures", name));
    private static JsonNode Expected(string name) => StrictJson.Parse(File.ReadAllBytes(Path.Combine(_kit, "expected", name)));
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
    private static string At(params string[] parts) => Path.Combine([_root, .. parts]);
    private static ImportPlan Plan(string json) => ImportPlan.Create(Utf8(json));
    private static string Save(string name, byte[] bytes) { string path = At(name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, bytes); return path; }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Equal<T>(T expected, T actual, string message) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{message}: expected {expected}, got {actual}"); }
    private static void Refused(string code, Action action)
    {
        try { action(); }
        catch (MigrationException error) { Equal(code, error.Code, "refusal"); return; }
        catch (PathRefusedException error) { Equal(code, "path." + error.Reason, "refusal"); return; }
        throw new InvalidOperationException("Expected the refusal " + code);
    }

    /// <summary>Every file and folder with content and times. Two equal snapshots mean that nothing was touched.</summary>
    private static string Snapshot(string folder) => string.Join('\n', new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
        .OrderBy(e => e.FullName, StringComparer.Ordinal).Select(e => $"{Path.GetRelativePath(folder, e.FullName)}|{e.Attributes}|{(e is FileInfo f ? $"{f.LastWriteTimeUtc.Ticks}|{StrictJson.Sha256(File.ReadAllBytes(f.FullName))}" : "")}"));
}
