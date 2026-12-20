using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>
/// AR07A-RV-04: the recovery of a rename of images uses its journal only when the whole of it is valid, leaves a damaged one
/// byte for byte as it is, and never says that it is done while the journal is still there.
/// </summary>
internal static partial class Program
{
    private static (string, Action)[] JournalTests =>
    [
        ("AR07A-RV-04 a damaged journal is refused before any change and stays byte for byte", DamagedJournalRefused),
        ("AR07A-RV-04 a damaged journal blocks a backup and a restore until it is set aside", DamagedJournalSetAside),
        ("AR07A-RV-04 a journal that cannot be removed is no success and the recovery can be repeated", JournalNotRemoved),
        ("AR07A-RV-04 every journal that the application writes can be read, at any step", WrittenJournalsValid),
        ("AR07A-RV-04 the journals of older versions are treated as before", HistoricalJournals)
    ];

    private static JsonObject Journal(Photos photos) => StrictJson.Parse(File.ReadAllBytes(photos.JournalPath)).AsObject();
    private static JsonObject First(JsonObject journal) => journal["entries"]![0]!.AsObject();
    private static JsonObject CaseOnly(JsonObject journal) => journal["entries"]![2]!.AsObject();

    /// <summary>What can be wrong with a journal, and a part of the reason that the user is told.</summary>
    private static (string What, string Reason, Action<JsonObject> Break)[] Damages =>
    [
        ("no entries", "Chybí seznam položek", j => j.Remove("entries")),
        ("entries: null", "není seznam", j => j["entries"] = null),
        ("entries: object", "není seznam", j => j["entries"] = new JsonObject()),
        ("entries: text", "není seznam", j => j["entries"] = "[]"),
        ("entries: number", "není seznam", j => j["entries"] = 3),
        ("entries: empty", "je prázdný", j => j["entries"] = new JsonArray()),
        ("a null among entries", "Položka 4 není platná", j => j["entries"]!.AsArray().Add(null)),
        ("a number among entries", "Položka 2 není platná", j => j["entries"]!.AsArray().Insert(1, 7)),
        ("a list among entries", "Položka 1 není platná", j => j["entries"]!.AsArray().Insert(0, new JsonArray())),
        ("an empty entry", "Položka 4", j => j["entries"]!.AsArray().Add(new JsonObject())),
        ("the same entry twice", "opakuje", j => j["entries"]!.AsArray().Add(First(j).DeepClone())),
        ("both lists", "neznámý údaj", j => j["renamed"] = new JsonArray()),
        ("the list of version 1", "neznámý údaj", j => { var list = j["entries"]!.DeepClone(); j.Remove("entries"); j["renamed"] = list; }),
        ("an unknown value", "neznámý údaj", j => First(j)["tempRelativePth"] = "x"),
        ("no version", "Chybí číslo verze", j => j.Remove("version")),
        ("version as a text", "Chybí číslo verze", j => j["version"] = "2"),
        ("version 0", "nepodporovanou verzi 0", j => j["version"] = 0),
        ("version 3", "nepodporovanou verzi 3", j => j["version"] = 3),
        ("version 1 with entries", "neznámý údaj", j => j["version"] = 1),
        ("time as a number", "čas", j => j["updatedAt"] = 1),
        ("no catalogue", "název katalogu", j => j.Remove("catalogName")),
        ("catalogue as a number", "název katalogu", j => j["catalogName"] = 1),
        ("another catalogue", "patří jinému katalogu", j => j["catalogName"] = "Jiný"),
        ("no media folder", "složka médií", j => j.Remove("mediaFolder")),
        ("another media folder", "neodpovídá složce", j => j["mediaFolder"] = At("jinde")),
        ("a media folder that is no path", "ověřitelnou cestu", j => j["mediaFolder"] = "C:\\a\0b"),
        ("no state", "state", j => First(j).Remove("state")),
        ("an unknown state", "neznámý stav", j => First(j)["state"] = "done"),
        ("a state of another kind of move", "stav, který neodpovídá", j => First(j)["state"] = "movedToTemp"),
        ("state as a number", "state", j => First(j)["state"] = 1),
        ("no record", "recordId", j => First(j).Remove("recordId")),
        ("no side", "role", j => First(j).Remove("role")),
        ("an unknown side", "stranu obrázku", j => First(j)["role"] = "components/x/pages/0"),
        ("a page without its identity", "označení součásti", j => First(j)["role"] = "components/0/pages/0"),
        ("no old path", "oldRelativePath", j => First(j).Remove("oldRelativePath")),
        ("an old path outside", "neplatnou cestu", j => First(j)["oldRelativePath"] = "../stará 1.jpg"),
        ("an absolute new path", "neplatnou cestu", j => First(j)["newRelativePath"] = "C:/x/P000001_front.jpg"),
        ("a new path in another folder", "k sobě nepatří", j => First(j)["newRelativePath"] = "x/P000001_front.jpg"),
        ("another new name", "k sobě nepatří", j => First(j)["newFileName"] = "P000009_front.jpg"),
        ("no temporary name", "stav, který neodpovídá", j => CaseOnly(j).Remove("tempRelativePath")),
        ("a temporary name of another file", "dočasný název", j => CaseOnly(j)["tempRelativePath"] = "stará 1.jpg"),
        ("a wrong kind of move", "neodpovídá svým názvům", j => First(j)["isCaseOnly"] = true),
        ("no SHA-256", "u položky 1 platný otisk SHA-256", j => First(j).Remove("sourceSha256")),
        ("SHA-256: null", "SHA-256", j => First(j)["sourceSha256"] = null),
        ("SHA-256 as a number", "SHA-256", j => First(j)["sourceSha256"] = 5),
        ("a short SHA-256", "SHA-256", j => First(j)["sourceSha256"] = new string('a', 63)),
        ("SHA-256 of other letters", "u položky 3 platný otisk SHA-256", j => CaseOnly(j)["sourceSha256"] = new string('g', 64))
    ];

