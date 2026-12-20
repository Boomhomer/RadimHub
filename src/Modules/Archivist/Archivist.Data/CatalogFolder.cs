using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

public enum CatalogOrigin
{
    /// <summary>Started empty in this application; there is no imported source.</summary>
    Created,
    /// <summary>Byte for byte as it was imported.</summary>
    AsImported,
    /// <summary>A valid catalogue that was changed since the import.</summary>
    Edited
}

/// <summary>
/// A catalogue folder: catalog.json and, after an import, the byte copy source.json it came from and the private
/// import-report.json. The source and the report are evidence of the import and never change.
/// </summary>
public static class CatalogFolder
{
    public const string CatalogName = "catalog.json", SourceName = "source.json", ReportName = "import-report.json";

    /// <summary>Reads an export without letting anyone write it meanwhile. The file is never opened for writing.</summary>
    public static byte[] ReadSource(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return ReadAll(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("sourceUnavailable", "Zdrojový soubor nelze přečíst.", error); }
    }

    /// <summary>Writes exactly the confirmed plan into a new folder and verifies it there.</summary>
    public static void Apply(string sourcePath, ImportPlan plan, string confirmedPlanId, string target, CancellationToken token = default) => Apply(sourcePath, plan, confirmedPlanId, target, null, token);

    internal static void Apply(string sourcePath, ImportPlan plan, string confirmedPlanId, string target, OutputHooks? hooks, CancellationToken token) =>
        Apply(sourcePath, plan, confirmedPlanId, (files, lastCheck) => Publish(files, target, hooks, token, lastCheck));

    internal static void Apply(string sourcePath, ImportPlan plan, string confirmedPlanId, Action<IReadOnlyList<(string Name, byte[] Bytes)>, Action> publish)
    {
        if (confirmedPlanId != plan.Id) throw new MigrationException("planMismatch", "Potvrzené číslo plánu nesouhlasí. Spusťte analýzu znovu.");
        RequireSource();
        publish([(CatalogName, plan.CatalogBytes), (SourceName, plan.SourceBytes), (ReportName, plan.ReportBytes)], RequireSource);

        void RequireSource()
        {
            if (StrictJson.Sha256(ReadSource(sourcePath)) != plan.SourceSha256) throw new MigrationException("sourceChanged", "Zdrojový soubor se od analýzy změnil. Nic nebylo zapsáno.");
        }
    }

    /// <param name="Unchanged">The active data still rebuild the stored source completely. False after a user edit.</param>
    public sealed record Verification(NativeCatalog Catalog, CatalogOrigin Origin, bool Unchanged);

    public static Verification Verify(string folder) => Verify(CatalogPlace.Of(folder));

    internal static Verification Verify(CatalogPlace place)
    {
        var content = Read(place);
        return new(content.Catalog, content.Origin, content.Origin == CatalogOrigin.AsImported && StrictJson.Identical(content.Catalog.ReconstructSource(), StrictJson.Parse(content.Files[SourceName])));
    }

    /// <summary>Copies a verified catalogue folder to a new place, byte by byte. The written bytes are the verified ones.</summary>
    public static void Export(string folder, string target, CancellationToken token = default) => Export(folder, target, null, token);

    internal static void Export(string folder, string target, OutputHooks? hooks, CancellationToken token)
    {
        var content = Read(folder, hooks);
        Publish([.. content.Files.Select(f => (f.Key, f.Value))], target, hooks, token, null);
    }

    /// <summary>The bytes of one moment together with the catalogue that was read from exactly these bytes.</summary>
    internal sealed record Content(IReadOnlyDictionary<string, byte[]> Files, NativeCatalog Catalog, CatalogOrigin Origin);

    /// <summary>Reads all files while none of them can be written, and only then checks them and their relations.</summary>
    internal static Content Read(string folder, OutputHooks? hooks = null) => Read(CatalogPlace.Of(folder), hooks);
    internal static Content Read(CatalogPlace place, OutputHooks? hooks = null) => Check(ReadFiles(place, hooks));

    internal static Dictionary<string, byte[]> ReadFiles(CatalogPlace place, OutputHooks? hooks)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var root = MediaRoot.Open(place.Folder))
        {
            var held = new List<(string Name, FileStream File)>();
            try
            {
                held.Add((CatalogName, root.OpenRead(place.Prefix + CatalogName)));
                foreach (string name in (string[])[SourceName, ReportName])
                    try { held.Add((name, root.OpenRead(place.Prefix + name))); }
                    catch (FileNotFoundException) { } // decided below by what the catalogue says about its origin
                hooks?.Step?.Invoke("read", place.Folder);
                foreach (var (name, file) in held) files[name] = ReadAll(file);
            }
            finally { foreach (var (_, file) in held) file.Dispose(); }
        }
        return files;
    }

    /// <summary>The same rules for the command line, the module and every new output.</summary>
    internal static Content Check(IReadOnlyDictionary<string, byte[]> files)
    {
        var catalog = NativeCatalog.Load(files[CatalogName]);
        byte[]? source = files.GetValueOrDefault(SourceName), report = files.GetValueOrDefault(ReportName);
        if (catalog.IsCreated)
            return source == null && report == null ? new(files, catalog, CatalogOrigin.Created)
                : throw new MigrationException("foreignCatalog", "Katalog nepatří k uloženému zdroji importu.");
        string sha = source == null ? "" : StrictJson.Sha256(source);
        string? importedSha = report == null ? null : ImportPlan.ReportedCatalog(report, sha);
        if (StrictJson.Text(catalog.Source["sha256"]) != sha)
            throw importedSha != null ? new MigrationException("foreignCatalog", "Katalog nepatří k uloženému zdroji importu.")
                : new MigrationException("sourceDamaged", "Uložená kopie původního exportu chybí nebo je poškozená.");
        if (importedSha == null) throw new MigrationException("reportDamaged", "Zpráva o importu chybí nebo je poškozená.");
        return new(files, catalog, importedSha == StrictJson.Sha256(files[CatalogName]) ? CatalogOrigin.AsImported : CatalogOrigin.Edited);
    }

    internal static void Publish(IReadOnlyList<(string Name, byte[] Bytes)> files, string target, OutputHooks? hooks, CancellationToken token, Action? lastCheck)
    {
        NewFolder.Run(target, files.Sum(f => (long)f.Bytes.Length), hooks, folder =>
        {
            token.ThrowIfCancellationRequested();
            foreach (var (name, bytes) in files) folder.Write(name, bytes);
            folder.Publish(token, lastCheck);
        });
        hooks?.Step?.Invoke("published", target);
        try
        {
            var written = Read(target);
            if (written.Files.Count != files.Count || files.Any(f => !written.Files[f.Name].AsSpan().SequenceEqual(f.Bytes))) throw new MigrationException("verifyFailed", "");
        }
        // The target exists from here on, so the refusal must not sound as if nothing had been written.
        catch (Exception error) when (error is MigrationException or IOException or UnauthorizedAccessException or KeyNotFoundException)
        {
            throw new MigrationException("verifyFailed", "Cílová složka vznikla, ale její závěrečná kontrola selhala. Nepoužívejte ji; původní data jsou beze změny a složku lze smazat.", error) { Published = true };
        }
    }

    private static byte[] ReadAll(FileStream file)
    {
        if (file.Length > StrictJson.MaxBytes) throw new MigrationException("tooLarge", "Soubor překračuje limit velikosti.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }
}
