using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;

/// <summary>RH-077 CAL-S1: payload verze 2, starší zálohy a adaptéry, preference rozložení. Jen smyšlená data.</summary>
internal static partial class TransferTests
{
    private static readonly TimeSlot Slot = new(9 * 60, 90);

    private static void RegisterTimed(Action<string, Action> run)
    {
        run("Timed transfer: payload 2 round-trip keeps time, details, schema and layout", PayloadTwoRoundTrip);
        run("Timed transfer: payload 1 keeps its original strict contract", PayloadOneStrict);
        run("Timed transfer: payload 2 validates time, details and layout strictly", PayloadTwoStrict);
        run("Timed transfer: older Calendar adapter marks payload 2 unsupported, others restore", OlderAdapter);
        run("Timed transfer: old backup never downgrades a schema 2 calendar", NoDowngrade);
        run("Timed transfer: replace of schema 2 into schema 1 keeps a verified recovery copy", RestoreMigrationCopy);
        run("Timed transfer: merge conflicts and resolutions carry time and details", MergeTimed);
        run("Timed transfer: merge renumbering keeps time and details", MergeRenumberTimed);
        run("Layout restore: replace takes valid value, merge keeps local, missing value changes nothing", LayoutRestoreModes);
        run("Layout restore: unreadable local file is never overwritten and notes still restore", LayoutUnreadableLocal);
        run("Layout restore: export with unreadable preferences is marked, not hidden", LayoutUnreadableExport);
        run("Layout restore: failed preference write rolls back the calendar too", LayoutRollback);
        run("Layout restore: interruption and cancellation roll back both targets", LayoutInterrupted);
        RegisterAccess(run);
    }

    // ---- pomocné -----------------------------------------------------------------------------

