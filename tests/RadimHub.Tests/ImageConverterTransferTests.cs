using System.Reflection;
using System.Text;
using RadimHub.Backup;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;
using static ImageWorkspaceTests;

/// <summary>SPB-07C.3.2: Image Converter backup payload, restore targets, merge rules, path remapping and the module freeze.</summary>
internal static class ImageConverterTransferTests
{
    private const string Legacy = """{"Conversion":{"Quality":77},"OutputMode":1,"SubfolderName":"Hotovo","CollisionPolicy":1,"CollisionPolicyConfigured":true}""";
    private static readonly Guid A = new("c3c3c3c3-0000-4000-8000-00000000000a");
    private static readonly Guid B = new("c3c3c3c3-0000-4000-8000-00000000000b");
    private static readonly Guid C = new("c3c3c3c3-0000-4000-8000-00000000000c");
    private static readonly Guid D = new("c3c3c3c3-0000-4000-8000-00000000000d");
    private static readonly Guid E = new("c3c3c3c3-0000-4000-8000-00000000000e");

    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07C.3 transfer: round trip of workspace, profiles and selection without batch parameters or migration copies", RoundTrip);
        run("SPB-07C.3 transfer: read-only capture of a legacy, new and damaged installation", Capture);
        run("SPB-07C.3 transfer: replace adopts the backup, keeps local batch parameters and refuses unreadable local data", Replace);
        run("SPB-07C.3 transfer: merge with identity, name, selection, draft and layout conflicts", Merge);
        run("SPB-07C.3 transfer: a restored draft keeps its profile only when that profile is surely the same", Association);
        run("SPB-07C.3 transfer: output folders are remapped in the draft and in every profile", Remap);
        run("SPB-07C.3 freeze: open dialog or unsavable draft refuse, the draft is saved and kept, writes are refused", Freeze);
        run("SPB-07C.3 freeze: rollback leaves the module writable, a committed restore blocks stale writes", StaleWrites);
    }

    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private static ConverterProfile Profile(int quality, string? directory = null) => ConverterRules.Factory with
    {
        Conversion = ConverterRules.Factory.Conversion with { Quality = quality },
        Output = directory is null ? ConverterRules.Factory.Output
            : ConverterRules.Factory.Output with { Mode = BatchOutputMode.CommonDirectory, Directory = directory }
    };

    private static ConverterState State(int quality, Guid? profile, string? directory = null) =>
        ConverterState.Factory with { Draft = Profile(quality, directory), ProfileId = profile };

    private static ProfileContent<ConverterProfile> Item(Guid id, string name, int quality, string? directory = null) =>
        new(id, name, Profile(quality, directory));

    private static void Seed(string directory, ConverterState? state, Guid? defaultId, Guid? lastId, params ProfileContent<ConverterProfile>[] profiles)
    {
        Directory.CreateDirectory(directory);
        if (state is not null) File.WriteAllBytes(ImageConverterTransfer.WorkspacePath(directory), ConverterSettingsStore.Encode(state));
        string library = ImageConverterTransfer.ProfilesPath(directory);
        Directory.CreateDirectory(Path.GetDirectoryName(library)!);
        File.WriteAllBytes(library, ProfileStore<ConverterProfile>.EncodeLibrary(ConverterRules.Family, new(profiles, defaultId, lastId)));
    }

    private static ConverterState Workspace(string directory) =>
        ConverterSettingsStore.Decode(File.ReadAllBytes(ImageConverterTransfer.WorkspacePath(directory)));

    private static ProfileLibraryContent<ConverterProfile> Library(string directory) =>
        ProfileStore<ConverterProfile>.DecodeLibrary(ConverterRules.Family, File.ReadAllBytes(ImageConverterTransfer.ProfilesPath(directory)));

    private static Dictionary<string, byte[]> Snapshot(string directory) => !Directory.Exists(directory) ? [] :
        Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);

    private static bool Same(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var bytes) && bytes.AsSpan().SequenceEqual(pair.Value));

    private static RestoreResolution Choose(string target, Guid item, RestoreConflictKind kind, RestoreChoice choice, string? name = null, Guid? id = null) =>
        new(new(target, item, kind), choice, name, id);

    private sealed class Fixture : IDisposable
    {
        private readonly bool _ownsRoot;
        internal string Root { get; }
        internal string Source => Path.Combine(Root, "source");
        internal string Target { get; }
        internal RestoreGate Gate { get; }
        internal RestorePlanner Planner { get; }

        internal Fixture(string? target = null, string? root = null)
        {
            _ownsRoot = root is null;
            Root = root ?? Path.Combine(Path.GetTempPath(), "RadimHub-SPB07C3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            Target = target ?? Path.Combine(Root, "target");
            Gate = new(Path.Combine(Root, "recovery"));
            Planner = new(new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(Target)])), ImageConverterTransfer.Restore(Target));
        }

        internal byte[] Export(string directory)
        {
            string path = Path.Combine(Root, $"backup-{Guid.NewGuid():N}.json");
            new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(directory)])).ExportManualAsync(path).GetAwaiter().GetResult();
            return File.ReadAllBytes(path);
        }

        internal RestorePlan Preview(byte[] backup, RestoreMode mode, IEnumerable<RestoreResolution>? resolutions = null,
            IEnumerable<PathRule>? paths = null) => Planner.Preview(backup, [BackupComponentIds.ImageConverter], mode, resolutions, paths);

        internal RestoreResult Apply(RestorePlan plan) => new RestoreCoordinator(Gate, Planner).Apply(plan, plan.ConfirmationHash);

        public void Dispose()
        {
            if (!_ownsRoot) return;
            Check(Path.GetFileName(Root).StartsWith("RadimHub-SPB07C3-", StringComparison.Ordinal));
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }
    }

    private static RestoreConflict[] Conflicts(RestorePlan plan) => plan.Preview.SelectMany(preview => preview.Conflicts).ToArray();

    // ----- transfer -----

    private static void RoundTrip()
    {
        using var fixture = new Fixture();
        Directory.CreateDirectory(fixture.Source);
        File.WriteAllText(Path.Combine(fixture.Source, ConverterSettingsStore.LegacyFileName), Legacy);
        var store = new ConverterSettingsStore(fixture.Source);
        var load = store.Load();
        Check(load.Kind == ConverterLoadKind.Migrated, "Source did not migrate: " + load.Message);
        Check(store.Save(load.State with { Layout = new(false, 320, 240), Batch = new(3, 64, 1000, false) }, out _), "Source save failed");
        var print = store.Profiles!.Create("Tisk", Profile(60, @"D:\Tisk"));
        store.Profiles.SetLastActive(print.Id);

        byte[] backup = fixture.Export(fixture.Source);
        string text = Encoding.UTF8.GetString(backup);
        Check(!text.Contains("workers", StringComparison.OrdinalIgnoreCase) && !text.Contains("queueCapacity", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("pre-migration", StringComparison.OrdinalIgnoreCase) && !text.Contains("CollisionPolicyConfigured", StringComparison.Ordinal),
            "Backup carries local batch parameters or migration data");

        var plan = fixture.Preview(backup, RestoreMode.Replace);
        Check(plan.CanApply && !Directory.Exists(fixture.Target), "Preview must not create the target");
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed, "Replace did not commit");
        Check(File.ReadAllBytes(ImageConverterTransfer.ProfilesPath(fixture.Source)).AsSpan()
            .SequenceEqual(File.ReadAllBytes(ImageConverterTransfer.ProfilesPath(fixture.Target))), "Library bytes differ after round trip");
        var source = Workspace(fixture.Source);
        var target = Workspace(fixture.Target);
        Check(target with { Batch = source.Batch } == source && target.Batch == ConverterBatch.Default, "Workspace differs or batch parameters travelled");
        Check(!Directory.Exists(Path.Combine(fixture.Target, ConverterSettingsStore.MigrationDirectoryName)), "Migration copy travelled");

        var restored = new ConverterSettingsStore(fixture.Target);
        var opened = restored.Load();
        var selection = restored.Profiles!.Inspect();
        Check(opened.Kind == ConverterLoadKind.Current && selection.Profiles.Count == 2 && selection.LastActiveId == print.Id &&
            opened.State.ProfileId == source.ProfileId && source.ProfileId is not null, "Restored data do not open as a valid workspace");
    }

    private static void Capture()
    {
        using var fixture = new Fixture();
        string legacy = Path.Combine(fixture.Root, "legacy");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, ConverterSettingsStore.LegacyFileName), Legacy);
        var portable = ImageConverterTransfer.Capture(legacy);
        Check(portable.Workspace.Draft.Conversion.Quality == 77 && portable.Profiles.Length == 0 && portable.Workspace.ProfileId is null &&
            portable.DefaultProfileId is null, "Legacy installation was not read as the module would start");
        Check(Directory.GetFileSystemEntries(legacy, "*", SearchOption.AllDirectories).Length == 1, "Capture wrote into a legacy installation");

        string fresh = Path.Combine(fixture.Root, "fresh");
        Check(ImageConverterTransfer.Capture(fresh).Workspace.Draft == ConverterRules.Factory && !Directory.Exists(fresh),
            "New installation is not factory values or capture created it");

        // A workspace that names a deleted profile travels without the association.
        string orphan = Path.Combine(fixture.Root, "orphan");
        Seed(orphan, State(40, E), A, null, Item(A, "Výchozí", 80));
        Check(ImageConverterTransfer.Capture(orphan).Workspace.ProfileId is null, "Dangling association travelled");

        string damaged = Path.Combine(fixture.Root, "damaged");
        Directory.CreateDirectory(damaged);
        File.WriteAllText(ImageConverterTransfer.WorkspacePath(damaged), "{\"format\":\"radimhub-imageconverter-workspace\"");
        Throws<InvalidDataException>(() => ImageConverterTransfer.Capture(damaged));
        string output = Path.Combine(fixture.Root, "refused.json");
        bool refused = false;
        try { new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(damaged)])).ExportManualAsync(output).GetAwaiter().GetResult(); }
        catch (Exception) { refused = true; }
        Check(refused && !File.Exists(output), "Damaged workspace was exported");

        // Invalid payloads are refused by the adapter's validation.
        Throws<InvalidDataException>(() => ImageConverterTransfer.Normalize(new(new(Profile(50), new(), B), [new(A, "X", Profile(50))], null, null)));
        Throws<InvalidDataException>(() => ImageConverterTransfer.Normalize(new(new(Profile(50), new(), null),
            [new(A, "X", Profile(50)), new(B, "x", Profile(51))], null, null)));
    }

    private static void Replace()
    {
        using var fixture = new Fixture();
        Seed(fixture.Source, State(90, B, @"D:\Web"), B, B, Item(B, "Web", 90, @"D:\Web"));
        Seed(fixture.Target, State(30, A) with { Batch = new(5, 32, 500, true), Layout = new(false) }, A, A, Item(A, "Výchozí", 30));
        byte[] backup = fixture.Export(fixture.Source);
        var plan = fixture.Preview(backup, RestoreMode.Replace);
        var changes = plan.Preview.SelectMany(preview => preview.Changes).ToArray();
        Check(plan.CanApply && changes.Any(change => change.ItemId == A && change.Kind == RestoreChangeKind.Removed) &&
            changes.Any(change => change.ItemId == B && change.Kind == RestoreChangeKind.Added), "Replace preview is incomplete");
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed);
        var workspace = Workspace(fixture.Target);
        var library = Library(fixture.Target);
        Check(workspace.Draft.Conversion.Quality == 90 && workspace.ProfileId == B && workspace.Layout == new PreviewLayout() &&
            workspace.Batch == new ConverterBatch(5, 32, 500, true), "Replace did not adopt the workspace with local batch parameters");
        Check(library.Profiles.Select(profile => profile.Id).SequenceEqual([B]) && library.DefaultId == B && library.LastActiveId == B,
            "Replace did not adopt the library");

        // Unreadable local data are never overwritten, in either mode.
        File.WriteAllText(ImageConverterTransfer.ProfilesPath(fixture.Target), "{");
        var before = Snapshot(fixture.Target);
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
            Check(Throws<InvalidDataException>(() => fixture.Preview(backup, mode)).Message.Contains("profilů"), "Damaged library not refused");
        Check(Same(before, Snapshot(fixture.Target)), "Refused preview changed files");
        Seed(fixture.Target, null, B, B, Item(B, "Web", 90, @"D:\Web"));
        File.WriteAllText(ImageConverterTransfer.WorkspacePath(fixture.Target), "[]");
        Check(Throws<InvalidDataException>(() => fixture.Preview(backup, RestoreMode.Replace)).Message.Contains("nastavení"),
            "Damaged workspace not refused");
    }

    private static void Merge()
    {
        using var fixture = new Fixture();
        const string Lib = ImageConverterTransfer.ProfilesTargetId, Work = ImageConverterTransfer.WorkspaceTargetId;
        Seed(fixture.Source, State(95, D) with { Layout = new(true, 500) }, C, D,
            Item(A, "Výchozí", 90), Item(C, "Tisk", 50), Item(D, "Web", 70), Item(B, "Archiv", 20));
        Seed(fixture.Target, State(30, A) with { Batch = new(5, 32, 500, true) }, A, B, Item(A, "Výchozí", 80), Item(B, "Tisk", 60));
        byte[] backup = fixture.Export(fixture.Source);
        var before = Snapshot(fixture.Target);

        var plan = fixture.Preview(backup, RestoreMode.Merge);
        var keys = Conflicts(plan).Select(conflict => conflict.Key).ToHashSet();
        Check(!plan.CanApply && keys.SetEquals([
            new(Lib, A, RestoreConflictKind.Identity), new(Lib, B, RestoreConflictKind.Identity),
            new(Lib, C, RestoreConflictKind.Name), new(Lib, ImageConverterTransfer.SelectionGroup, RestoreConflictKind.Identity),
            new(Work, ImageConverterTransfer.DraftGroup, RestoreConflictKind.Identity),
            new(Work, ImageConverterTransfer.LayoutGroup, RestoreConflictKind.Identity)]),
            "Unexpected conflicts: " + string.Join("; ", keys));
        Check(Same(before, Snapshot(fixture.Target)), "Preview changed files");

        // Using an incoming profile whose name another local profile holds stays a conflict.
        Guid copy = Guid.NewGuid();
        var taken = ImageConverterRestorePlanner.PlanLibrary(Lib, new([Item(A, "Výchozí", 80), Item(B, "Tisk", 60)], null, null),
            new([Item(B, "výchozí", 20)], null, null), RestoreMode.Merge, [Choose(Lib, B, RestoreConflictKind.Identity, RestoreChoice.UseIncoming)]);
        Check(taken.Conflicts.Any(conflict => conflict.Key.ItemId == B) && taken.Candidate.Profiles[1].Name == "Tisk",
            "Identity conflict was resolved into a duplicate name");

        RestoreResolution[] resolutions =
        [
            Choose(Lib, A, RestoreConflictKind.Identity, RestoreChoice.CopyIncoming, "Výchozí (záloha)", copy),
            Choose(Lib, B, RestoreConflictKind.Identity, RestoreChoice.KeepLocal),
            Choose(Lib, C, RestoreConflictKind.Name, RestoreChoice.RenameIncoming, "Tisk 2"),
            Choose(Lib, ImageConverterTransfer.SelectionGroup, RestoreConflictKind.Identity, RestoreChoice.UseIncoming),
            Choose(Work, ImageConverterTransfer.DraftGroup, RestoreConflictKind.Identity, RestoreChoice.UseIncoming),
            Choose(Work, ImageConverterTransfer.LayoutGroup, RestoreConflictKind.Identity, RestoreChoice.KeepLocal)
        ];
        plan = fixture.Preview(backup, RestoreMode.Merge, resolutions);
        Check(plan.CanApply, "Resolved merge still has conflicts: " + string.Join("; ", Conflicts(plan).Select(c => c.Description)));
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed, "Merge did not commit");

        var library = Library(fixture.Target);
        Check(library.Profiles.Select(profile => (profile.Id, profile.Name, profile.Value.Conversion.Quality)).SequenceEqual(
            [(A, "Výchozí", 80), (B, "Tisk", 60), (copy, "Výchozí (záloha)", 90), (C, "Tisk 2", 50), (D, "Web", 70)]),
            "Merged library: " + string.Join(", ", library.Profiles.Select(p => p.Name)));
        Check(library.DefaultId == C && library.LastActiveId == D, "Selection preferences were not adopted");
        var workspace = Workspace(fixture.Target);
        Check(workspace.Draft.Conversion.Quality == 95 && workspace.ProfileId == D && workspace.Layout == new PreviewLayout() &&
            workspace.Batch == new ConverterBatch(5, 32, 500, true), "Merged workspace is wrong");

        // Repeating the merge finds nothing new to add.
        var again = fixture.Preview(backup, RestoreMode.Merge, [
            Choose(Lib, A, RestoreConflictKind.Identity, RestoreChoice.KeepLocal),
            Choose(Lib, B, RestoreConflictKind.Identity, RestoreChoice.KeepLocal),
            Choose(Lib, C, RestoreConflictKind.Identity, RestoreChoice.KeepLocal),
            Choose(Lib, ImageConverterTransfer.SelectionGroup, RestoreConflictKind.Identity, RestoreChoice.KeepLocal),
            Choose(Work, ImageConverterTransfer.LayoutGroup, RestoreConflictKind.Identity, RestoreChoice.KeepLocal)]);
        Check(again.CanApply && again.Preview.SelectMany(p => p.Changes).All(change => change.Kind == RestoreChangeKind.Preserved),
            "Repeated merge changes data: " + string.Join("; ", Conflicts(again).Select(c => c.Key)));
    }

    private static void Association()
    {
        var incoming = new ImageConverterContent(Profile(95), new(), D, new([Item(D, "Web", 70), Item(A, "Výchozí", 90)], null, null));
        Guid? Planned(ImageConverterContent content, RestoreMode mode, params ProfileContent<ConverterProfile>[] local) =>
            ImageConverterRestorePlanner.PlanWorkspace("w", State(30, A), true, new(local, null, null), content, mode,
                [new(new("w", ImageConverterTransfer.DraftGroup, RestoreConflictKind.Identity), RestoreChoice.UseIncoming)]).Candidate.ProfileId;

        Check(Planned(incoming, RestoreMode.Replace, Item(D, "Web", 10)) == D, "Replace must keep the backup's association");
        Check(Planned(incoming, RestoreMode.Merge) == D, "New profile without a clash must keep the association");
        Check(Planned(incoming, RestoreMode.Merge, Item(D, "Web", 70)) == D, "Identical local profile must keep the association");
        Check(Planned(incoming, RestoreMode.Merge, Item(D, "Web", 71)) is null, "Different local version must drop the association");
        Check(Planned(incoming, RestoreMode.Merge, Item(B, "web", 70)) is null, "Name clash must drop the association");
        Check(Planned(incoming with { ProfileId = null }, RestoreMode.Replace) is null, "Detached draft gained a profile");

        // A kept local draft keeps its local profile; an unreadable local library drops the incoming association.
        var kept = ImageConverterRestorePlanner.PlanWorkspace("w", State(30, A), true, new([], null, null), incoming, RestoreMode.Merge,
            [new(new("w", ImageConverterTransfer.DraftGroup, RestoreConflictKind.Identity), RestoreChoice.KeepLocal)]).Candidate;
        Check(kept.ProfileId == A && kept.Draft.Conversion.Quality == 30, "Kept local draft lost its profile");
        var unreadable = ImageConverterRestorePlanner.PlanWorkspace("w", ConverterState.Factory, false, null, incoming, RestoreMode.Merge, []);
        Check(unreadable.Conflicts.Count == 0 && unreadable.Candidate.ProfileId is null && unreadable.Candidate.Draft.Conversion.Quality == 95,
            "Missing local workspace must adopt the draft without an uncertain profile");
    }

    private static void Remap()
    {
        using var fixture = new Fixture();
        Seed(fixture.Source, State(90, A, @"D:\Fotky\Hotovo"), A, A,
            Item(A, "Výchozí", 90, @"D:\Fotky\Hotovo"), Item(B, "Jinde", 80, @"C:\Jinde"), Item(C, "Síť", 70, @"\\server\share\x"));
        byte[] backup = fixture.Export(fixture.Source);
        PathRule[] rules = [new(new(@"D:\Fotky"), new(@"E:\Archiv")), new(new(@"\\server\share"), new(@"F:\Kopie"))];
        Check(fixture.Apply(fixture.Preview(backup, RestoreMode.Replace, paths: rules)).Outcome == RestoreOutcome.Committed);
        var library = Library(fixture.Target);
        Check(Workspace(fixture.Target).Draft.Output.Directory == @"E:\Archiv\Hotovo", "Draft output was not remapped");
        Check(library.Profiles.Select(profile => profile.Value.Output.Directory).SequenceEqual([@"E:\Archiv\Hotovo", @"C:\Jinde", @"F:\Kopie\x"]),
            "Profile outputs: " + string.Join(", ", library.Profiles.Select(p => p.Value.Output.Directory)));
        Check(Workspace(fixture.Target).ProfileId == A, "Remapping must not detach the draft");
        Check(ImageConverterTransfer.Remap(Profile(50, "relativni"), new(rules)).Output.Directory == "relativni", "Relative value changed");
    }

    // ----- module freeze -----

    private static void SetDialog(ConverterWorkspace view, Form? dialog) =>
        // IC-C C3: the advanced settings are a docked panel; an open panel is the flag the freeze checks.
        typeof(ConverterWorkspace).GetField("_advancedOpen", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(view, dialog is not null);

    private static TrackBar Quality(ConverterWorkspace view) => Find<TrackBar>(view, "Quality");
    private static string Status(ConverterWorkspace view) => Find<Label>(view, "WorkspaceStatus").Text;
    private static void Autosave(ConverterWorkspace view) =>
        typeof(ConverterWorkspace).GetMethod("SaveSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, [view.Settings]);

    private static void Freeze()
    {
        using var s = new Session();
        var view = s.View;
        string directory = new RadimHub.Core.HubPaths(s.Root).ModuleDirectory("ImageConverter");
        using var fixture = new Fixture(directory, Path.Combine(s.Root, "restore"));
        Seed(fixture.Source, State(90, B), B, B, Item(B, "Výchozí", 90));
        byte[] backup = fixture.Export(fixture.Source);
        Quality(view).Value = 50;
        Autosave(view);
        Guid local = view.ActiveProfileId ?? throw new InvalidOperationException("Fresh workspace has no profile");

        using (var dialog = new Form())
        {
            SetDialog(view, dialog);
            Check(s.Module.TryFreezeForRestore() is null && Status(view).Contains("rozšířená"), "Open advanced settings did not refuse");
            SetDialog(view, null);
        }

        Quality(view).Value = 55;
        var before = Snapshot(directory);
        using (new FileStream(ImageConverterTransfer.WorkspacePath(directory) + ".write.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            Check(s.Module.TryFreezeForRestore() is null && Status(view).Contains("nepodařilo uložit"), "Unsavable draft did not refuse");
        Check(Same(before, Snapshot(directory)) && Find<Control>(view, "ProfileChoice").Enabled, "Refused freeze changed data or controls");

        using (var freeze = s.Module.TryFreezeForRestore())
        {
            Check(freeze is not null, "Freeze refused: " + Status(view));
            Check(Workspace(directory).Draft.Conversion.Quality == 55, "Unsaved draft was not saved before the restore");
            Check(!Find<Control>(view, "ProfileChoice").Enabled && !Find<Control>(view, "SaveProfile").Enabled &&
                !Find<Control>(view, "StartBatch").Enabled && !Quality(view).Enabled && !Find<Control>(view, "AdvancedSettings").Enabled,
                "Frozen module still offers editing");
            Check(!view.Store.Save(State(12, null), out string? refused) && refused!.Contains("obnova"), "Frozen store saved");
            Throws<InvalidOperationException>(() => s.Module.TryFreezeForRestore());

            var plan = fixture.Preview(backup, RestoreMode.Merge, [
                Choose(ImageConverterTransfer.WorkspaceTargetId, ImageConverterTransfer.DraftGroup, RestoreConflictKind.Identity, RestoreChoice.KeepLocal),
                Choose(ImageConverterTransfer.WorkspaceTargetId, ImageConverterTransfer.LayoutGroup, RestoreConflictKind.Identity, RestoreChoice.KeepLocal),
                Choose(ImageConverterTransfer.ProfilesTargetId, B, RestoreConflictKind.Name, RestoreChoice.RenameIncoming, "Výchozí (záloha)"),
                Choose(ImageConverterTransfer.ProfilesTargetId, ImageConverterTransfer.SelectionGroup, RestoreConflictKind.Identity, RestoreChoice.KeepLocal)]);
            Check(plan.CanApply, "Merge with the module's data has conflicts: " + string.Join("; ", Conflicts(plan).Select(c => c.Key)));
            Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed, "Merge did not commit");
        }
        Pump(() => Quality(view).Enabled, 5);
        var workspace = Workspace(directory);
        Check(workspace.Draft.Conversion.Quality == 55 && workspace.ProfileId == local, "Kept local draft lost its value or profile");
        Check(Library(directory).Profiles.Select(profile => profile.Name).SequenceEqual(["Výchozí", "Výchozí (záloha)"]), "Library not merged");
        // The module's library session is stale now: it can never overwrite the restored library.
        Throws<DocumentChangedException>(() => view.Store.Profiles!.Create("Pozdě", Profile(10)));
        Check(Library(directory).Profiles.Count == 2, "Stale library write reached the file");
    }

    private static void StaleWrites()
    {
        using var s = new Session();
        var view = s.View;
        string directory = new RadimHub.Core.HubPaths(s.Root).ModuleDirectory("ImageConverter");
        using var fixture = new Fixture(directory, Path.Combine(s.Root, "restore"));
        Seed(fixture.Source, State(90, B), B, B, Item(B, "Web", 90));
        byte[] backup = fixture.Export(fixture.Source);
        Quality(view).Value = 50;
        Autosave(view);

        // A rolled back restore leaves identical documents: after release the module writes as before.
        var before = Snapshot(directory);
        using (var freeze = s.Module.TryFreezeForRestore())
        {
            Check(freeze is not null, "Freeze refused: " + Status(view));
            var plan = fixture.Preview(backup, RestoreMode.Replace);
            RestoreResult result;
            using (new FileStream(ImageConverterTransfer.ProfilesPath(directory) + ".write.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                result = fixture.Apply(plan);
            Check(result.Outcome == RestoreOutcome.RolledBack, "Failed publication must roll back, got " + result.Outcome);
        }
        Check(Same(before, Snapshot(directory)), "Rollback changed the module's documents");
        Check(Quality(view).Enabled && Find<Control>(view, "ProfileChoice").Enabled && Status(view).Contains("neproběhla"), "Module stayed frozen");
        Quality(view).Value = 57;
        Autosave(view);
        Check(Workspace(directory).Draft.Conversion.Quality == 57, "Module cannot save after rollback");
        view.Store.Profiles!.Create("Po vrácení", Profile(20));

        // A committed restore keeps the module frozen; neither the draft nor the library session can overwrite it.
        var freezeAfterCommit = s.Module.TryFreezeForRestore();
        Check(freezeAfterCommit is not null);
        Check(fixture.Apply(fixture.Preview(backup, RestoreMode.Replace)).Outcome == RestoreOutcome.Committed, "Replace did not commit");
        var restored = Snapshot(directory);
        Check(Workspace(directory).Draft.Conversion.Quality == 90 && Library(directory).Profiles.Single().Name == "Web", "Replace not applied");
        view.Store.Frozen = false; // Even a released store refuses: its revision predates the restore.
        Check(!view.Store.Save(State(11, null), out string? stale) && stale!.Contains("změnil"), "Stale draft write was not refused: " + stale);
        Throws<DocumentChangedException>(() => view.Store.Profiles!.Create("Pozdě", Profile(10)));
        view.Store.Frozen = true;
        s.Shell.Close();
        Pump(() => s.Shell.IsDisposed, 30);
        Check(Same(restored, Snapshot(directory)), "Closing the frozen module wrote over the restored data");
        GC.KeepAlive(freezeAfterCommit);
    }
}
