using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>A catalogue folder: catalog.json, the byte copy source.json it came from and the private import-report.json.</summary>
public static class CatalogFolder
{
    public const string CatalogName = "catalog.json", SourceName = "source.json", ReportName = "import-report.json";

    /// <summary>Reads an export without letting anyone write it meanwhile. The file is never opened for writing.</summary>
    public static byte[] ReadSource(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > StrictJson.MaxBytes) throw new MigrationException("tooLarge", "Soubor překračuje limit velikosti.");
            byte[] bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("sourceUnavailable", "Zdrojový soubor nelze přečíst.", error); }
    }

    /// <summary>Writes exactly the confirmed plan into a new folder and verifies it there.</summary>
    public static void Apply(string sourcePath, ImportPlan plan, string confirmedPlanId, string target, CancellationToken token = default) => Apply(sourcePath, plan, confirmedPlanId, target, null, token);

    internal static void Apply(string sourcePath, ImportPlan plan, string confirmedPlanId, string target, OutputHooks? hooks, CancellationToken token)
    {
        if (confirmedPlanId != plan.Id) throw new MigrationException("planMismatch", "Potvrzené číslo plánu nesouhlasí. Spusťte analýzu znovu.");
        RequireSource();
        byte[] report = StrictJson.Write(plan.Details());
        using (var folder = new NewFolder(target, plan.CatalogBytes.Length + (long)plan.SourceBytes.Length + report.Length, hooks))
        {
            token.ThrowIfCancellationRequested();
            folder.Write(CatalogName, plan.CatalogBytes);
            folder.Write(SourceName, plan.SourceBytes);
            folder.Write(ReportName, report);
            RequireSource();
            folder.Publish(token);
        }
        RequireSource();
        if (Verify(target) is { Unchanged: false }) throw new MigrationException("verifyFailed", "Zapsaný katalog neodpovídá potvrzenému plánu.");

        void RequireSource()
        {
            if (StrictJson.Sha256(ReadSource(sourcePath)) != plan.SourceSha256) throw new MigrationException("sourceChanged", "Zdrojový soubor se od analýzy změnil.");
        }
    }

    /// <param name="Unchanged">The active data still rebuild the stored source completely. False after a user edit.</param>
    public sealed record Verification(NativeCatalog Catalog, bool Unchanged);

    public static Verification Verify(string folder)
    {
        var catalog = NativeCatalog.Load(Read(folder, CatalogName));
        byte[] source = Read(folder, SourceName);
        if (StrictJson.Sha256(source) != StrictJson.Text(catalog.Source["sha256"])) throw new MigrationException("sourceDamaged", "Uložená kopie původního exportu je poškozená.");
        bool same;
        try { same = StrictJson.Identical(catalog.ReconstructSource(), StrictJson.Parse(source)); }
        // A removed record or list makes the positions of the import meaningless; that is an edit, not damage.
        catch (Exception error) when (error is KeyNotFoundException or ArgumentOutOfRangeException or NullReferenceException or InvalidOperationException) { same = false; }
        return new(catalog, same);
    }

    /// <summary>Copies a verified catalogue folder to a new place, byte by byte.</summary>
    public static void Export(string folder, string target, CancellationToken token = default)
    {
        Verify(folder);
        var files = ((string[])[CatalogName, SourceName, ReportName]).Select(n => (Name: n, Bytes: Read(folder, n))).ToArray();
        using var output = new NewFolder(target, files.Sum(f => (long)f.Bytes.Length));
        foreach (var (name, bytes) in files) output.Write(name, bytes);
        output.Publish(token);
    }

    private static byte[] Read(string folder, string name)
    {
        using var root = MediaRoot.Open(folder);
        using var file = root.OpenRead(name);
        if (file.Length > StrictJson.MaxBytes) throw new MigrationException("tooLarge", "Soubor překračuje limit velikosti.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }
}