    private static CalendarNote Timed(long sequence, string text, TimeSlot? time, string? detail = null, int day = 0, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), sequence, text, Day.AddDays(day), Day.AddDays(day), NoteKind.Jine, time, detail);

    private static IRestoreTarget[] Targets(string directory) => [.. CalendarTransfer.RestoreTargets(directory)];

    private static (RestorePlan Plan, RestorePlanner Planner) PreviewBoth(string directory, byte[] backup, RestoreMode mode,
        params RestoreResolution[] resolutions)
    {
        var planner = new RestorePlanner(new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(directory)])), Targets(directory));
        return (planner.Preview(backup, [BackupComponentIds.Kalendar], mode, resolutions), planner);
    }

    private static RestoreResult ApplyWith(TempFolder temp, (RestorePlan Plan, RestorePlanner Planner) preview,
        Action<RestorePoint, int>? checkpoint = null, CancellationToken token = default)
    {
        var coordinator = new RestoreCoordinator(new RestoreGate(Path.Combine(temp.Root, "Recovery")), preview.Planner) { Checkpoint = checkpoint };
        return coordinator.Apply(preview.Plan, preview.Plan.ConfirmationHash, token);
    }

    private static void SaveLayout(string directory, int percent)
    {
        var store = new CalendarLayoutStore(directory);
        store.Load();
        Assert.True(store.Save(new CalendarLayout(percent), out string? error), error ?? "Layout save failed");
    }

    private static ComponentPreview LayoutPreview(RestorePlan plan) => plan.Preview.Single(p => p.TargetId == CalendarTransfer.LayoutTargetId);

    private static JsonElement Payload(byte[] backup) =>
        new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(Path.Combine(Path.GetTempPath(), "unused"))])).Validate(backup)
            .Components.Single(c => c.Id == BackupComponentIds.Kalendar).Payload;

    /// <summary>Záloha s ručně zadaným payloadem Calendaru (verze a obsah), aby šlo ověřit striktní čtení.</summary>
    private static byte[] BackupWith(TempFolder temp, int version, object payload)
    {
        string path = Path.Combine(temp.Root, $"crafted-{Guid.NewGuid():N}.json");
        var adapter = BackupAdapter.Create<System.Text.Json.Nodes.JsonNode>(BackupComponentIds.Kalendar, version,
            _ => ValueTask.FromResult(JsonSerializer.SerializeToNode(payload)!));
        new BackupEngine(new BackupRegistry([adapter])).ExportManualAsync(path).GetAwaiter().GetResult();
        return File.ReadAllBytes(path);
    }

    private static bool Refused(TempFolder temp, int version, object payload)
    {
        byte[] backup = BackupWith(temp, version, payload);
        try { new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(temp.Root)])).Validate(backup); }
        catch (InvalidDataException) { return true; }
        catch (JsonException) { return true; }
        return false;
    }

    private static object V1Note(object? extra = null)
    {
        var note = new Dictionary<string, object> { ["id"] = Guid.NewGuid(), ["sequence"] = 1, ["text"] = "A", ["from"] = "2026-12-02",
            ["to"] = "2026-12-02", ["kind"] = "jine" };
        if (extra is IDictionary<string, object> more) foreach (var (key, value) in more) note[key] = value;
        return note;
    }

    // ---- payload -----------------------------------------------------------------------------

    private static void PayloadTwoRoundTrip()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        var original = CalendarDocument.Create([Note(1, "Bez času"), Timed(4, "Porada", Slot, "Řádek 1\nŘádek 2"),
            Timed(9, "Celý den", new TimeSlot(0, 1440)), Note(12, "Volno", day: 3, days: 4, kind: NoteKind.Volno) with { Detail = "Hory" }], 20);
        Save(source, original);
        SaveLayout(source, 44);
        Save(target, CalendarDocument.Create([Note(1, "Místní")], 2));
        byte[] backup = Export(temp, source);
        JsonElement payload = Payload(backup);
        Assert.True(payload.GetProperty("schemaVersion").GetInt32() == 2 && payload.GetProperty("layout").GetProperty("weekPercent").GetInt32() == 44,
            "Payload 2 lacks schema or layout");
        Assert.Equal(2, new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(source)])).Validate(backup).Components.Single().PayloadVersion);

        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, PreviewBoth(target, backup, RestoreMode.Replace)));
        CalendarDocument restored = CalendarTransfer.Read(target);
        Assert.True(restored.SameAs(original) && restored.Schema == 2, "Restored calendar differs");
        Assert.True(File.ReadAllBytes(CalendarTransfer.FilePath(source)).AsSpan().SequenceEqual(File.ReadAllBytes(CalendarTransfer.FilePath(target))),
            "Restored bytes differ");
        Assert.Equal(44, new CalendarLayoutStore(target).Load().Layout.WeekPercent);
    }

    private static RestoreOutcome Outcome(TempFolder temp, (RestorePlan Plan, RestorePlanner Planner) preview) =>
        ApplyWith(temp, preview, null).Outcome;

    private static void PayloadOneStrict()
    {
        using var temp = new TempFolder();
        var good = new { nextSequence = 2, notes = new[] { V1Note() } };
        Assert.True(!Refused(temp, 1, good), "Valid payload 1 refused");
        Assert.True(Refused(temp, 1, new { nextSequence = 2, notes = new[] { V1Note(new Dictionary<string, object> { ["start"] = "09:00", ["durationMinutes"] = 30 }) } }),
            "Payload 1 accepted time");
        Assert.True(Refused(temp, 1, new { nextSequence = 2, notes = new[] { V1Note(new Dictionary<string, object> { ["detail"] = "x" }) } }),
            "Payload 1 accepted detail");
        Assert.True(Refused(temp, 1, new { schemaVersion = 1, nextSequence = 2, notes = new[] { V1Note() } }), "Payload 1 accepted schemaVersion");
        Assert.True(Refused(temp, 1, new { nextSequence = 2, notes = new[] { V1Note() }, layout = new { state = "default" } }), "Payload 1 accepted layout");

        // Platný payload 1 se obnoví jako dokument schématu 1 a zapíše bajtově shodně s 0.4.0.
        string target = Path.Combine(temp.Root, "target");
        var preview = PreviewBoth(target, BackupWith(temp, 1, good), RestoreMode.Replace);
        Assert.True(LayoutPreview(preview.Plan).Changes.Single().AfterName!.Contains("záloha preference neobsahuje"), "Missing layout not explained");
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, preview));
        Assert.True(CalendarTransfer.Read(target).Schema == 1 && !File.ReadAllText(CalendarTransfer.FilePath(target)).Contains("\"start\""));
        Assert.True(!File.Exists(CalendarLayoutStore.PathOf(target)), "Missing layout created workspace.json");
    }

    private static void PayloadTwoStrict()
    {
        using var temp = new TempFolder();
        object Doc(int schema, object note, object? layout = null) =>
            layout is null ? new { schemaVersion = schema, nextSequence = 2, notes = new[] { note } }
                : new { schemaVersion = schema, nextSequence = 2, notes = new[] { note }, layout };
        Dictionary<string, object> With(params (string Key, object Value)[] values) => values.ToDictionary(v => v.Key, v => v.Value);
        Assert.True(!Refused(temp, 2, Doc(2, V1Note(With(("start", "09:00"), ("durationMinutes", 30), ("detail", "x"))), new { state = "saved", weekPercent = 35 })),
            "Valid payload 2 refused");
        var bad = new (object Payload, string Why)[]
        {
            (Doc(1, V1Note(With(("start", "09:00"), ("durationMinutes", 30)))), "schema 1 with time"),
            (Doc(1, V1Note(With(("detail", "x")))), "schema 1 with detail"),
            (Doc(3, V1Note()), "schema 3"),
            (Doc(2, V1Note(With(("start", "09:00")))), "start only"),
            (Doc(2, V1Note(With(("durationMinutes", 30)))), "duration only"),
            (Doc(2, V1Note(With(("start", "23:00"), ("durationMinutes", 61)))), "past midnight"),
            (Doc(2, V1Note(With(("start", "9:00"), ("durationMinutes", 30)))), "start format"),
            (Doc(2, V1Note(With(("start", "09:00"), ("durationMinutes", 0)))), "zero duration"),
            (Doc(2, V1Note(With(("start", "09:00"), ("durationMinutes", 2147483647)))), "int max duration"),
            (Doc(2, V1Note(With(("start", "09:00"), ("durationMinutes", 30), ("to", "2026-12-03")))), "multi-day timed"),
            (Doc(2, V1Note(With(("detail", "")))), "empty detail"),
            (Doc(2, V1Note(With(("detail", new string('x', 2001))))), "long detail"),
            (Doc(2, V1Note(With(("detail", "a\tb")))), "tab in detail"),
            (Doc(2, V1Note(With(("end", "10:00")))), "unknown note property"),
            (Doc(2, V1Note(), new { state = "saved", weekPercent = 90 }), "layout out of range"),
            (Doc(2, V1Note(), new { state = "saved" }), "saved layout without value"),
            (Doc(2, V1Note(), new { state = "default", weekPercent = 40 }), "default layout with value"),
            (Doc(2, V1Note(), new { state = "other" }), "unknown layout state"),
            (Doc(2, V1Note(), new { state = "saved", weekPercent = 40, x = 1 }), "unknown layout property"),
        };
        foreach (var (payload, why) in bad) Assert.True(Refused(temp, 2, payload), "Payload 2 accepted: " + why);
        Assert.True(Refused(temp, 3, Doc(2, V1Note())) is false, "Payload 3 must be unsupported, not invalid");
        var future = new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(temp.Root)])).Validate(BackupWith(temp, 3, Doc(2, V1Note())));
        Assert.Equal(BackupComponentStatus.UnsupportedPayloadVersion, future.Components.Single().Status);
    }

    /// <summary>Adaptér Calendaru 0.4.0: payload 1, bez převodu. Druhá komponenta je jednoduchý dokument.</summary>
    private static void OlderAdapter()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), other = Path.Combine(temp.Root, "other");
        Save(source, CalendarDocument.Create([Timed(1, "Porada", Slot)], 2));
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "value.json"), "{\"value\":\"původní\"}");
        string path = Path.Combine(temp.Root, "mixed.json");
        var otherAdapter = BackupAdapter.Create<OtherPayload>(BackupComponentIds.Rozcestnik, 1, _ => ValueTask.FromResult(new OtherPayload("ze zálohy")));
        new BackupEngine(new BackupRegistry([CalendarTransfer.Backup(source), otherAdapter])).ExportManualAsync(path).GetAwaiter().GetResult();
        byte[] backup = File.ReadAllBytes(path);

        var oldCalendar = BackupAdapter.Create<CalendarPortable>(BackupComponentIds.Kalendar, 1,
            _ => ValueTask.FromResult(new CalendarPortable(1, [])));
        var oldEngine = new BackupEngine(new BackupRegistry([oldCalendar, otherAdapter]));
        var components = oldEngine.Validate(backup).Components.ToDictionary(c => c.Id);
        Assert.Equal(BackupComponentStatus.UnsupportedPayloadVersion, components[BackupComponentIds.Kalendar].Status);
        Assert.Equal(BackupComponentStatus.Supported, components[BackupComponentIds.Rozcestnik].Status);

        var planner = new RestorePlanner(oldEngine, [new OtherTarget(other)]);
        Throws<InvalidDataException>(() => planner.Preview(backup, [BackupComponentIds.Kalendar], RestoreMode.Replace));
        var plan = planner.Preview(backup, [BackupComponentIds.Rozcestnik], RestoreMode.Replace);
        Assert.Equal(RestoreOutcome.Committed, ApplyWith(temp, (plan, planner), null).Outcome);
        using var restored = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(other, "value.json")));
        Assert.True(restored.RootElement.GetProperty("value").GetString() == "ze zálohy", "Other component not restored");
    }

    internal sealed record OtherPayload(string Value);

    private sealed class OtherTarget(string directory)
        : DocumentRestoreTarget(BackupComponentIds.Rozcestnik, "test.other", Path.Combine(directory, "value.json"))
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
        {
            var (revision, _) = ReadCurrent();
            byte[] candidate = Encoding.UTF8.GetBytes(input.Payload.GetRawText());
            return new(revision, candidate, [], []);
        }

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => JsonDocument.Parse(candidate.ToArray()).Dispose();
    }

    private static void NoDowngrade()
    {
        using var temp = new TempFolder();
        string target = Path.Combine(temp.Root, "target");
        var local = Note(1, "Místní");
        Save(target, CalendarDocument.Create([local], 2, schema: 2));
        byte[] old = BackupWith(temp, 1, new { nextSequence = 5, notes = new[] { V1Note() } });
        foreach (RestoreMode mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
        {
            Assert.Equal(RestoreOutcome.Committed, Outcome(temp, PreviewBoth(target, old, mode)));
            Assert.Equal(2, CalendarTransfer.Read(target).Schema);
        }
        // Payload 2 se schématem 1 také schéma 2 nesníží.
        string plainSource = Path.Combine(temp.Root, "plain");
        Save(plainSource, CalendarDocument.Create([Note(1, "Prostá")], 2));
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, PreviewBoth(target, Export(temp, plainSource), RestoreMode.Replace)));
        Assert.True(CalendarTransfer.Read(target).Schema == 2, "Replace downgraded the schema");
    }

    private static void RestoreMigrationCopy()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        Save(source, CalendarDocument.Create([Timed(1, "Porada", Slot, "Detail")], 2));
        Save(target, CalendarDocument.Create([Note(1, "Místní schéma 1")], 2));
        byte[] original = File.ReadAllBytes(CalendarTransfer.FilePath(target));
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, PreviewBoth(target, Export(temp, source), RestoreMode.Merge)));
        Assert.Equal(2, CalendarTransfer.Read(target).Schema);
        // Ochranu převodu při obnově dává ověřená kopie koordinátoru, která po potvrzení zůstává; žádná další kopie nevzniká.
        bool kept = Directory.GetFiles(Path.Combine(temp.Root, "Recovery"), "*", SearchOption.AllDirectories)
            .Any(file => File.ReadAllBytes(file).AsSpan().SequenceEqual(original));
        Assert.True(kept, "Recovery copy of the schema 1 original is missing");
        Assert.True(!Directory.Exists(Path.Combine(target, CalendarStore.MigrationDirectoryName)), "Restore created a redundant migration copy");
    }

    private static void MergeTimed()
    {
        using var temp = new TempFolder();
        string target = Path.Combine(temp.Root, "target");
        Guid id = Guid.NewGuid(), detailId = Guid.NewGuid(), same = Guid.NewGuid();
        var local = Timed(1, "Porada", Slot, id: id);
        var localDetail = Timed(2, "Lékař", null, "Kartička", id: detailId);
        var localSame = Timed(3, "Stejná", Slot, "Stejné", id: same);
        Save(target, CalendarDocument.Create([local, localDetail, localSame], 4));
        string source = Path.Combine(temp.Root, "source");
        Save(source, CalendarDocument.Create([local with { Time = new TimeSlot(600, 30) }, localDetail with { Detail = "Jiná kartička" },
            localSame with { Sequence = 7 }], 8));
        byte[] backup = Export(temp, source);
        var timeKey = new ConflictKey(CalendarTransfer.TargetId, id, RestoreConflictKind.Identity);
        var detailKey = new ConflictKey(CalendarTransfer.TargetId, detailId, RestoreConflictKind.Identity);
        var open = PreviewBoth(target, backup, RestoreMode.Merge).Plan;
        var conflicts = open.Preview.Single(p => p.TargetId == CalendarTransfer.TargetId).Conflicts.Select(c => c.Key).ToHashSet();
        Assert.True(!open.CanApply && conflicts.SetEquals([timeKey, detailKey]), "Time and detail differences must conflict, same content not");

        // Payload 1 proti místní časované poznámce: chybějící čas je rozdíl obsahu, ne tiché převzetí.
        byte[] old = BackupWith(temp, 1, new { nextSequence = 5, notes = new[] { new { id, sequence = 1, text = "Porada", from = "2026-12-02",
            to = "2026-12-02", kind = "jine" } } });
        Assert.True(!PreviewBoth(target, old, RestoreMode.Merge).Plan.CanApply, "Payload 1 against timed note must conflict");

        var keep = PreviewBoth(target, backup, RestoreMode.Merge, new RestoreResolution(timeKey, RestoreChoice.KeepLocal),
            new RestoreResolution(detailKey, RestoreChoice.UseIncoming));
        var detailChange = keep.Plan.Preview.Single(p => p.TargetId == CalendarTransfer.TargetId).Changes.Single(c => c.ItemId == detailId);
        Assert.True(detailChange.Kind == RestoreChangeKind.Changed && detailChange.BeforeName!.Contains("podrobnosti: Kartička") &&
            detailChange.AfterName!.Contains("podrobnosti: Jiná kartička"), "Detail change not described");
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, keep));
        CalendarDocument merged = CalendarTransfer.Read(target);
        Assert.True(merged.Find(id) == local && merged.Find(detailId) == localDetail with { Detail = "Jiná kartička" } &&
            merged.Find(same) == localSame, "Resolution lost time or details");

        Guid copy = Guid.NewGuid();
        var copied = PreviewBoth(target, backup, RestoreMode.Merge, new RestoreResolution(timeKey, RestoreChoice.CopyIncoming, Id: copy));
        string after = copied.Plan.Preview.Single(p => p.TargetId == CalendarTransfer.TargetId).Changes.Single(c => c.ItemId == copy).AfterName!;
        Assert.True(after.Contains("10:00–10:30"), "Copy description lacks time");
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, copied));
        Assert.True(CalendarTransfer.Read(target).Find(copy) is { Time: { StartMinute: 600, DurationMinutes: 30 } }, "Copy lost time");
    }

    private static void MergeRenumberTimed()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        Save(target, CalendarDocument.Create([Note(1, "Místní"), Note(5, "Místní 2")], 6));
        var incoming = Timed(2, "Dovezená", new TimeSlot(1439, 1), "Poslední minuta");
        Save(source, CalendarDocument.Create([incoming], 3));
        var preview = PreviewBoth(target, Export(temp, source), RestoreMode.Merge);
        string after = preview.Plan.Preview.Single(p => p.TargetId == CalendarTransfer.TargetId).Changes.Single(c => c.ItemId == incoming.Id).AfterName!;
        Assert.True(after.Contains("23:59–24:00") && after.EndsWith("pořadí 2 → 6", StringComparison.Ordinal), "Renumbering description wrong: " + after);
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, preview));
        Assert.Equal(incoming with { Sequence = 6 }, CalendarTransfer.Read(target).Find(incoming.Id));
    }

    // ---- preference -----------------------------------------------------------------------------

    private static void LayoutRestoreModes()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        Save(source, CalendarDocument.Create([Note(1, "A")], 2));
        SaveLayout(source, 60);
        byte[] backup = Export(temp, source);
        Save(target, CalendarDocument.Create([Note(1, "B")], 2));
        SaveLayout(target, 30);
        string layout = CalendarLayoutStore.PathOf(target);

        var merge = PreviewBoth(target, backup, RestoreMode.Merge, new RestoreResolution(
            new ConflictKey(CalendarTransfer.TargetId, CalendarTransfer.Read(source).Notes[0].Id, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Assert.True(LayoutPreview(merge.Plan).Changes.Single() is { Kind: RestoreChangeKind.Preserved } c && c.AfterName!.Contains("ponechává místní"),
            "Merge must keep local layout");
        byte[] before = File.ReadAllBytes(layout);
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, merge));
        Assert.SameBytes(before, layout);

        var replace = PreviewBoth(target, backup, RestoreMode.Replace);
        Assert.True(LayoutPreview(replace.Plan).Changes.Single() is { Kind: RestoreChangeKind.Changed } r && r.AfterName!.Contains("60 %"),
            "Replace must show the incoming layout");
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, replace));
        Assert.Equal(60, new CalendarLayoutStore(target).Load().Layout.WeekPercent);

        // Záloha bez preference (výchozí stav zdroje) místní nastavení nesmaže.
        string bare = Path.Combine(temp.Root, "bare");
        Save(bare, CalendarDocument.Create([Note(1, "C")], 2));
        before = File.ReadAllBytes(layout);
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, PreviewBoth(target, Export(temp, bare), RestoreMode.Replace)));
        Assert.SameBytes(before, layout);
        // Bez místního souboru a bez hodnoty v záloze soubor nevznikne.
        string fresh = Path.Combine(temp.Root, "fresh");
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, PreviewBoth(fresh, Export(temp, bare), RestoreMode.Replace)));
        Assert.True(!File.Exists(CalendarLayoutStore.PathOf(fresh)), "workspace.json created without a value");
        // Shodná hodnota se nepřepisuje.
        DateTime written = File.GetLastWriteTimeUtc(layout);
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, PreviewBoth(target, backup, RestoreMode.Replace)));
        Assert.Equal(written, File.GetLastWriteTimeUtc(layout));
    }

    private static void LayoutUnreadableLocal()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        var incoming = Timed(1, "Ze zálohy", Slot);
        Save(source, CalendarDocument.Create([incoming], 2));
        SaveLayout(source, 60);
        Save(target, CalendarDocument.Create([Note(1, "Místní")], 2));
        string layout = CalendarLayoutStore.PathOf(target);
        byte[] corrupt = Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"weekPercent\":");
        File.WriteAllBytes(layout, corrupt);
        DateTime written = File.GetLastWriteTimeUtc(layout);
        var preview = PreviewBoth(target, Export(temp, source), RestoreMode.Replace);
        Assert.True(LayoutPreview(preview.Plan).Changes.Single().AfterName!.Contains("nečitelný"), "Unreadable local file not explained");
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, preview));
        Assert.SameBytes(corrupt, layout);
        Assert.Equal(written, File.GetLastWriteTimeUtc(layout));
        Assert.True(CalendarTransfer.Read(target).Notes.Single() == incoming, "Notes were not restored");
    }

    private static void LayoutUnreadableExport()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        Save(source, CalendarDocument.Create([Note(1, "A")], 2));
        File.WriteAllBytes(CalendarLayoutStore.PathOf(source), "nečitelné"u8.ToArray());
        byte[] backup = Export(temp, source);
        Assert.Equal("unreadable", Payload(backup).GetProperty("layout").GetProperty("state").GetString());
        Assert.True(!Payload(backup).GetProperty("layout").TryGetProperty("weekPercent", out _), "Unreadable layout exported a value");
        Save(target, CalendarDocument.Create([Note(1, "B")], 2));
        SaveLayout(target, 50);
        var preview = PreviewBoth(target, backup, RestoreMode.Replace);
        Assert.True(LayoutPreview(preview.Plan).Changes.Single().AfterName!.Contains("při zálohování byly nečitelné"), "Preview hides the omission");
        Assert.Equal(RestoreOutcome.Committed, Outcome(temp, preview));
        Assert.Equal(50, new CalendarLayoutStore(target).Load().Layout.WeekPercent);
    }

    private static void LayoutRollback()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        Save(source, CalendarDocument.Create([Timed(1, "Ze zálohy", Slot)], 2));
        SaveLayout(source, 70);
        Save(target, CalendarDocument.Create([Note(1, "Místní")], 2));
        SaveLayout(target, 30);
        byte[] calendar = File.ReadAllBytes(CalendarTransfer.FilePath(target)), layout = File.ReadAllBytes(CalendarLayoutStore.PathOf(target));
        var preview = PreviewBoth(target, Export(temp, source), RestoreMode.Replace);
        // Kalendář (kalendar.calendar) se zapisuje před preferencemi (kalendar.workspace).
        RestoreResult result = ApplyWith(temp, preview, (point, step) =>
        {
            if (point == RestorePoint.BeforeApply && step == 1) File.SetAttributes(CalendarLayoutStore.PathOf(target), FileAttributes.ReadOnly);
        });
        File.SetAttributes(CalendarLayoutStore.PathOf(target), FileAttributes.Normal);
        Assert.True(result.Outcome is RestoreOutcome.RolledBack, "Expected rollback, got " + result.Outcome);
        Assert.SameBytes(calendar, CalendarTransfer.FilePath(target));
        Assert.SameBytes(layout, CalendarLayoutStore.PathOf(target));
    }

    private static void LayoutInterrupted()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source"), target = Path.Combine(temp.Root, "target");
        Save(source, CalendarDocument.Create([Timed(1, "Ze zálohy", Slot, "Detail")], 2));
        SaveLayout(source, 70);
        Save(target, CalendarDocument.Create([Note(1, "Místní")], 2));
        SaveLayout(target, 30);
        byte[] calendar = File.ReadAllBytes(CalendarTransfer.FilePath(target)), layout = File.ReadAllBytes(CalendarLayoutStore.PathOf(target));
        foreach (var (point, step) in new[] { (RestorePoint.AfterApply, 0), (RestorePoint.AfterApply, 1), (RestorePoint.AfterApplied, 1) })
        {
            var preview = PreviewBoth(target, Export(temp, source), RestoreMode.Replace);
            RestoreResult result = ApplyWith(temp, preview, (p, s) => { if (p == point && s == step) throw new IOException("Simulované přerušení."); });
            Assert.True(result.Outcome is RestoreOutcome.RolledBack, $"{point}/{step}: {result.Outcome}");
            Assert.SameBytes(calendar, CalendarTransfer.FilePath(target));
            Assert.SameBytes(layout, CalendarLayoutStore.PathOf(target));
        }
        using var cancel = new CancellationTokenSource();
        var cancelled = PreviewBoth(target, Export(temp, source), RestoreMode.Replace);
        RestoreResult stopped = ApplyWith(temp, cancelled, (p, s) => { if (p == RestorePoint.AfterApplied && s == 0) cancel.Cancel(); }, cancel.Token);
        Assert.True(stopped.Outcome is RestoreOutcome.RolledBack, "Cancellation: " + stopped.Outcome);
        Assert.SameBytes(calendar, CalendarTransfer.FilePath(target));
        Assert.SameBytes(layout, CalendarLayoutStore.PathOf(target));
        // Po návratu lze zapisovat: store poznámek i preferencí nejsou zablokované.
        Assert.True(new CalendarLayoutStore(target) is var store && store.Load().CanSave && store.Save(new CalendarLayout(33), out _), "Layout blocked after rollback");
    }
}

