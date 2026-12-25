using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using Rozcestnik;

/// <summary>SPB-07B.3: production Rozcestník provider and common scenarios of the three providers on isolated roots.</summary>
internal static class RozcestnikTransferTests
{
    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07B Rozcestník 6+11: schema 4 round-trip and valid result for the original data model", RoundTrip);
        run("SPB-07B Rozcestník 7: replace and safe merge keep order, IDs and views", ReplaceAndMerge);
        run("SPB-07B Rozcestník 8: identity, group, name and path conflicts with reference remapping", Conflicts);
        run("SPB-07B Rozcestník 9: unknown local extensions are preserved or replace is refused", Extensions);
        run("SPB-07B Rozcestník 10: credentials, tokens and signatures never leave in plain form", SensitiveUrls);
        run("SPB-07B Rozcestník 12: separate process holding the mutex refuses restore unchanged", OtherProcess);
        run("SPB-07B Rozcestník 13: corrupt local data and failed publication keep the original", Failure);
        run("SPB-07B Rozcestník: open module must be frozen, stale editor cannot overwrite restored data", OpenModule);
        run("SPB-07B paths: Kalendář and Rozcestník export and preview refuse a redirected store", RedirectedExport);
        run("SPB-07B common 18: all three providers register without opening module UI", Registration);
        run("SPB-07B common 19: read-only preview and export create no missing documents", ReadOnlyPreview);
        run("SPB-07B common 20: selective restore leaves unselected stores unchanged", Selective);
        run("SPB-07B common 21: shared gate refuses all relevant writers without permanent block", GateBlocksWriters);
        run("SPB-07B common 22: partial failure rolls back real file adapters including absence", PartialFailure);
    }

    // ----- Rozcestník 6–13 -----

    private static void RoundTrip()
    {
        using var fixture = new Fixture();
        Write(fixture.SourceLinks, Sample());
        byte[] source = File.ReadAllBytes(fixture.SourceLinks);
        byte[] backup = fixture.Export(fixture.SourceLinks);
        var plan = fixture.Preview(backup, RestoreMode.Replace);
        Check(plan.CanApply && !File.Exists(fixture.TargetLinks), "Preview must not create the target");
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed, "Replace did not commit");
        Check(source.AsSpan().SequenceEqual(File.ReadAllBytes(fixture.TargetLinks)), "Schema 4 bytes differ after round-trip");

        // Scenario 11: the original data model loads the result as editable schema 4 and keeps every value.
        var store = new LinkStore(fixture.TargetLinks);
        var loaded = store.LoadOrCreate();
        Check(loaded.State == StoreLoadState.Loaded && loaded.Data!.SchemaVersion == 4, "Result is not valid schema 4");
        Check(Same(Sample(), loaded.Data!), "Restored model differs");
        Check(store.TrySave(loaded.Data!, out _), "Original store cannot save the result");
        Check(Encoding.UTF8.GetString(File.ReadAllBytes(fixture.TargetLinks)).Contains("\"schemaVersion\": 4"));
    }

    private static void ReplaceAndMerge()
    {
        using var fixture = new Fixture();
        Write(fixture.SourceLinks, Sample());
        byte[] backup = fixture.Export(fixture.SourceLinks);
        AppData local = Sample();
        local.Links.RemoveAll(link => link.Id == "a3");
        local.Links.Insert(0, Link("l1", "Místní", @"D:\Mistni", "tools"));
        local.Settings.SortMode = LinkSortMode.NameDescending;
        Write(fixture.TargetLinks, local);

        var merge = fixture.Preview(backup, RestoreMode.Merge,
            new RestoreResolution(new(RozcestnikTransfer.TargetId, RozcestnikTransfer.Preferences, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Check(merge.CanApply, "Merge of disjoint links must not conflict");
        Check(fixture.Apply(merge).Outcome == RestoreOutcome.Committed);
        AppData merged = Read(fixture.TargetLinks);
        Check(merged.Links.Select(link => link.Id).SequenceEqual(["l1", "a1", "a2", "a3"]), "Merge must keep local order and append");
        Check(merged.Settings.SortMode == LinkSortMode.NameDescending, "Kept local preferences were changed");

        var replace = fixture.Preview(backup, RestoreMode.Replace);
        Check(replace.CanApply && replace.Preview.Single().Changes.Any(change =>
            change.ItemId == RozcestnikTransfer.LinkKey("l1") && change.Kind == RestoreChangeKind.Removed));
        Check(fixture.Apply(replace).Outcome == RestoreOutcome.Committed);
        Check(Same(Sample(), Read(fixture.TargetLinks)), "Replace must adopt groups, links, order and views of the backup");
    }

    private static void Conflicts()
    {
        using var fixture = new Fixture();
        AppData incoming = Sample();
        incoming.Groups.Single(group => group.Id == "work").Name = "Práce 2";
        incoming.Groups.Add(LinkGroup.Create("Archiv", GroupIconType.Code, "x9"));
        incoming.Normalize();
        incoming.Settings.GetGroupView("x9").ViewMode = ItemViewMode.List;
        incoming.Links.Single(link => link.Id == "a2").Name = "Kalkulačka nová";
        incoming.Links.Add(Link("n1", "Nástroj", "notepad.exe", "x9"));
        incoming.Links.Add(Link("n2", "Kalkulačka velká", "CALC.EXE", "tools"));
        incoming.Links.Add(Link("n3", "Kalkulačka", "calc2.exe", "tools"));
        incoming.Links.Add(Link("n4", "Archiv", @"D:\Data\Archiv", "tools"));
        incoming.Links.Add(Link("n5", "Nový v práci", "https://example.com/novy", "work"));
        WriteRaw(fixture.SourceLinks, incoming);
        AppData local = Sample();
        local.Groups.Add(LinkGroup.Create("archiv", GroupIconType.Folder, "loc"));
        Write(fixture.TargetLinks, local);
        byte[] before = File.ReadAllBytes(fixture.TargetLinks);
        byte[] backup = fixture.Export(fixture.SourceLinks);
        PathRule[] rules = [new(new(@"D:\Data"), new(@"E:\Data"))];
        var decisions = new List<RestoreResolution>();
        RestorePlan Plan() => fixture.Planner.Preview(backup, [BackupComponentIds.Rozcestnik], RestoreMode.Merge, decisions, rules);
        static ConflictKey Key(Guid item, RestoreConflictKind kind, Guid? related = null) =>
            new(RozcestnikTransfer.TargetId, item, kind, related);
        static Guid G(string id) => RozcestnikTransfer.GroupKey(id);
        static Guid L(string id) => RozcestnikTransfer.LinkKey(id);
        void Expect(RestorePlan plan, params ConflictKey[] expected)
        {
            var actual = plan.Preview.Single().Conflicts.Select(conflict => conflict.Key).ToHashSet();
            Check(actual.SetEquals(expected), "Unexpected conflicts: " + string.Join("; ", plan.Preview.Single().Conflicts
                .Select(conflict => $"{conflict.Key.Kind} {conflict.Description}")));
            Check(File.ReadAllBytes(fixture.TargetLinks).AsSpan().SequenceEqual(before), "Preview changed the target");
        }

        // Links of groups with open conflicts wait; IDs, group names, targets and names in a group are checked.
        Expect(Plan(), Key(G("work"), RestoreConflictKind.Identity), Key(G("x9"), RestoreConflictKind.Name, G("loc")),
            Key(L("a2"), RestoreConflictKind.Identity), Key(L("n2"), RestoreConflictKind.Path, L("a2")),
            Key(L("n3"), RestoreConflictKind.Name, L("a2")));
        Guid copyGroup = Guid.Parse("0b6f1f9e-5c1d-4c39-9d43-6f7b8c2a1e01"), copyLink = Guid.Parse("0b6f1f9e-5c1d-4c39-9d43-6f7b8c2a1e02");
        decisions.AddRange(
        [
            new(Key(G("work"), RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, "Práce ze zálohy", copyGroup),
            new(Key(G("x9"), RestoreConflictKind.Name, G("loc")), RestoreChoice.KeepLocal),
            new(Key(L("a2"), RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, Id: copyLink),
            new(Key(L("n2"), RestoreConflictKind.Path, L("a2")), RestoreChoice.RemapItemPath, Path: new(@"C:\Nastroje\calc.exe")),
            new(Key(L("n3"), RestoreConflictKind.Name, L("a2")), RestoreChoice.RenameIncoming, "Kalkulačka 2")
        ]);
        // The group copy moves its imported links: same IDs in another group become identity conflicts,
        // the link copy keeps the target of the local original.
        Expect(Plan(), Key(L("a1"), RestoreConflictKind.Identity), Key(L("a3"), RestoreConflictKind.Identity),
            Key(L("a2"), RestoreConflictKind.Path, L("a2")));
        decisions.AddRange(
        [
            new(Key(L("a1"), RestoreConflictKind.Identity), RestoreChoice.KeepLocal),
            new(Key(L("a3"), RestoreConflictKind.Identity), RestoreChoice.KeepLocal),
            new(Key(L("a2"), RestoreConflictKind.Path, L("a2")), RestoreChoice.UseIncoming)
        ]);
        var resolved = Plan();
        Check(resolved.CanApply && fixture.Apply(resolved).Outcome == RestoreOutcome.Committed, "Resolved merge must commit");

        AppData result = Read(fixture.TargetLinks);
        string groupCopy = copyGroup.ToString("N"), linkCopy = copyLink.ToString("N");
        Check(result.Groups.Select(group => group.Id).SequenceEqual(["work", "tools", "loc", groupCopy]) &&
            result.Groups.Single(group => group.Id == "work").Name == "Práce" &&
            result.Groups.Single(group => group.Id == groupCopy).Name == "Práce ze zálohy", "Group copy or local group is wrong");
        Check(result.Settings.GetGroupView(groupCopy) is { ViewMode: ItemViewMode.Condensed, CondensedColumnCount: 4 },
            "Group view was not remapped to the copy");
        Check(result.Links.Select(link => link.Id).SequenceEqual(["a1", "a2", "a3", linkCopy, "n1", "n2", "n3", "n4", "n5"]),
            "Merge order is wrong");
        Check(result.Links.Single(link => link.Id == "n5").GroupId == groupCopy, "Reference was not remapped to the group copy");
        Check(result.Links.Single(link => link.Id == "n1").GroupId == "loc", "Merged group reference was not retargeted");
        Check(result.Links.Single(link => link.Id == linkCopy) is { Name: "Kalkulačka nová", Path: "calc.exe" } &&
            result.Links.Single(link => link.Id == "a2").Name == "Kalkulačka", "Link copy is wrong");
        Check(result.Links.Single(link => link.Id == "n4").Path == @"E:\Data\Archiv", "Typed path was not remapped");
        Check(result.Links.Single(link => link.Id == "a1").Path == @"D:\Data\Projekt" &&
            result.Links.Single(link => link.Id == "n5").Path == "https://example.com/novy", "Local or untyped targets changed");
        Check(result.Links.Single(link => link.Id == "n2").Path == @"C:\Nastroje\calc.exe", "Path conflict remap failed");
        Check(result.Links.Single(link => link.Id == "n3").Name == "Kalkulačka 2", "Name conflict rename failed");
    }

    private static void Extensions()
    {
        using var fixture = new Fixture();
        Write(fixture.SourceLinks, Sample());
        byte[] backup = fixture.Export(fixture.SourceLinks);
        Check(!Encoding.UTF8.GetString(backup).Contains("futureFlag", StringComparison.Ordinal));
        string withExtensions = Encoding.UTF8.GetString(LinkStore.Serialize(Sample()))
            .Replace("\"id\": \"a1\",", "\"id\": \"a1\", \"futureFlag\": true,")
            .Replace("\"id\": \"tools\",", "\"id\": \"tools\", \"futureGroup\": {\"x\": 1},")
            .Replace("\"schemaVersion\": 4,", "\"schemaVersion\": 4, \"futureRoot\": \"keep\",");
        AppData local = LinkStore.ParseCurrent(Encoding.UTF8.GetBytes(withExtensions));
        local.Links.Single(link => link.Id == "a1").Name = "Projekt místní";
        local.Links.Add(Link("z1", "Jen místní", "notepad.exe", "tools"));
        local.Links.Single(link => link.Id == "z1").AdditionalData = new() { ["futureLink"] = JsonDocument.Parse("7").RootElement };
        Write(fixture.TargetLinks, local);
        string exported = Encoding.UTF8.GetString(fixture.Export(fixture.TargetLinks));
        Check(!exported.Contains("future", StringComparison.Ordinal), "Unclassified extensions must not be exported");

        byte[] before = File.ReadAllBytes(fixture.TargetLinks);
        var replace = fixture.Preview(backup, RestoreMode.Replace);
        var blocked = replace.Preview.Single().Conflicts.Single();
        Check(!replace.CanApply && blocked.Key.ItemId == RozcestnikTransfer.LinkKey("z1") && blocked.Description.Contains("rozšiřující"),
            "Replace dropping unknown extension data must be refused");
        Check(File.ReadAllBytes(fixture.TargetLinks).AsSpan().SequenceEqual(before));

        var merge = fixture.Preview(backup, RestoreMode.Merge,
            new RestoreResolution(new(RozcestnikTransfer.TargetId, RozcestnikTransfer.LinkKey("a1"), RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Check(merge.CanApply && fixture.Apply(merge).Outcome == RestoreOutcome.Committed);
        string text = Encoding.UTF8.GetString(File.ReadAllBytes(fixture.TargetLinks));
        AppData merged = Read(fixture.TargetLinks);
        Check(merged.Links.Single(link => link.Id == "a1").Name == "Projekt" && text.Contains("\"futureFlag\": true") &&
            text.Contains("\"futureGroup\"") && text.Contains("\"futureRoot\": \"keep\"") && text.Contains("\"futureLink\": 7"),
            "Merge must keep local extension fields of updated and untouched entries");

        // Replace keeps extension fields of entries present in the backup once nothing would be dropped.
        local = Read(fixture.TargetLinks);
        local.Links.RemoveAll(link => link.Id == "z1");
        Write(fixture.TargetLinks, local);
        var allowed = fixture.Preview(backup, RestoreMode.Replace);
        Check(allowed.CanApply && fixture.Apply(allowed).Outcome == RestoreOutcome.Committed);
        text = Encoding.UTF8.GetString(File.ReadAllBytes(fixture.TargetLinks));
        Check(text.Contains("\"futureFlag\": true") && text.Contains("\"futureGroup\"") && text.Contains("\"futureRoot\""),
            "Replace must keep extension fields of entries with the same ID");
    }

    private static void SensitiveUrls()
    {
        using var fixture = new Fixture();
        AppData data = Sample();
        data.Links.Add(Link("s1", "Účet", "https://jan:Heslo123@intranet.example/a", "work"));
        data.Links.Add(Link("s2", "Token", "https://api.example/x?lang=cs&access_token=TAJNE456&page=2", "work"));
        data.Links.Add(Link("s3", "Fragment", "https://app.example/#id_token=FRAG789&state=1", "work"));
        data.Links.Add(Link("s4", "Podpis", "https://files.example/doc.pdf?X-Amz-Signature=SIG000&X-Amz-Credential=CRED111", "work"));
        data.Links.Add(Link("s5", "Pošta", "mailto:radim@example.cz", "work"));
        data.Links.Add(Link("s6", "Hledání", "https://www.example/search?q=sleva&page=2", "work"));
        Write(fixture.SourceLinks, data);
        byte[] backup = fixture.Export(fixture.SourceLinks);
        string text = Encoding.UTF8.GetString(backup);
        foreach (string secret in new[] { "Heslo123", "jan:", "TAJNE456", "FRAG789", "SIG000", "CRED111" })
            Check(!text.Contains(secret, StringComparison.Ordinal), "Sensitive value leaked: " + secret);
        var portable = RozcestnikTransfer.Read(fixture.SourceLinks);
        Check(portable.Links.Where(link => link.TargetRedacted).Select(link => link.Id).Order().SequenceEqual(["s1", "s2", "s3", "s4"]),
            "Exactly the sensitive targets must be redacted: " + string.Join(" ", portable.Links.Where(link => link.TargetRedacted).Select(link => link.Id + "=" + link.Target)));
        Check(portable.Links.Single(link => link.Id == "s2").Target == $"https://api.example/x?lang=cs&access_token={RozcestnikTransfer.RedactedValue}&page=2");
        Check(portable.Links.Single(link => link.Id == "s5").Target == "mailto:radim@example.cz" &&
            portable.Links.Single(link => link.Id == "s6").Target == "https://www.example/search?q=sleva&page=2");

        // The same local document keeps its real targets: a redacted backup never overwrites them.
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.TargetLinks)!);
        File.Copy(fixture.SourceLinks, fixture.TargetLinks);
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var same = fixture.Preview(backup, mode);
            Check(same.CanApply && same.Preview.Single().Changes.All(change => change.Kind == RestoreChangeKind.Preserved),
                "Round-trip onto the same data must change nothing in " + mode);
            Check(same.Preview.Single().Changes.All(change => !(change.BeforeName + change.AfterName).Contains("Heslo123") &&
                !(change.BeforeName + change.AfterName).Contains("TAJNE456")), "Preview text leaked a local secret");
        }

        // A clean target gets visibly marked placeholders without secrets.
        File.Delete(fixture.TargetLinks);
        var fresh = fixture.Preview(backup, RestoreMode.Replace);
        Check(fresh.Preview.Single().Changes.Count(change => change.AfterName?.Contains("doplňte ho ručně") == true) == 4,
            "Placeholders must be marked in the preview");
        Check(fixture.Apply(fresh).Outcome == RestoreOutcome.Committed);
        string restored = File.ReadAllText(fixture.TargetLinks);
        Check(!restored.Contains("Heslo123") && !restored.Contains("TAJNE456") && restored.Contains(RozcestnikTransfer.RedactedValue));
    }

    private static void OtherProcess()
    {
        using var fixture = new Fixture();
        Write(fixture.SourceLinks, Sample());
        AppData local = Sample();
        local.Links.RemoveAt(0);
        Write(fixture.TargetLinks, local);
        byte[] backup = fixture.Export(fixture.SourceLinks), before = File.ReadAllBytes(fixture.TargetLinks);
        var plan = fixture.Preview(backup, RestoreMode.Replace);
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(RozcestnikTransferTests).Assembly.Location);
        start.ArgumentList.Add("--hold-rozcestnik-lease"); start.ArgumentList.Add(fixture.TargetLinks);
        using Process child = Process.Start(start)!;
        try
        {
            Check(child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult() == "READY");
            var watch = Stopwatch.StartNew();
            var error = Throws<IOException>(() => fixture.Apply(plan));
            Check(watch.Elapsed < TimeSpan.FromSeconds(2) && error.Message.Contains("jiný proces"), "Mutex refusal must not wait");
            Check(File.ReadAllBytes(fixture.TargetLinks).AsSpan().SequenceEqual(before), "Target changed under a foreign mutex");
            Check(!Directory.EnumerateFileSystemEntries(Path.Combine(fixture.Root, "recovery"), "pending*").Any(), "Refused restore left a pending journal");
        }
        finally
        {
            child.StandardInput.WriteLine();
            child.WaitForExit(5000);
        }
        Check(fixture.Apply(fixture.Preview(backup, RestoreMode.Replace)).Outcome == RestoreOutcome.Committed, "Released mutex must allow restore");
    }

    private static void Failure()
    {
        using var fixture = new Fixture();
        Write(fixture.SourceLinks, Sample());
        byte[] backup = fixture.Export(fixture.SourceLinks);

        // Corrupt local data: preview refuses and creates no corrupt-copy or other file.
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.TargetLinks)!);
        File.WriteAllText(fixture.TargetLinks, "{\"schemaVersion\": 4, \"links\": [");
        byte[] corrupt = File.ReadAllBytes(fixture.TargetLinks);
        string[] listing = Directory.GetFiles(Path.GetDirectoryName(fixture.TargetLinks)!);
        Throws<InvalidDataException>(() => fixture.Preview(backup, RestoreMode.Merge));
        Throws<InvalidDataException>(() => RozcestnikTransfer.Read(fixture.TargetLinks));
        Check(File.ReadAllBytes(fixture.TargetLinks).AsSpan().SequenceEqual(corrupt) &&
            Directory.GetFiles(Path.GetDirectoryName(fixture.TargetLinks)!).SequenceEqual(listing), "Corrupt data must stay untouched");

        // Failed publication rolls back to the exact original bytes.
        AppData local = Sample();
        local.Links.RemoveAt(0);
        Write(fixture.TargetLinks, local);
        byte[] before = File.ReadAllBytes(fixture.TargetLinks);
        var plan = fixture.Preview(backup, RestoreMode.Replace);
        RestoreResult result;
        using (new FileStream(fixture.TargetLinks + ".write.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            result = fixture.Apply(plan);
        Check(result.Outcome == RestoreOutcome.RolledBack, "Failed publication must roll back, got " + result.Outcome);
        Check(File.ReadAllBytes(fixture.TargetLinks).AsSpan().SequenceEqual(before), "Original bytes changed");
        Check(!Directory.GetFiles(Path.GetDirectoryName(fixture.TargetLinks)!, "*.tmp").Any(), "Temporary file left behind");
    }

    private static void OpenModule()
    {
        using var fixture = new Fixture();
        Write(fixture.SourceLinks, Sample());
        AppData local = Sample();
        local.Links.RemoveAt(0);
        Write(fixture.TargetLinks, local);
        byte[] backup = fixture.Export(fixture.SourceLinks);
        using var tasks = new TaskService();
        using var module = new RozcestnikModule(fixture.TargetLinks, fixture.Gate.EnterWriter);
        module.Initialize(new(Path.GetDirectoryName(fixture.TargetLinks)!, tasks, CancellationToken.None));
        var store = (LinkStore)typeof(RozcestnikModule).GetField("_store", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance)!.GetValue(module)!;
        byte[] before = File.ReadAllBytes(fixture.TargetLinks);

        Throws<IOException>(() => fixture.Apply(fixture.Preview(backup, RestoreMode.Replace)));
        Check(File.ReadAllBytes(fixture.TargetLinks).AsSpan().SequenceEqual(before), "Unfrozen open module was bypassed");

        var editor = Read(fixture.TargetLinks);
        using (var freeze = module.TryFreezeForRestore())
        {
            Check(freeze is not null);
            Check(!store.TrySave(editor, out string? frozen) && frozen!.Contains("obnovou"), "Frozen store must refuse saves");
            Check(fixture.Apply(fixture.Preview(backup, RestoreMode.Replace)).Outcome == RestoreOutcome.Committed);
        }
        byte[] restored = File.ReadAllBytes(fixture.TargetLinks);
        Check(!store.TrySave(editor, out string? stale) && stale!.Contains("změnil"), "Stale editor must not overwrite restored data");
        Check(File.ReadAllBytes(fixture.TargetLinks).AsSpan().SequenceEqual(restored));
        module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
    }

    private static void RedirectedExport()
    {
        using var fixture = new Fixture();
        fixture.SeedSource();
        byte[] backup = fixture.ExportAll();
        string link = Path.Combine(fixture.Root, "link");
        ShellComponentTests.Junction(link, fixture.Root);
        try
        {
            var redirected = new HubPaths(Path.Combine(link, "source"));
            string links = Path.Combine(link, "source-rozcestnik", "links.json");
            Throws<IOException>(() => CalendarTransfer.Read(CalendarDirectory(redirected)));
            Throws<IOException>(() => RozcestnikTransfer.Read(links));
            string path = Path.Combine(fixture.Root, "redirected.json");
            Throws<IOException>(() => new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(CalendarDirectory(redirected))]))
                .ExportManualAsync(path).GetAwaiter().GetResult());
            var registry = new ComponentRegistry([new RozcestnikComponentProvider(links)]);
            var planner = new RestorePlanner(new BackupEngine(registry.Backups), Targets(registry));
            Throws<IOException>(() => planner.Preview(backup, [BackupComponentIds.Rozcestnik], RestoreMode.Merge));
            Check(!File.Exists(path), "Refused export wrote a file");
        }
        finally { Directory.Delete(link); }
    }

    // ----- Common 18–22 -----

    private static void Registration()
    {
        using var fixture = new Fixture();
        int forms = Application.OpenForms.Count;
        var registry = new ComponentRegistry(HubComponents.Providers(fixture.Target, fixture.TargetLinks));
        Check(HubComponents.Required.All(id => registry.Backups.DefaultSelection.Contains(id, StringComparer.Ordinal)), "Default export selection missing required component");
        Check(registry.Backups.DefaultSelection.Contains(RadimHub.Modules.ArchiveTool.ArchiveToolModule.Id, StringComparer.Ordinal), "Default export selection missing Singularity");
        var lifecycle = new RecoveryLifecycle(fixture.Gate, registry, HubComponents.Required, fixture.Tasks, enableRestore: true);
        Check(RecoveryStartup.Start(lifecycle, () => new object()).Result.Outcome == RestoreOutcome.Clean && lifecycle.CanRestore,
            "Complete registration must allow restore");
        Check(registry.Get(BackupComponentIds.Rozcestnik).Settings<RozcestnikPortable>().Read().Groups.Length == 0,
            "Missing Rozcestník reads as empty");
        Check(Application.OpenForms.Count == forms && !Directory.Exists(fixture.Target.Root) && !File.Exists(fixture.TargetLinks),
            "Registration must not open UI or create documents");
    }

    private static void ReadOnlyPreview()
    {
        using var fixture = new Fixture();
        fixture.SeedSource();
        byte[] backup = fixture.ExportAll();
        var registry = new ComponentRegistry(HubComponents.Providers(fixture.Target, fixture.TargetLinks));
        var planner = new RestorePlanner(new BackupEngine(registry.Backups), Targets(registry), RestorePlanners(registry));
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
        {
            var plan = planner.Preview(backup, V1CompatibleComponents, mode);
            Check(plan.Preview.Count == StoreCount && plan.CanApply, $"Preview must cover all {StoreCount} V1-compatible stores without conflicts (got {plan.Preview.Count})");
        }
        // Heritage (Archivist) intentionally requires disk-based Backup V2 restore and refuses legacy V1 in-memory preview.
        Throws<InvalidOperationException>(() => planner.Preview(backup, [RadimHub.Modules.Archivist.ArchivistModule.Id], RestoreMode.Replace));
        string empty = Path.Combine(fixture.Root, "empty-export.json");
        new BackupEngine(registry.Backups).ExportManualAsync(empty).GetAwaiter().GetResult();
        Check(!Directory.Exists(fixture.Target.Root) && !Directory.Exists(Path.GetDirectoryName(fixture.TargetLinks)),
            "Preview or export created a missing document or folder");
    }

    private static void Selective()
    {
        using var fixture = new Fixture();
        fixture.SeedSource();
        fixture.SeedTarget();
        byte[] backup = fixture.ExportAll();
        var untouched = fixture.Snapshot();
        var plan = fixture.Lifecycle.Planner.Preview(backup, [BackupComponentIds.Rozcestnik], RestoreMode.Replace);
        Check(plan.Preview.Select(item => item.ComponentId).Distinct().SequenceEqual([BackupComponentIds.Rozcestnik]));
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed);
        var after = fixture.Snapshot();
        Check(!after[fixture.TargetLinks].AsSpan().SequenceEqual(untouched[fixture.TargetLinks]), "Selected store was not restored");
        foreach (var (path, bytes) in untouched.Where(entry => entry.Key != fixture.TargetLinks))
            Check(after[path].AsSpan().SequenceEqual(bytes), "Unselected store changed: " + path);

        untouched = after;
        plan = fixture.Lifecycle.Planner.Preview(backup, [BackupComponentIds.Kalendar, BackupComponentIds.Shell], RestoreMode.Replace);
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed);
        after = fixture.Snapshot();
        Check(after[fixture.TargetLinks].AsSpan().SequenceEqual(untouched[fixture.TargetLinks]), "Unselected Rozcestník changed");
        Check(!after[fixture.TargetCalendar].AsSpan().SequenceEqual(untouched[fixture.TargetCalendar]), "Kalendář was not restored");
    }

    private static void GateBlocksWriters()
    {
        using var fixture = new Fixture();
        fixture.SeedTarget();
        // Writers share the gate (SPB-07E.2); a held exclusive phase refuses them after a short wait.
        var writers = new RestoreGate(fixture.Gate.Root) { WriterWait = TimeSpan.FromMilliseconds(200) };
        var links = new LinkStore(fixture.TargetLinks, enterWriter: writers.EnterWriter);
        AppData data = links.LoadOrCreate().Data!;
        var calendar = new CalendarStore(CalendarDirectory(fixture.Target), writers.EnterWriter);
        var document = calendar.Load().Document;
        var settings = new ShellSettingsStore(fixture.Target.ShellDirectory, writers.EnterWriter);
        settings.Load();
        var schedule = new BackupScheduleStore(fixture.Target, writers.EnterWriter);
        var snapshot = schedule.Load();
        var before = fixture.Snapshot();
        data.Settings.SortMode = LinkSortMode.GroupAscending;
        using (fixture.Gate.EnterExclusive())
        {
            Check(!links.TrySave(data, out string? error) && error!.Contains("obnovou"), "Rozcestník write must be refused");
            Check(!calendar.Save(document, out _), "Kalendář write must be refused");
            Check(!settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "Shell settings write must be refused");
            Throws<IOException>(() => schedule.SaveLocal(snapshot, new SchedulePreferences { Enabled = true }));
            var after = fixture.Snapshot();
            Check(before.All(entry => after[entry.Key].AsSpan().SequenceEqual(entry.Value)), "A blocked writer changed data");
        }
        Check(links.TrySave(data, out _) && calendar.Save(document, out _) &&
            settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "Writers must recover after release");
        schedule.SaveLocal(snapshot, new SchedulePreferences { Enabled = true });
    }

    private static void PartialFailure()
    {
        using var fixture = new Fixture();
        fixture.SeedSource();
        fixture.SeedTarget();
        File.Delete(CalendarTransfer.FilePath(CalendarDirectory(fixture.Target))); // Absence must be restored too.
        byte[] backup = fixture.ExportAll();
        var before = fixture.Snapshot();
        var plan = fixture.Lifecycle.Planner.Preview(backup, V1CompatibleComponents, RestoreMode.Replace);
        Check(plan.CanApply && plan.Preview.Count == StoreCount);
        RestoreResult result;
        // shell.settings is applied last; its held document lock fails publication after the other real adapters applied.
        string settings = Path.Combine(fixture.Target.ShellDirectory, ShellSettingsStore.FileName);
        using (new FileStream(settings + ".write.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            result = fixture.Apply(plan);
        Check(result.Outcome == RestoreOutcome.RolledBack, "Partial failure must roll back, got " + result.Outcome);
        var after = fixture.Snapshot();
        Check(after.Count == before.Count && before.All(entry => after.TryGetValue(entry.Key, out var bytes) && bytes.AsSpan().SequenceEqual(entry.Value)),
            "Rollback did not restore every real store exactly");
        Check(!File.Exists(CalendarTransfer.FilePath(CalendarDirectory(fixture.Target))), "Originally missing calendar was not removed");
        Check(fixture.Apply(fixture.Lifecycle.Planner.Preview(backup, V1CompatibleComponents, RestoreMode.Replace)).Outcome ==
            RestoreOutcome.Committed, "Restore after release must commit");
    }

    // ----- Helpers -----

    // Shell settings and schedule, Rozcestník, Image Converter (3), XML Feed Explorer (2), Kalendář (2) and Memoir (1).
    // Mastermind and Heritage (Archivist) use disk-based Backup V2 restore rather than legacy V1 in-memory preview.
    private static readonly string[] V1CompatibleComponents =
    [
        BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter,
        BackupComponentIds.XmlFeedExplorer, BackupComponentIds.Kalendar, BackupComponentIds.Memoir
    ];
    private const int StoreCount = 11;

    private static IEnumerable<IComponentRestorePlanner> RestorePlanners(ComponentRegistry registry) =>
        (IEnumerable<IComponentRestorePlanner>)typeof(ComponentRegistry).GetProperty("RestorePlanners",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(registry)!;

    private static IEnumerable<IRestoreTarget> Targets(ComponentRegistry registry) =>
        (IEnumerable<IRestoreTarget>)typeof(ComponentRegistry).GetProperty("Targets",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(registry)!;

    private static string CalendarDirectory(HubPaths paths) => paths.ModuleDirectory(BackupComponentIds.Kalendar);

    internal static AppData Sample()
    {
        var data = new AppData
        {
            Groups = [LinkGroup.Create("Práce", GroupIconType.Work, "work"), LinkGroup.Create("Nástroje", GroupIconType.Tools, "tools")],
            Links =
            [
                Link("a1", "Projekt", @"D:\Data\Projekt", "work", ItemIconType.Folder, "green"),
                Link("a2", "Kalkulačka", "calc.exe", "tools", ItemIconType.File, "orange"),
                Link("a3", "Web", "https://example.com/", "work")
            ]
        };
        data.Settings.SortMode = LinkSortMode.GroupAscending;
        data.Settings.ViewMode = ItemViewMode.List;
        data.Settings.ListColumnCount = 2;
        data.Normalize();
        data.Settings.GetGroupView("work").ViewMode = ItemViewMode.Condensed;
        data.Settings.GetGroupView("work").CondensedColumnCount = 4;
        data.Settings.GetGroupView(LinkGroups.AllId).TileColumnCount = 5;
        return data;
    }

    private static LinkItem Link(string id, string name, string path, string group, ItemIconType icon = ItemIconType.File,
        string color = "blue") => new() { Id = id, Name = name, Path = path, GroupId = group, IconType = icon, ColorId = color };

    internal static void Write(string path, AppData data)
    {
        data.Normalize();
        WriteRaw(path, data);
    }

    private static void WriteRaw(string path, AppData data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, LinkStore.Serialize(data));
    }

    private static AppData Read(string path) => LinkStore.ParseCurrent(File.ReadAllBytes(path));

    private static bool Same(AppData a, AppData b) =>
        Encoding.UTF8.GetString(LinkStore.Serialize(a)) == Encoding.UTF8.GetString(LinkStore.Serialize(b));

    private static void Check(bool condition, string message = "Rozcestník transfer assertion failed.")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "rh07b3-" + Guid.NewGuid().ToString("N"));
        public HubPaths Source { get; }
        public HubPaths Target { get; }
        public string SourceLinks { get; }
        public string TargetLinks { get; }
        public string TargetCalendar => CalendarTransfer.FilePath(CalendarDirectory(Target));
        public RestoreGate Gate { get; }
        public TaskService Tasks { get; } = new();
        public ComponentRegistry Registry { get; }
        public RecoveryLifecycle Lifecycle { get; }
        public RestorePlanner Planner => Lifecycle.Planner;

        public Fixture()
        {
            Directory.CreateDirectory(Root);
            Source = new(Path.Combine(Root, "source"));
            Target = new(Path.Combine(Root, "target"));
            SourceLinks = Path.Combine(Root, "source-rozcestnik", "links.json");
            TargetLinks = Path.Combine(Root, "target-rozcestnik", "links.json");
            Gate = new(Path.Combine(Root, "recovery"));
            Registry = new(HubComponents.Providers(Target, TargetLinks));
            Lifecycle = new(Gate, Registry, HubComponents.Required, Tasks, enableRestore: true);
        }

        public byte[] Export(string links)
        {
            string path = Path.Combine(Root, $"backup-{Guid.NewGuid():N}.json");
            new BackupEngine(new BackupRegistry([RozcestnikTransfer.Backup(links)])).ExportManualAsync(path).GetAwaiter().GetResult();
            return File.ReadAllBytes(path);
        }

        public byte[] ExportAll()
        {
            string path = Path.Combine(Root, $"backup-{Guid.NewGuid():N}.json");
            new BackupEngine(new ComponentRegistry(HubComponents.Providers(Source, SourceLinks)).Backups).ExportManualAsync(path)
                .GetAwaiter().GetResult();
            return File.ReadAllBytes(path);
        }

        public RestorePlan Preview(byte[] backup, RestoreMode mode, params RestoreResolution[] resolutions) =>
            Planner.Preview(backup, [BackupComponentIds.Rozcestnik], mode, resolutions);

        public RestoreResult Apply(RestorePlan plan) => new RestoreCoordinator(Gate, Planner).Apply(plan, plan.ConfirmationHash);

        public void SeedSource()
        {
            Write(SourceLinks, Sample());
            Directory.CreateDirectory(CalendarDirectory(Source));
            File.WriteAllBytes(CalendarTransfer.FilePath(CalendarDirectory(Source)), CalendarDocument.Create(
                [new CalendarNote(Guid.Parse("8d0c4e1a-0000-4000-8000-000000000001"), 1, "Dovolená", new(2026, 12, 21), new(2026, 12, 23), NoteKind.Volno)], 2).ToJson());
            Directory.CreateDirectory(Source.ShellDirectory);
            File.WriteAllBytes(Path.Combine(Source.ShellDirectory, ShellSettingsStore.FileName),
                ShellSettingsStore.Serialize(new ShellSettings { Theme = HubTheme.Light, Width = 1300, Height = 850 }));
            new BackupScheduleStore(Source).SaveLocal(new BackupScheduleStore(Source).Load(),
                new SchedulePreferences { Enabled = true, IntervalDays = 2, Retention = 5 });
        }

        public void SeedTarget()
        {
            AppData local = Sample();
            local.Links.RemoveAt(0);
            Write(TargetLinks, local);
            Directory.CreateDirectory(CalendarDirectory(Target));
            File.WriteAllBytes(TargetCalendar, CalendarDocument.Create(
                [new CalendarNote(Guid.Parse("8d0c4e1a-0000-4000-8000-000000000002"), 1, "Lékař", new(2026, 12, 9), new(2026, 12, 9), NoteKind.Lekar)], 2).ToJson());
            Directory.CreateDirectory(Target.ShellDirectory);
            File.WriteAllBytes(Path.Combine(Target.ShellDirectory, ShellSettingsStore.FileName), ShellSettingsStore.Serialize(new ShellSettings()));
            new BackupScheduleStore(Target).SaveLocal(new BackupScheduleStore(Target).Load(), new SchedulePreferences());
        }

        /// <summary>Bytes of every data document of the target (lock sidecars excluded).</summary>
        public Dictionary<string, byte[]> Snapshot() =>
            new[] { Target.Root, Path.GetDirectoryName(TargetLinks)! }.Where(Directory.Exists)
                .SelectMany(directory => Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories))
                .ToDictionary(path => path, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);

        public void Dispose()
        {
            Tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            Tasks.Dispose();
            Directory.Delete(Root, recursive: true);
        }
    }
}
