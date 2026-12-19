using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Archivist.Migration;
using RadimHub.Storage;

internal static partial class Program
{
    private static (string, Action)[] ImportTests =>
    [
        ("Analysis writes nothing, is repeatable and gives the same plan and bytes", AnalysisIsPure),
        ("Apply needs the number of this plan and an unchanged source; the source digest is equal before and after", ApplyConfirmation),
        ("An existing folder, file or catalogue is never replaced; a second import goes to a new target and is equal", NoOverwrite),
        ("No space, cancellation, a failure and a damaged staging publish nothing and clean only their own files", FailuresBeforeCommit),
        ("Eight concurrent imports to one target: one wins, the others are refused, the result is complete", ConcurrentApply),
        ("A locked source, a locked catalogue and a stale or concurrent save are refused", LockedFiles),
        ("A damaged catalogue folder is recognized; an edited catalogue is valid but no longer as imported", VerifyFolder),
        ("Native export copies a verified folder byte by byte to a new place", NativeExport),
        ("Command line: exit codes, explicit apply and no private value in the output", CommandLine)
    ];

    private static void AnalysisIsPure()
    {
        string source = Save("in/export.json", Fixture("edge-cases.json"));
        string before = Snapshot(_root);
        var one = ImportPlan.Create(CatalogFolder.ReadSource(source));
        _ = one.Details(); _ = one.Summary(); _ = LegacyExport.Prepare(one.Catalog);
        var two = ImportPlan.Create(CatalogFolder.ReadSource(source));
        Check(one.Id == two.Id && one.CatalogBytes.AsSpan().SequenceEqual(two.CatalogBytes), "the plan is not deterministic");
        Equal(before, Snapshot(_root), "analysis touched the disk");
        Equal(StrictJson.Write(one.Details()).Length, StrictJson.Write(two.Details()).Length, "report");
    }