    private static void DamagedJournalRefused()
    {
        // Two files have their new names, the third one a temporary one, and the catalogue still has the old names: whoever
        // trusted a part of this journal, or lost it, would leave the catalogue without its files.
        var photos = new Photos();
        Crash(photos, "beforeCaseSecondMove");
        photos.Reopen();
        byte[] good = File.ReadAllBytes(photos.JournalPath);
        void Refuses(string what, string reason, byte[] bytes)
        {
            File.WriteAllBytes(photos.JournalPath, bytes);
            string module = Snapshot(Module), media = Snapshot(photos.Media);
            var result = ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media);
            Check(result is { HadJournal: true, Resolved: false, OnlyJournalLeft: false, ReconciledCount: 0 } && result.Message.Contains(reason, StringComparison.Ordinal), $"{what}: {result}");
            var resolved = PendingRenames.Resolve(photos.Store, PendingRenames.Find(photos.Store).Single());
            Check(resolved is { OnlyJournalLeft: false } && resolved.Obstacle == result.Message, $"{what}: {resolved}");
            // Names, times and SHA-256 of everything: the journal, the catalogue, the originals.
            Equal(module, Snapshot(Module), what + ": the profile"); Equal(media, Snapshot(photos.Media), what + ": the originals");
            RestoreRefused("„Fotky“");
            Equal(0, photos.Inside, what + ": the gate");
        }
        foreach (var (what, reason, damage) in Damages)
        {
            var journal = StrictJson.Parse(good).AsObject();
            damage(journal);
            Refuses(what, reason, StrictJson.Write(journal));
        }
        Refuses("an empty file", "poškozený", []);
        Refuses("half of the file", "poškozený", good[..(good.Length / 2)]);
        Refuses("zeros after a power failure", "poškozený", new byte[good.Length]);
        Refuses("a list", "poškozený", "[]"u8.ToArray());
        Refuses("null", "poškozený", "null"u8.ToArray());
        Refuses("a repeated name", "poškozený", Utf8("""{"version":2,"version":2}"""));
        using (new FileStream(photos.JournalPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var locked = ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media);
            Check(locked is { Resolved: false, ReconciledCount: 0 } && locked.Message.Contains("nelze přečíst", StringComparison.Ordinal) && !locked.Message.Contains("poškozený", StringComparison.Ordinal), locked.Message);
        }
        // Nothing was lost by all of that: with its own journal the rename ends as it should.
        File.WriteAllBytes(photos.JournalPath, good);
        Check(ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media) is { Resolved: true, ReconciledCount: 3 }, "the good journal");
        photos.Consistent("after the recovery", renamed: true);

        // A folder in the place of the journal is no journal, but it is no success either.
        Directory.CreateDirectory(photos.JournalPath);
        Check(!ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media).Resolved && Directory.Exists(photos.JournalPath), "a folder instead of the journal");
        RestoreRefused("„Fotky“");
    }

    private static void DamagedJournalSetAside()
    {
        var photos = new Photos();
        Crash(photos, "beforeCaseSecondMove");
        var journal = Journal(photos);
        journal.Remove("entries");
        byte[] damaged = StrictJson.Write(journal);
        File.WriteAllBytes(photos.JournalPath, damaged);
        NoBackup("nedokončené přejmenování"); RestoreRefused("„Fotky“");
        var seen = PendingRenames.Find(photos.Store).Single();
        Check(PendingRenames.Resolve(photos.Store, seen).Obstacle != null, "resolved");
        NoBackup("nedokončené přejmenování"); RestoreRefused("„Fotky“");
        // Only what was confirmed goes aside.
        File.WriteAllBytes(photos.JournalPath, [.. damaged, (byte)'\n']);
        Refused("journalChanged", () => PendingRenames.SetAside(photos.Store, seen));
        File.WriteAllBytes(photos.JournalPath, damaged);
        string catalogs = Snapshot(Managed("catalogs")), media = Snapshot(photos.Media);
        string kept = PendingRenames.SetAside(photos.Store, seen);
        Check(Path.GetDirectoryName(kept) == PendingRenames.AsideFolder(photos.Store) && StrictJson.Sha256(File.ReadAllBytes(kept)) == StrictJson.Sha256(damaged), "the kept journal");
        Equal(catalogs, Snapshot(Managed("catalogs")), "the catalogue"); Equal(media, Snapshot(photos.Media), "the originals");
        Check(!photos.Journal && PendingRenames.Find(photos.Store).Count == 0, "still pending");
        PendingRenames.RequireNone(new CatalogSet(Module));
        CatalogSnapshot.OfStore(Module);
    }

    private static void JournalNotRemoved()
    {
        // Whoever reads the journal without sharing its deletion, such as another program, stops the removal every time.
        static FileStream Reader(Photos photos) => new(photos.JournalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        void Left(Photos photos, int reconciled, string when)
        {
            byte[] journal = File.ReadAllBytes(photos.JournalPath);
            string media = string.Join('|', photos.Originals.Order());
            var result = ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media);
            Check(result is { HadJournal: true, Resolved: false, OnlyJournalLeft: true, ConflictCount: 0 } && result.ReconciledCount == reconciled && result.Message.Contains("nepodařilo smazat", StringComparison.Ordinal), $"{when}: {result}");
            photos.Reopen();
            Check(photos.Journal && File.ReadAllBytes(photos.JournalPath).AsSpan().SequenceEqual(journal), when + ": the journal");
            // The catalogue and the files agree and are not taken back.
            Equal("P000001_front.jpg|P000002_front.jpg|P000003_front.jpg", photos.Files, when + ": the files");
            Equal(photos.Files, string.Join('|', MediaSlot.Declared(photos.Open.Catalog).Select(s => s.Path).Order(StringComparer.Ordinal)), when + ": the links");
            Equal(media, string.Join('|', Directory.GetFiles(photos.Media).Select(p => StrictJson.Sha256(File.ReadAllBytes(p))).Order()), when + ": the originals");
            RestoreRefused($"„{photos.Name}“"); NoBackup("nedokončené přejmenování");
            Equal(0, photos.Inside, when + ": the gate");
        }

        var first = new Photos("Držený", At("media 1"));
        Crash(first, "beforeCaseSecondMove");
        first.Reopen();
        using (Reader(first))
        {
            Left(first, 3, "held");
            string catalogs = Snapshot(Managed("catalogs")), media = Snapshot(first.Media);
            Left(first, 0, "held again");
            var pending = PendingRenames.Find(first.Store).Single();
            Check(PendingRenames.Resolve(first.Store, pending) is { OnlyJournalLeft: true, Obstacle: not null }, "the way of the user");
            Refused("recoverFirst", () => PendingRenames.SetAside(first.Store, pending));
            Equal(catalogs, Snapshot(Managed("catalogs")), "a repetition changed the catalogue"); Equal(media, Snapshot(first.Media), "a repetition changed the files");
        }
        Check(PendingRenames.Resolve(first.Store, PendingRenames.Find(first.Store).Single()) is { Obstacle: null, OnlyJournalLeft: false }, "after the release");
        first.Consistent("after the release", renamed: true);

        var second = new Photos("Jen pro čtení", At("media 2"));
        Crash(second, "afterCommitBeforeJournalDelete");
        second.Reopen();
        File.SetAttributes(second.JournalPath, FileAttributes.ReadOnly);
        Left(second, 0, "read-only");
        File.SetAttributes(second.JournalPath, FileAttributes.Normal);
        Check(ImageRenameEngine.RecoverPendingJournal(second.Store, second.Open, second.Media).Resolved, "no longer read-only");
        second.Consistent("no longer read-only", renamed: true);

        // The rename itself says it too.
        var third = new Photos("Bez pádu", At("media 3"));
        FileStream? reader = null;
        var renamed = third.Rename((step, _) => { if (step == "afterCommitBeforeJournalDelete") reader = Reader(third); });
        using (reader!)
        {
            Check(renamed is { CatalogCommitted: true, RolledBack: false, RecoveryPending: true, RenamedCount: 3 } && renamed.SummaryMessage.Contains("nepodařilo smazat", StringComparison.Ordinal), renamed.SummaryMessage);
            third.Reopen();
            Left(third, 0, "after a rename");
        }
        Check(ImageRenameEngine.RecoverPendingJournal(third.Store, third.Open, third.Media).Resolved, "after a rename and the release");
        third.Consistent("after a rename and the release", renamed: true);
    }

    private static void WrittenJournalsValid()
    {
        var states = new HashSet<string>(StringComparer.Ordinal);
        int read = 0;
        void Read(string path, string when)
        {
            if (!File.Exists(path)) return;
            var journal = RenameJournal.Read(File.ReadAllBytes(path));
            Check(journal.Version == RenameJournal.Current && journal.Entries.Count > 0, when);
            states.UnionWith(journal.Entries.Select(e => e.State));
            read++;
        }
        foreach (string way in (string[])["whole", "cancelled", "cancelled rollback", "rollback", "taken target", "interrupted rollback"])
        {
            var photos = new Photos(way, At("media " + way));
            using var cancel = new CancellationTokenSource();
            try
            {
                photos.Rename((step, i) =>
                {
                    Read(photos.JournalPath, way + " " + step);
                    if (way.StartsWith("cancelled", StringComparison.Ordinal) && step == "afterRename") cancel.Cancel();
                    if (way == "taken target" && step == "afterPlanJournal") File.WriteAllText(Path.Combine(photos.Media, "P000002_front.jpg"), "someone else");
                    if (way == "interrupted rollback" && step == "beforeRollbackMove" && i == 0) throw new IOException("simulated");
                }, cancel.Token, way.Contains("rollback", StringComparison.Ordinal) ? () => throw new IOException("simulated") : null);
            }
            catch (SimulatedCrashException) { }
            Read(photos.JournalPath, way + " end");
        }
        Equal("failed|movedToTemp|movingToTarget|movingToTemp|planned|renamed|rolledBack|rollingBack|skipped", string.Join('|', states.Order(StringComparer.Ordinal)), $"the states in {read} journals");

        // A page of a component has its own identity in the journal, and files may lie in a folder.
        string media = At("strany"), page = Path.Combine(media, "album", "vnitřek.JPG");
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.WriteAllText(page, "synthetic page");
        string sha = StrictJson.Sha256(File.ReadAllBytes(page));
        const string json = """{"version":"1.7.0","postcards":[{"id":"P000001","title":"A","components":[{"id":"c1","componentType":"letter","pages":[{"id":"s1","relativePath":"album/vnitřek.JPG","fileName":"vnitřek.JPG"}]}]}]}""";
        var plan = Plan(json);
        var store = Store();
        var open = store.Import(Save("strany.json", Utf8(json)), plan, plan.Id, "Strany");
        try { ImageRenameEngine.ExecuteCore(store, open, media, ImageRenamePlan.Build(open.Catalog, media), null, default, null, new((step, _) => { if (step == "beforeCommit") throw new SimulatedCrashException(); })); }
        catch (SimulatedCrashException) { }
        var entry = RenameJournal.Read(File.ReadAllBytes(open.Place.Beside(ImageRenameEngine.JournalFileName))).Entries.Single();
        Check(entry is { Role: "components/0/pages/0", ComponentId: "c1", PageId: "s1", State: "renamed" } && entry.Sha256 == sha, entry.ToString());
        var done = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Equal("album/P000001_c1_s1.jpg", MediaSlot.Declared(done.Catalog.Catalog).Single().Path, done.Message);
        Check(done.Resolved && StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "album", "P000001_c1_s1.jpg"))) == sha, "the page");
    }

    private static void HistoricalJournals()
    {
        static string Quoted(string text) => JsonValue.Create(text).ToJsonString();
        static string Sha(Photos photos, string file) => StrictJson.Sha256(File.ReadAllBytes(Path.Combine(photos.Media, file)));

        // Version 2 exactly as the first AR-06A with a journal before the moves (429b007) wrote it.
        var two = new Photos("Verze 2", At("media 2"));
        string text = $$"""
            {
              "version": 2,
              "updatedAt": "2026-12-19T18:20:21.1234567+00:00",
              "catalogName": "Verze 2",
              "mediaFolder": {{Quoted(two.Media)}},
              "entries": [
                { "recordId": "P000001", "role": "front", "oldRelativePath": "stará 1.jpg", "newRelativePath": "P000001_front.jpg", "newFileName": "P000001_front.jpg", "sourceSha256": "{{Sha(two, "stará 1.jpg")}}", "isCaseOnly": false, "state": "renamed" },
                { "recordId": "P000002", "role": "front", "oldRelativePath": "stará 2.jpg", "newRelativePath": "P000002_front.jpg", "newFileName": "P000002_front.jpg", "sourceSha256": "{{Sha(two, "stará 2.jpg").ToUpperInvariant()}}", "isCaseOnly": false, "state": "movingToTarget" },
                { "recordId": "P000003", "role": "front", "oldRelativePath": "P000003_front.JPG", "newRelativePath": "P000003_front.jpg", "newFileName": "P000003_front.jpg", "sourceSha256": "{{Sha(two, "P000003_front.JPG")}}", "isCaseOnly": true, "state": "movedToTemp", "tempRelativePath": ".ar06a-case-0123456789abcdef0123456789abcdef.tmp" }
              ]
            }
            """;
        File.Move(Path.Combine(two.Media, "stará 1.jpg"), Path.Combine(two.Media, "P000001_front.jpg"));
        File.Move(Path.Combine(two.Media, "stará 2.jpg"), Path.Combine(two.Media, "P000002_front.jpg"));
        File.Move(Path.Combine(two.Media, "P000003_front.JPG"), Path.Combine(two.Media, ".ar06a-case-0123456789abcdef0123456789abcdef.tmp"));
        File.WriteAllText(two.JournalPath, text);
        Check(ImageRenameEngine.RecoverPendingJournal(two.Store, two.Open, two.Media) is { Resolved: true, ReconciledCount: 3 }, "version 2");
        two.Consistent("version 2", renamed: true);

        // Version 1 wrote an empty list before its first move. It names no file, so there is nothing to verify.
        var one = new Photos("Verze 1", At("media 1"));
        string One(string list) => $$"""{ "version": 1, "updatedAt": "2026-12-19T10:11:12.1234567+00:00", "mediaFolder": {{Quoted(one.Media)}}, "renamed": [{{list}}] }""";
        File.WriteAllText(one.JournalPath, One(""));
        string catalogs = Snapshot(Managed("catalogs")), media = Snapshot(one.Media);
        var empty = ImageRenameEngine.RecoverPendingJournal(one.Store, one.Open, one.Media);
        Check(empty is { Resolved: true, ReconciledCount: 0 } && empty.Message.Contains("starší verze", StringComparison.Ordinal), empty.Message);
        Equal(catalogs, Snapshot(Managed("catalogs")), "version 1, the catalogue"); Equal(media, Snapshot(one.Media), "version 1, the originals");
        one.Consistent("version 1", renamed: false);

        // A list with files has no SHA-256. It was never recovered automatically; now it also stays as it was written.
        File.Move(Path.Combine(one.Media, "stará 1.jpg"), Path.Combine(one.Media, "P000001_front.jpg"));
        File.WriteAllText(one.JournalPath, One("""{ "recordId": "P000001", "role": "front", "oldRelativePath": "stará 1.jpg", "newRelativePath": "P000001_front.jpg", "newFileName": "P000001_front.jpg" }"""));
        string module = Snapshot(Module);
        media = Snapshot(one.Media);
        var named = ImageRenameEngine.RecoverPendingJournal(one.Store, one.Open, one.Media);
        Check(named is { Resolved: false, ReconciledCount: 0, ConflictCount: 1 } && named.Message.Contains("SHA-256", StringComparison.Ordinal), named.Message);
        Equal(module, Snapshot(Module), "version 1 with files, the profile"); Equal(media, Snapshot(one.Media), "version 1 with files, the originals");
        Check(PendingRenames.Find(one.Store).Single().Files == 1, "the number of files");

        foreach (string list in (string[])["null", "1"])
        {
            File.WriteAllText(one.JournalPath, One(list));
            Check(!ImageRenameEngine.RecoverPendingJournal(one.Store, one.Open, one.Media).Resolved && one.Journal, "version 1 with " + list);
        }
        File.WriteAllText(one.JournalPath, One("").Replace("\"renamed\": []", "\"renamed\": null", StringComparison.Ordinal));
        Check(!ImageRenameEngine.RecoverPendingJournal(one.Store, one.Open, one.Media).Resolved && one.Journal, "version 1 without its list");
    }
}
