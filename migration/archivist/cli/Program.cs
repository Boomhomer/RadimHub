using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

[assembly: SupportedOSPlatform("windows")]

namespace RadimHub.Archivist.Migration;

internal static class Program
{
    private const string Usage = """
        analyze <export.json> [--concordance <soubor>] [--details <nový soubor>]
        apply <export.json> --plan <číslo> --target <nová složka> [--concordance <soubor>]
        verify <složka katalogu>
        export-native <složka katalogu> --target <nová složka>
        export-legacy <složka katalogu> [--out <nový soubor>] [--accept-losses <číslo>]
        disk <složka obrázků> --out <nový soubor>
        browser-export --target <nová složka> [--port 8000]
        browser-verify <složka exportu>
        concordance <export.json> [--disk <inventura>] [--browser <složka exportu>] [--remap <stará absolutní složka>] --out <nový soubor>
        """;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        return await RunAsync(args, Console.Out, Console.Error, cancel.Token);
    }

    /// <summary>Standard output carries counts and codes only. Everything private goes to files that the user names.</summary>
    internal static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, CancellationToken token)
    {
        try
        {
            if (args.Length == 0) throw new UsageException();
            var options = new Options(args);
            switch (args[0])
            {
                case "analyze":
                {
                    var plan = ImportPlan.Create(CatalogFolder.ReadSource(options.Input()), Evidence(options));
                    if (options.Take("--details") is { } file) { options.Done(); NewFile.Write(file, StrictJson.Write(plan.Details())); }
                    options.Done();
                    Print(plan.Summary());
                    return 0;
                }
                case "apply":
                {
                    string source = options.Input(), confirmed = options.Need("--plan"), target = options.Need("--target");
                    var media = Evidence(options);
                    options.Done();
                    var plan = ImportPlan.Create(CatalogFolder.ReadSource(source), media);
                    // The number covers the attached evidence. A consent to a plan without it is refused, never converted.
                    CatalogFolder.Apply(source, plan, confirmed, target, token);
                    var written = plan.Catalog;
                    Print(new JsonObject { ["applied"] = true, ["verified"] = true, ["records"] = written.Records.Count, ["openConflicts"] = written.Conflicts.Count });
                    return 0;
                }
                case "verify":
                {
                    string folder = options.Input();
                    options.Done();
                    var result = CatalogFolder.Verify(folder);
                    Print(new JsonObject { ["valid"] = true, ["asImported"] = result.Unchanged, ["origin"] = result.Origin.ToString(), ["records"] = result.Catalog.Records.Count });
                    return 0;
                }
                case "export-native":
                {
                    string folder = options.Input(), target = options.Need("--target");
                    options.Done();
                    CatalogFolder.Export(folder, target, token);
                    Print(new JsonObject { ["exported"] = true });
                    return 0;
                }
                case "export-legacy":
                {
                    string folder = options.Input();
                    string? target = options.Take("--out"), consent = options.Take("--accept-losses");
                    options.Done();
                    var export = LegacyExport.Prepare(CatalogFolder.Verify(folder).Catalog);
                    Print(export.Summary());
                    if (target != null) export.Save(target, consent);
                    return 0;
                }
                case "disk":
                {
                    string root = options.Input(), target = options.Need("--out");
                    options.Done();
                    var inventory = DiskInventory.Scan(root, token);
                    NewFile.Write(target, StrictJson.Write(inventory.ToJson()));
                    Print(inventory.Summary());
                    return inventory.Complete ? 0 : 9;
                }
                case "browser-export":
                {
                    string target = options.Need("--target");
                    int port = options.Take("--port") is { } text ? int.TryParse(text, out int number) && number is > 0 and < 65536 ? number : throw new UsageException() : 8000;
                    options.Done();
                    using var server = new BrowserExportServer(target, port);
                    output.WriteLine("V prohlížeči a profilu, ve kterém používáte PostcardCollector, otevřete:");
                    output.WriteLine(server.Address);
                    output.Flush();
                    var result = await server.RunAsync(token);
                    Print(new JsonObject { ["exported"] = result.Exported, ["complete"] = result.Complete, ["state"] = result.Exported ? result.Complete ? "complete" : "incomplete" : "UNKNOWN", ["blobs"] = result.Blobs, ["reason"] = result.Reason });
                    return result.Complete ? 0 : 9;
                }
                case "browser-verify":
                {
                    string folder = options.Input();
                    options.Done();
                    var export = BrowserExport.Load(folder, token);
                    Print(export.Summary());
                    return export.Complete ? 0 : 9;
                }
                case "concordance":
                {
                    string source = options.Input(), target = options.Need("--out");
                    string? disk = options.Take("--disk"), browser = options.Take("--browser"), remap = options.Take("--remap");
                    options.Done();
                    var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
                    var result = Concordance.Build(plan.Catalog, disk == null ? null : DiskInventory.Load(CatalogFolder.ReadSource(disk)), browser == null ? null : BrowserExport.Load(browser, token), remap);
                    NewFile.Write(target, StrictJson.Write(result.Details()));
                    Print(result.Summary());
                    return 0;
                }
                default: throw new UsageException();
            }
        }
        catch (UsageException) { error.WriteLine(Usage); return 2; }
        catch (MigrationException refused)
        {
            error.WriteLine($"{refused.Code}: {refused.Message}");
            if (refused.Published) error.WriteLine("targetCreated: Cíl už vznikl.");
            Leftover(refused);
            return refused.Code switch
            {
                "newerSchema" or "invalidNative" or "notNative" => 4, "targetExists" or "badTarget" => 5, "planMismatch" or "sourceChanged" or "foreignMedia" or "invalidMedia" => 6,
                "lossesNotAccepted" => 7, "noSpace" or "portInUse" => 8, "stagingDamaged" or "verifyFailed" or "sourceDamaged" or "reportDamaged" or "foreignCatalog" or "targetChanged" or "transferDamaged" or "exportInterrupted" or "notLossless" => 9, _ => 3
            };
        }
        catch (OperationCanceledException cancelled) { error.WriteLine("cancelled: Zrušeno. Cíl nevznikl."); Leftover(cancelled); return 130; }
        // The messages of the file system name private paths, so only the kind of the failure is printed.
        catch (PathRefusedException refused) { error.WriteLine("path." + refused.Reason); Leftover(refused); return 10; }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { error.WriteLine("io: Soubor nebo složku nelze použít (" + failure.GetType().Name + ")."); Leftover(failure); return 10; }

        static JsonObject? Evidence(Options options) => options.Take("--concordance") is not { } file ? null
            : StrictJson.Parse(CatalogFolder.ReadSource(file)) as JsonObject ?? throw new MigrationException("invalidMedia", "Porovnání obrázků je poškozené nebo neodpovídá katalogu.");
        // The name would show the private target, so only the fact is printed.
        void Leftover(Exception failure) { if (MigrationException.Leftover(failure) != null) error.WriteLine("leftover: Vedle cíle zůstala nedokončená položka s příponou .staging. Není platným výsledkem; obsahuje něco, co nástroj nevytvořil, proto ji nesmazal."); }
        void Print(JsonObject value) => output.Write(Encoding.UTF8.GetString(StrictJson.Write(value)));
    }

    private sealed class UsageException : Exception;

    private sealed class Options(string[] args)
    {
        private readonly List<string> _rest = [.. args.Skip(1)];

        internal string Input()
        {
            if (_rest.Count == 0 || _rest[0].StartsWith("--", StringComparison.Ordinal)) throw new UsageException();
            string value = _rest[0];
            _rest.RemoveAt(0);
            return value;
        }

        internal string? Take(string name)
        {
            int at = _rest.IndexOf(name);
            if (at < 0) return null;
            if (at + 1 >= _rest.Count) throw new UsageException();
            string value = _rest[at + 1];
            _rest.RemoveRange(at, 2);
            return value;
        }

        internal string Need(string name) => Take(name) ?? throw new UsageException();
        internal void Done() { if (_rest.Count > 0) throw new UsageException(); }
    }
}
