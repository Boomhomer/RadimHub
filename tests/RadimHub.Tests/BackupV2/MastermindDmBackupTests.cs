using RadimHub.Backup;
using RadimHub.Mastermind;
using RadimHub.Restore;

internal static partial class BackupLab
{
    /// <summary>Záloha a obnova do druhého profilu: skupiny, štítky, archiv, koš a odkaz mimo zálohu.</summary>
    internal static void MastermindDmRoundTrip(string root)
    {
        Directory.CreateDirectory(root);
        var (source, store) = Profile(root, "src-dm");
        var (destination, target) = Profile(root, "dst-dm");
        string external = Path.Combine(root, "Externi.mmind");
        MapFile.Write(external, Map.New(), null);
        store.EnsureStore();
        foreach (string name in new[] { "Aktivni", "Archivni", "Smazana" })
            MapFile.Write(Path.Combine(store.Folder, name + ".mmind"), MapTemplates.Plan(), null, staging: store.Parent);
        var library = store.ReadLibrary().Remember("Aktivni.mmind").Remember("Archivni.mmind").Remember("Smazana.mmind").Remember(external)
            .AddGroup("Práce", null, out string work).AddGroup("Roadmapy", work, out string roadmaps);
        string active = library.At("Aktivni.mmind")!.Id, archived = library.At("Archivni.mmind")!.Id, trashed = library.At("Smazana.mmind")!.Id;
        library = library.Assign(active, roadmaps).Assign(trashed, work).Archive(archived).Trash(trashed)
            .Edit(active, m => m with { Title = "Žlutá roadmapa", Tags = ["2027", "plán"], Favorite = true })
            with { Palettes = [new BranchPalette("Moje paleta", [0x123456, 0x654321])] };
        store.WriteLibrary(library);
        var hashes = Hashes(store);

        BackupAndRestore(source, destination);

        var restored = target.ReadLibrary();
        Require(restored.Maps.Select(m => (m.Id, m.Path, m.State, m.GroupId, m.Title, m.Favorite)).SequenceEqual(
            library.Maps.Select(m => (m.Id, m.Path, m.State, m.GroupId, m.Title, m.Favorite))), "Obnovené položky knihovny nesouhlasí");
        Require(restored.Groups.SequenceEqual(library.Groups) && restored.GroupPath(roadmaps) == "Práce › Roadmapy", "Obnovené skupiny nesouhlasí");
        Require(restored.ById(active)!.Tags.SequenceEqual(["2027", "plán"]) && restored.Palettes.Length == 1, "Chybí štítky nebo paleta");
        Require(restored.Find("").Select(m => m.Id).Order().SequenceEqual(new[] { active, restored.At(external)!.Id }.Order()),
            "Archiv nebo koš se objevil mezi aktivními mapami");
        Require(Hashes(target).SequenceEqual(hashes), "Obnova změnila obsah map");
    }

    /// <summary>Záloha s katalogem z verze 0.6.2 zůstává obnovitelná a po obnově se převede beze ztrát.</summary>
    internal static void MastermindLegacyCatalogueRoundTrip(string root)
    {
        Directory.CreateDirectory(root);
        var (source, store) = Profile(root, "src-062");
        var (destination, target) = Profile(root, "dst-062");
        store.EnsureStore();
        MapFile.Write(Path.Combine(store.Folder, "Stara.mmind"), MapTemplates.Plan(), null, staging: store.Parent);
        File.WriteAllText(Path.Combine(store.Folder, ManagedMaps.Catalogue), MastermindDocumentTests.LegacyCatalogue("Stara.mmind"));
        BackupAndRestore(source, destination);
        var restored = target.ReadLibrary();
        Require(restored.Maps is [{ Path: "Stara.mmind", Group: "Výlety", Favorite: true, State: EntryState.Active }]
            && restored.Groups.Length == 1, "Katalog 0.6.2 se po obnově nepřevedl");
    }

    private static (LiveRoot, ManagedMaps) Profile(string root, string name)
    {
        var live = new LiveRoot(Path.Combine(root, name));
        return (live, new(live.Paths.ModuleDirectory(MastermindModule.Id)));
    }

    private static string[] Hashes(ManagedMaps store) => Directory.GetFiles(store.Folder, "*.mmind").Order(StringComparer.Ordinal)
        .Select(p => Path.GetFileName(p) + MapFile.Revision(p)).ToArray();

    private static void BackupAndRestore(LiveRoot source, LiveRoot destination)
    {
        string[] selection = [MastermindModule.Id];
        string archive;
        using (var shell = new HeadlessV2(source))
        {
            var review = shell.V2.InspectSelection(selection);
            archive = review.File;
            var published = Pumped(() => shell.V2.Publish(review, true, null));
            Require(published.State == V2PublicationState.Verified, $"Záloha musí být Verified: {published}");
        }
        using var targetShell = new HeadlessV2(destination);
        var v2 = targetShell.V2;
        var imported = Pumped(() => v2.ImportAsync(archive, CancellationToken.None));
        Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: not null }, "Import zálohy");
        string stored = Path.Combine(v2.Archives, imported.Receipt!.FileName!);
        _ = Pumped(() => v2.Verify(stored, CancellationToken.None));
        var plan = Pumped(() => v2.Preview(stored, selection, RestoreMode.Replace, false, []));
        try
        {
            Require(Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None)).Transaction.Outcome == RestoreOutcome.Committed,
                "Obnova musí být Committed");
        }
        finally { Pumped(async () => { await plan.DisposeAsync(); return true; }); }
    }
}
