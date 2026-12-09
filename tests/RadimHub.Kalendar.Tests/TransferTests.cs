using RadimHub.Backup;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;

/// <summary>SPB-07B: záloha a obnova Kalendáře na smyšlených datech v dočasných složkách.</summary>
internal static partial class TransferTests
{
    private static readonly DateOnly Day = new(2026, 12, 2);

    public static void Register(Action<string, Action> run)
    {
        run("Transfer: replace round-trip keeps ids, sequence gaps, dates, text and nextSequence", ReplaceRoundTrip);
        run("Transfer: export and preview read without creating folder or file; corrupt local data is refused", ReadOnlyAccess);
        run("Transfer: merge keeps local order, appends imports in order and renumbers collisions", MergeOrder);
        run("Transfer: merge identity conflict needs explicit choice and copy gets a new id", MergeIdentity);
        run("Transfer: sequence overflow stops the plan without change", SequenceOverflow);
        run("Transfer: stale store cannot overwrite a restored calendar", StaleStore);
        run("Transfer: shared gate refuses calendar writes during restore without permanent block", GateBlocksWriter);
        RegisterTimed(run);
    }

    internal static CalendarNote Note(long sequence, string text, int day = 0, int days = 1, NoteKind kind = NoteKind.Jine, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), sequence, text, Day.AddDays(day), Day.AddDays(day + days - 1), kind);

    internal static void Save(string directory, CalendarDocument document)
    {
        var store = new CalendarStore(directory);
        Assert.True(store.Load().CanSave, "Seed load failed");
        Assert.True(store.Save(document, out string? error), error ?? "Seed save failed");
    }

    internal static byte[] Export(TempFolder temp, string directory)
    {
        string path = Path.Combine(temp.Root, $"backup-{Guid.NewGuid():N}.json");
        new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(directory)])).ExportManualAsync(path).GetAwaiter().GetResult();
        return File.ReadAllBytes(path);
    }

    internal static RestorePlanner Planner(string directory) =>
        new(new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(directory)])), [CalendarTransfer.Restore(directory)]);

    internal static RestorePlan Preview(string directory, byte[] backup, RestoreMode mode, params RestoreResolution[] resolutions) =>
        PreviewWith(directory, backup, mode, resolutions).Plan;

    internal static (RestorePlan Plan, RestorePlanner Planner) PreviewWith(string directory, byte[] backup, RestoreMode mode,
        params RestoreResolution[] resolutions)
    {
        var planner = Planner(directory);
        return (planner.Preview(backup, [BackupComponentIds.Kalendar], mode, resolutions), planner);
    }

    /// <summary>The coordinator must use the planner instance that produced the plan.</summary>
    internal static RestoreResult Apply(TempFolder temp, (RestorePlan Plan, RestorePlanner Planner) preview) =>
        new RestoreCoordinator(new RestoreGate(Path.Combine(temp.Root, "Recovery")), preview.Planner)
            .Apply(preview.Plan, preview.Plan.ConfirmationHash);

    private static void ReplaceRoundTrip()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        var original = CalendarDocument.Create([
            Note(3, "Dovolená \"Alfa\" – Šumava 🏔", day: 26, days: 10, kind: NoteKind.Volno),
            Note(7, "Home office \\ sdílený disk", day: 1, kind: NoteKind.HomeOffice),
            Note(40, "Lékař 8:30", day: -3, kind: NoteKind.Lekar)], 55);
        Save(source, original);
        var local = Note(1, "Místní poznámka k nahrazení");
        Save(target, CalendarDocument.Create([local], 2));
        byte[] backup = Export(temp, source);

        var preview = PreviewWith(target, backup, RestoreMode.Replace);
        var plan = preview.Plan;
        var changes = plan.Preview.Single().Changes;
        Assert.True(plan.CanApply && changes.Single(c => c.ItemId == local.Id).Kind == RestoreChangeKind.Removed &&
            changes.Count(c => c.Kind == RestoreChangeKind.Added) == 3, "Replace preview must show removal and additions");
        Assert.Equal(RestoreOutcome.Committed, Apply(temp, preview).Outcome);

        CalendarDocument restored = CalendarTransfer.Read(target);
        Assert.True(restored.Notes.SequenceEqual(original.Notes), "Notes, ids, order, dates or text changed");
        Assert.Equal(55L, restored.NextSequence);
        Assert.True(File.ReadAllBytes(CalendarTransfer.FilePath(source)).AsSpan()
            .SequenceEqual(File.ReadAllBytes(CalendarTransfer.FilePath(target))), "Restored bytes differ from source");
    }

    private static void ReadOnlyAccess()
    {
        using var temp = new TempFolder();
        string missing = Path.Combine(temp.Root, "never-opened");
        byte[] backup = Export(temp, missing);
        Assert.True(!Directory.Exists(missing), "Export created the calendar folder");
        var empty = new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(missing)])).Validate(backup).Components.Single();
        var portable = System.Text.Json.JsonSerializer.Deserialize<CalendarPortableV2>(empty.Payload, CalendarTransfer.PayloadJson)!;
        Assert.True(portable is { SchemaVersion: 1, NextSequence: 1, Notes.Length: 0, Layout.State: CalendarPortableLayout.Default },
            "Missing calendar must export as an empty payload");

        string other = Path.Combine(temp.Root, "other-missing");
        Assert.True(Preview(other, backup, RestoreMode.Replace).CanApply && !Directory.Exists(other), "Preview created the folder");

        string corrupt = Path.Combine(temp.Root, "corrupt");
        Directory.CreateDirectory(corrupt);
        byte[] bad = "{\"schemaVersion\":1,\"nextSequence\":1,\"notes\":[],\"x\":1}"u8.ToArray();
        File.WriteAllBytes(CalendarTransfer.FilePath(corrupt), bad);
        Throws<BackupExportException>(() => Export(temp, corrupt));
        Throws<InvalidDataException>(() => Preview(corrupt, backup, RestoreMode.Replace));
        Assert.SameBytes(bad, CalendarTransfer.FilePath(corrupt));
        Assert.Equal(1, Directory.GetFiles(corrupt).Length);
    }

    private static void MergeOrder()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        var a = Note(1, "Společná A");
        var b = Note(5, "Místní B", day: 1);
        Save(target, CalendarDocument.Create([a, b], 6));
        var c = Note(2, "Dovezená C", day: 2);
        var d = Note(10, "Dovezená D", day: 3);
        var e = Note(4, "Dovezená E", day: 4);
        Save(source, CalendarDocument.Create([c, a with { Sequence = 3 }, e, d], 20));

        var preview = PreviewWith(target, Export(temp, source), RestoreMode.Merge);
        var plan = preview.Plan;
        var changes = plan.Preview.Single().Changes;
        Assert.True(plan.CanApply, "Identical note must not conflict");
        Assert.True(changes.Single(x => x.ItemId == a.Id).Kind == RestoreChangeKind.Preserved &&
            changes.Single(x => x.ItemId == b.Id).Kind == RestoreChangeKind.Preserved, "Local notes must stay");
        Assert.True(changes.Single(x => x.ItemId == c.Id).AfterName!.EndsWith("pořadí 2 → 6", StringComparison.Ordinal) &&
            changes.Single(x => x.ItemId == e.Id).AfterName!.EndsWith("pořadí 4 → 7", StringComparison.Ordinal) &&
            !changes.Single(x => x.ItemId == d.Id).AfterName!.Contains("pořadí", StringComparison.Ordinal), "Renumbering must be shown");
        Assert.Equal(RestoreOutcome.Committed, Apply(temp, preview).Outcome);

        CalendarDocument merged = CalendarTransfer.Read(target);
        Assert.True(merged.Notes.Select(n => (n.Id, n.Sequence)).SequenceEqual(
            [(a.Id, 1L), (b.Id, 5L), (c.Id, 6L), (e.Id, 7L), (d.Id, 10L)]), "Merged order is wrong");
        Assert.Equal(20L, merged.NextSequence);
        Assert.True(merged.Notes.Select(n => n.Text).SequenceEqual(["Společná A", "Místní B", "Dovezená C", "Dovezená E", "Dovezená D"]));
    }

    private static void MergeIdentity()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        var local = Note(1, "Místní znění");
        var other = Note(2, "Jiná místní");
        Save(target, CalendarDocument.Create([local, other], 3));
        Save(source, CalendarDocument.Create([local with { Sequence = 9, Text = "Dovezené znění", Kind = NoteKind.Volno }], 10));
        byte[] backup = Export(temp, source);
        var key = new ConflictKey(CalendarTransfer.TargetId, local.Id, RestoreConflictKind.Identity);

        var open = Preview(target, backup, RestoreMode.Merge);
        Assert.True(!open.CanApply && open.Preview.Single().Conflicts.Single().Key == key, "Different content must conflict");
        Assert.True(!Preview(target, backup, RestoreMode.Merge, new RestoreResolution(key, RestoreChoice.CopyIncoming, Id: other.Id)).CanApply,
            "Copy must not reuse an existing id");
        Assert.True(Preview(target, backup, RestoreMode.Merge, new RestoreResolution(key, RestoreChoice.KeepLocal))
            .Preview.Single().Changes.All(x => x.Kind == RestoreChangeKind.Preserved), "KeepLocal must change nothing");

        var use = Preview(target, backup, RestoreMode.Merge, new RestoreResolution(key, RestoreChoice.UseIncoming));
        Assert.True(use.CanApply && use.Preview.Single().Changes.Single(x => x.ItemId == local.Id).Kind == RestoreChangeKind.Changed);

        Guid copy = Guid.NewGuid();
        var preview = PreviewWith(target, backup, RestoreMode.Merge, new RestoreResolution(key, RestoreChoice.CopyIncoming, Id: copy));
        var plan = preview.Plan;
        Assert.True(plan.CanApply, "Valid copy must resolve the conflict");
        Assert.Equal(RestoreOutcome.Committed, Apply(temp, preview).Outcome);
        CalendarDocument merged = CalendarTransfer.Read(target);
        Assert.True(merged.Find(local.Id) == local && merged.Find(other.Id) == other, "Local notes changed");
        Assert.True(merged.Find(copy) is { Sequence: 9, Text: "Dovezené znění", Kind: NoteKind.Volno }, "Copy missing or wrong");
        Assert.Equal(10L, merged.NextSequence);
    }

    private static void SequenceOverflow()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        Save(target, CalendarDocument.Create([Note(long.MaxValue - 1, "Poslední pořadí")], long.MaxValue));
        Save(source, CalendarDocument.Create([Note(1, "Nová")], 2));
        byte[] before = File.ReadAllBytes(CalendarTransfer.FilePath(target));
        byte[] backup = Export(temp, source);
        Throws<InvalidDataException>(() => Preview(target, backup, RestoreMode.Merge));
        Assert.True(Preview(target, backup, RestoreMode.Replace).CanApply, "Replace does not renumber");
        Assert.SameBytes(before, CalendarTransfer.FilePath(target));
    }

    private static void StaleStore()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        var oldNote = Note(1, "Původní stav editoru");
        Save(target, CalendarDocument.Create([oldNote], 2));
        var stale = new CalendarStore(target);
        CalendarDocument editorView = stale.Load().Document;
        Save(source, CalendarDocument.Create([Note(1, "Obnovený stav")], 2));

        var preview = PreviewWith(target, Export(temp, source), RestoreMode.Replace);
        var plan = preview.Plan;
        Assert.Equal(RestoreOutcome.Committed, Apply(temp, preview).Outcome);
        byte[] restored = File.ReadAllBytes(CalendarTransfer.FilePath(target));
        Assert.True(!stale.Save(editorView, out _) && !stale.CanSave, "Stale store must not save");
        Assert.SameBytes(restored, CalendarTransfer.FilePath(target));
    }

    private static void GateBlocksWriter()
    {
        using var temp = new TempFolder();
        string directory = Path.Combine(temp.Root, "calendar");
        // Writers share the gate (SPB-07E.2); a held exclusive phase refuses them after a short wait.
        var gate = new RestoreGate(Path.Combine(temp.Root, "Recovery")) { WriterWait = TimeSpan.FromMilliseconds(200) };
        var store = new CalendarStore(directory, gate.EnterWriter);
        Assert.True(store.Load().CanSave);
        Assert.True(store.Save(CalendarDocument.Create([Note(1, "Před obnovou")], 2), out _), "Unblocked save failed");
        byte[] before = File.ReadAllBytes(CalendarTransfer.FilePath(directory));
        using (gate.EnterExclusive())
        {
            Assert.True(!store.Save(CalendarDocument.Empty, out string? error) && error!.Contains("obnovou", StringComparison.Ordinal),
                "Save must fail while the gate is held");
            Assert.True(store.CanSave, "Busy gate must not permanently block the store");
            Assert.SameBytes(before, CalendarTransfer.FilePath(directory));
        }
        Assert.True(store.Save(CalendarDocument.Empty, out _), "Save after release failed");
    }

    internal static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
}