    private static void ApplyConfirmation()
    {
        string source = Save("in/export.json", Fixture("edge-cases.json"));
        string before = Snapshot(At("in"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        Refused("planMismatch", () => CatalogFolder.Apply(source, plan, "0000000000000000", At("out")));
        Check(!Directory.Exists(At("out")), "written without a confirmation");
        CatalogFolder.Apply(source, plan, plan.Id, At("out"));
        Equal(before, Snapshot(At("in")), "the source changed");
        Equal("catalog.json import-report.json source.json", string.Join(' ', Directory.GetFileSystemEntries(At("out")).Select(Path.GetFileName).Order(StringComparer.Ordinal)), "content");
        Check(File.ReadAllBytes(At("out", "source.json")).AsSpan().SequenceEqual(Fixture("edge-cases.json")), "byte copy of the source");
        Check(CatalogFolder.Verify(At("out")).Unchanged, "verification");
        Equal(2, Directory.GetFileSystemEntries(_root).Length, "staging left behind");
        File.AppendAllText(source, " ");
        Refused("sourceChanged", () => CatalogFolder.Apply(source, plan, plan.Id, At("other")));
        // Changed while the result was being prepared.
        var late = ImportPlan.Create(CatalogFolder.ReadSource(source));
        Refused("sourceChanged", () => CatalogFolder.Apply(source, late, late.Id, At("other"), new(Step: (s, _) => { if (s == "commit") File.AppendAllText(source, " "); }), default));
        Check(Directory.Exists(At("other")) && CatalogFolder.Verify(At("other")).Unchanged, "the published copy belongs to the confirmed source");
    }

    private static void NoOverwrite()
    {
        string source = Save("in/export.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        void Apply(string target) => CatalogFolder.Apply(source, plan, plan.Id, target);
        Apply(At("one"));
        string before = Snapshot(At("one"));
        Refused("targetExists", () => Apply(At("one")));
        Directory.CreateDirectory(At("empty"));
        Refused("targetExists", () => Apply(At("empty")));
        Save("file", [1]);
        Refused("targetExists", () => Apply(At("file")));
        Refused("targetExists", () => Apply(At("in")));
        Refused("badTarget", () => Apply(At("nowhere", "deep")));
        Equal(before, Snapshot(At("one")), "an existing catalogue changed");
        Apply(At("two"));
        foreach (string name in (string[])["catalog.json", "source.json", "import-report.json"])
            Check(File.ReadAllBytes(At("one", name)).AsSpan().SequenceEqual(File.ReadAllBytes(At("two", name))), name + " differs between imports");
        Equal("source", Assert(() => NewFile.Write(source, [1])), "file over the source");
        static string Assert(Action action) { try { action(); } catch (MigrationException error) when (error.Code == "targetExists") { return "source"; } return "written"; }
    }

    private static void FailuresBeforeCommit()
    {
        string source = Save("in/export.json", Fixture("edge-cases.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        // A leftover of a process that was killed: not ours, not finished, must survive.
        Save("out.staging-00000000000000000000000000000000/catalog.json", Utf8("{"));
        string before = Snapshot(_root);
        void Apply(OutputHooks hooks, CancellationToken token = default) => CatalogFolder.Apply(source, plan, plan.Id, At("out"), hooks, token);

        Refused("noSpace", () => Apply(new(FreeSpace: _ => 1000)));
        Equal(before, Snapshot(_root), "no space");
        Refused("stagingDamaged", () => Apply(new(Step: (step, path) => { if (step == "verify" && path.EndsWith("source.json", StringComparison.Ordinal)) File.AppendAllText(path, "x"); })));
        Equal(before, Snapshot(_root), "damaged staging");
        foreach (string at in (string[])["verify", "commit"])
        {
            using var cancel = new CancellationTokenSource();
            Expect<OperationCanceledException>(() => Apply(new(Step: (step, _) => { if (step == at) cancel.Cancel(); }), cancel.Token));
            Equal(before, Snapshot(_root), "cancelled at " + at);
            Expect<IOException>(() => Apply(new(Step: (step, _) => { if (step == at) throw new IOException("simulated"); })));
            Equal(before, Snapshot(_root), "failed at " + at);
        }
        // A file that someone else put into our staging is not removed.
        string? foreign = null;
        Expect<IOException>(() => Apply(new(Step: (step, path) => { if (step == "commit") { File.WriteAllText(foreign = Path.Combine(path, "cizi.txt"), "x"); throw new IOException("simulated"); } })));
        Equal("cizi.txt", string.Join(' ', Directory.GetFiles(Path.GetDirectoryName(foreign)!).Select(Path.GetFileName)), "foreign file");
        // The target appeared at the last moment.
        Refused("targetExists", () => Apply(new(Step: (step, _) => { if (step == "commit") Directory.CreateDirectory(At("out")); })));
        Equal(0, Directory.GetFileSystemEntries(At("out")).Length, "the other folder was filled");
        static void Expect<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }

    private static void ConcurrentApply()
    {
        string source = Save("in/export.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        var codes = new ConcurrentBag<string>();
        using var start = new Barrier(8);
        var threads = Enumerable.Range(0, 8).Select(_ => new Thread(() =>
        {
            start.SignalAndWait();
            try { CatalogFolder.Apply(source, plan, plan.Id, At("out")); codes.Add("done"); }
            catch (MigrationException error) { codes.Add(error.Code); }
            catch (Exception error) { codes.Add(error.GetType().Name); }
        })).ToArray();
        foreach (var thread in threads) thread.Start();
        foreach (var thread in threads) thread.Join();
        Equal("done 7×targetExists", $"{string.Join(' ', codes.Where(c => c == "done"))} {codes.Count(c => c == "targetExists")}×targetExists", "outcomes: " + string.Join(' ', codes));
        Check(CatalogFolder.Verify(At("out")).Unchanged, "result");
        Equal(2, Directory.GetFileSystemEntries(_root).Length, "staging left behind");
    }

    private static void LockedFiles()
    {
        string source = Save("in/export.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        using (new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Refused("sourceUnavailable", () => CatalogFolder.ReadSource(source));
        CatalogFolder.Apply(source, plan, plan.Id, At("out"));
        string path = At("out", "catalog.json");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            try { CatalogFolder.Verify(At("out")); throw new InvalidOperationException("a locked catalogue was read"); } catch (IOException) { }
        // The later saves of the module use the shared document storage; the catalogue fits its contract.
        var document = new DocumentFile(path);
        var opened = document.Read();
        var mine = NativeCatalog.Load(opened.Bytes!);
        mine.Items.First().Set("title", "první");
        var revision = document.Write(opened.Revision, mine.ToBytes());
        try { document.Write(opened.Revision, mine.ToBytes()); throw new InvalidOperationException("a stale save was accepted"); } catch (DocumentChangedException) { }
        using (document.AcquireWriter())
            try { document.Write(revision, mine.ToBytes()); throw new InvalidOperationException("a concurrent save was accepted"); } catch (IOException) { }
        Equal("první", NativeCatalog.Load(document.Read().Bytes!).Items.First().Title, "content");
    }

    private static void VerifyFolder()
    {
        string source = Save("in/export.json", Fixture("edge-cases.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        CatalogFolder.Apply(source, plan, plan.Id, At("out"));
        var catalog = CatalogFolder.Verify(At("out")).Catalog;
        catalog.Records.RemoveAt(1);
        File.WriteAllBytes(At("out", "catalog.json"), catalog.ToBytes());
        Check(!CatalogFolder.Verify(At("out")).Unchanged, "an edited catalogue claims to be as imported");
        File.WriteAllBytes(At("out", "catalog.json"), plan.CatalogBytes[..^20]);
        Refused("syntax", () => CatalogFolder.Verify(At("out")));
        File.WriteAllBytes(At("out", "catalog.json"), plan.CatalogBytes);
        File.AppendAllText(At("out", "source.json"), " ");
        Refused("sourceDamaged", () => CatalogFolder.Verify(At("out")));
    }

    private static void NativeExport()
    {
        string source = Save("in/export.json", Fixture("edge-cases.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        CatalogFolder.Apply(source, plan, plan.Id, At("out"));
        string before = Snapshot(At("out"));
        CatalogFolder.Export(At("out"), At("copy"));
        Equal(before, Snapshot(At("out")), "the original changed");
        foreach (string file in Directory.GetFiles(At("out"))) Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(At("copy", Path.GetFileName(file)))), file);
        Check(CatalogFolder.Verify(At("copy")).Unchanged, "the copy does not prove the source");
        Refused("targetExists", () => CatalogFolder.Export(At("out"), At("copy")));
    }

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        using StringWriter output = new(), error = new();
        int code = RadimHub.Archivist.Migration.Program.RunAsync(args, output, error, default).GetAwaiter().GetResult();
        return (code, output.ToString(), error.ToString());
    }

    private static void CommandLine()
    {
        string source = Save("in/export.json", Fixture("edge-cases.json"));
        Equal(2, Run().Code, "no command"); Equal(2, Run("analyze").Code, "no input"); Equal(2, Run("apply", source).Code, "no plan"); Equal(2, Run("analyze", source, "--typo", "x").Code, "unknown option");
        Equal(3, Run("analyze", At("missing.json")).Code, "missing source");
        Equal(3, Run("analyze", Save("bad.json", Utf8("""{"a":1,"a":2}"""))).Code, "refused source");
        var analysis = Run("analyze", source);
        Equal(0, analysis.Code, "analyze");
        Check(!Directory.Exists(At("out")), "analyze wrote something");
        string id = (string)JsonNode.Parse(analysis.Output)!["planId"]!;
        Equal(6, Run("apply", source, "--plan", "0", "--target", At("out")).Code, "wrong plan");
        Equal(0, Run("apply", source, "--plan", id, "--target", At("out")).Code, "apply");
        Equal(5, Run("apply", source, "--plan", id, "--target", At("out")).Code, "existing target");
        var verified = Run("verify", At("out"));
        Equal((0, true), (verified.Code, (bool)JsonNode.Parse(verified.Output)!["asImported"]!), "verify");
        Equal(4, Run("verify", Path.GetDirectoryName(Save("foreign/catalog.json", Utf8("{}")))!).Code, "foreign folder");
        var legacy = Run("export-legacy", At("out"), "--out", At("back.json"));
        Equal((7, false), (legacy.Code, File.Exists(At("back.json"))), "losses without a consent");
        string consent = (string)JsonNode.Parse(legacy.Output)!["exportId"]!;
        Equal(0, Run("export-legacy", At("out"), "--out", At("back.json"), "--accept-losses", consent).Code, "with the consent");
        Equal(0, Run("export-native", At("out"), "--target", At("native")).Code, "native export");
        Equal(0, Run("analyze", source, "--details", At("details.json")).Code, "details");
        Check(File.ReadAllText(At("details.json")).Contains("futureField", StringComparison.Ordinal), "details are complete");

        // Nothing from the catalogue, no path and no name may reach the console.
        string printed = string.Concat(analysis.Output, verified.Output, legacy.Output, legacy.Error, Run("analyze", At("missing.json")).Error, Run("verify", At("nowhere")).Error);
        foreach (string secret in (string[])["P0000", "futureField", "futureSection", "what3words", "tajne", "stejným", "Ulice", _root, "missing.json", "nowhere", Environment.UserName])
            Check(!printed.Contains(secret, StringComparison.OrdinalIgnoreCase), "printed: " + secret);
    }
}
