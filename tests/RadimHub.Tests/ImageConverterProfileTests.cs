using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Profiles;
using RadimHub.Storage;
using static ImageWorkspaceTests;

/// <summary>SPB-07C.2: shared reentrant gate, interrupted initialization, local path guard and the profile UI.</summary>
internal static class ImageConverterProfileTests
{
    // Quality 77, numbered collisions and a subfolder; everything else uses the previous defaults.
    private const string Legacy = """{"Conversion":{"Quality":77},"OutputMode":1,"SubfolderName":"Hotovo","CollisionPolicy":1,"CollisionPolicyConfigured":true}""";

    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("SPB-07C.2 gate: reentrant gate joins nested writers of one thread and refuses other threads", Reentrant);
        run("SPB-07C.2 migration: copy, profile and workspace are written under one lease of a non-reentrant gate", MigrationLease);
        run("SPB-07C.2 initialization: interrupted first save completes once, deleted profiles stay deleted", Initialization);
        run("SPB-07C.2 location: junctions refuse workspace, sidecar, migration copy and profile library", Location);
        run("SPB-07C.2 UI: indicator, autosave without profile change, Uložit, Uložit jako nový and Zahodit", Editing);
        run("SPB-07C.2 UI: switching with unsaved changes offers save, discard or stay", Switching);
        run("SPB-07C integration: opening a reordered profile list marks the active profile", ReorderedProfiles);
        run("SPB-07C.2 UI: external change, deleted active profile and unavailable library", Conflicts);
        run("SPB-07C.2 UI: fresh installation adopts the profile created by the first save", FreshUi);
        run("SPB-07C.2 UI: running batch locks profile controls and keeps its settings snapshot", RunningBatch);
        run("SPB-07C.3 gate: a lease released on another thread is refused and stays with its owner", ForeignRelease);
        run("SPB-07C.3 initialization: an unreadable library holds back the first save and the migration in every branch", UnreadableLibrary);
        run("SPB-07C.3 UI: the draft keeps its profile through interrupted switches and restarts", InterruptedSwitch);
        if (screenshots is not null) run("SPB-07C.2 UI: profile controls and dialogs in both themes", () => Screenshots(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private sealed class Root : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RadimHub-SPB07C2-" + Guid.NewGuid().ToString("N"));
        internal Root() => Directory.CreateDirectory(Path);
        internal string Workspace => System.IO.Path.Combine(Path, ConverterSettingsStore.FileName);
        internal string Legacy => System.IO.Path.Combine(Path, ConverterSettingsStore.LegacyFileName);
        internal string Library => System.IO.Path.Combine(Path, "profiles", "component-imageconverter", "kind-conversion.json");
        internal string[] Files => Directory.GetFiles(Path, "*", SearchOption.AllDirectories);
        public void Dispose()
        {
            Check(System.IO.Path.GetFileName(Path).StartsWith("RadimHub-SPB07C2-", StringComparison.Ordinal));
            if (Directory.Exists(Path)) Directory.Delete(Path, true);
        }
    }

    /// <summary>Like the restore gate: not reentrant, a second acquisition fails.</summary>
    private sealed class StrictGate
    {
        internal bool Busy;
        internal int Entered;
        internal int Held;
        internal IDisposable Enter()
        {
            if (Busy || Held > 0) throw new IOException("Brána je obsazená.");
            Entered++; Held++;
            return new Lease(this);
        }
        private sealed class Lease(StrictGate gate) : IDisposable
        {
            private bool _done;
            public void Dispose() { if (!_done) { _done = true; gate.Held--; } }
        }
    }

    private static ProfileStore<ConverterProfile> Library(string directory) => new(directory, ConverterRules.Family);
    private static string DataDir(ImageWorkspaceTests.Session s) => new HubPaths(s.Root).ModuleDirectory("ImageConverter");
    private static ConverterProfile Value(ProfileStore<ConverterProfile> profiles, Guid id) => profiles.BeginDraft(id).Value;
    private static Guid Id(ProfileStore<ConverterProfile> profiles, string name) => profiles.Inspect().Profiles.Single(p => p.Name == name).Id;
    private static ConverterState WithQuality(int quality) =>
        ConverterState.Factory with { Draft = ConverterRules.Factory with { Conversion = ConverterRules.Factory.Conversion with { Quality = quality } } };
    private static TrackBar Quality(ConverterWorkspace view) => Find<TrackBar>(view, "Quality");
    private static string Status(ConverterWorkspace view) => Find<Label>(view, "WorkspaceStatus").Text;
    private static void Autosave(ConverterWorkspace view) =>
        typeof(ConverterWorkspace).GetMethod("SaveSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, [view.Settings]);

    private static void Reentrant()
    {
        var gate = new StrictGate();
        var reentrant = new ReentrantWriterGate(gate.Enter);
        var outer = reentrant.Enter();
        using (reentrant.Enter())
        using (reentrant.Enter())
            Check(reentrant.IsHeld && gate.Entered == 1 && gate.Held == 1, "Nested scope acquired the gate again");
        Check(gate.Held == 1 && reentrant.IsHeld, "Nested release freed the outer lease");
        Exception? other = null;
        bool heldElsewhere = true;
        var thread = new Thread(() =>
        {
            heldElsewhere = reentrant.IsHeld;
            try { reentrant.Enter().Dispose(); }
            catch (Exception error) { other = error; }
        });
        thread.Start(); thread.Join();
        Check(other is IOException && !heldElsewhere && gate.Entered == 1, "Another thread joined the lease");
        outer.Dispose(); outer.Dispose();
        Check(gate.Held == 0 && !reentrant.IsHeld, "Outer release did not free the gate once");

        gate.Busy = true;
        bool refused = false;
        try { reentrant.Enter(); }
        catch (IOException) { refused = true; }
        Check(refused && !reentrant.IsHeld && gate.Held == 0, "Failed acquisition left the gate held");
        gate.Busy = false;
        Exception? later = null;
        var next = new Thread(() => { try { reentrant.Enter().Dispose(); } catch (Exception error) { later = error; } });
        next.Start(); next.Join();
        Check(later is null && gate.Entered == 2 && gate.Held == 0, "Gate unusable after release");
    }

    private static void MigrationLease()
    {
        using var root = new Root();
        File.WriteAllText(root.Legacy, Legacy);
        var gate = new StrictGate { Busy = true };
        var waiting = new ConverterSettingsStore(root.Path, gate.Enter).Load();
        Check(waiting.Kind == ConverterLoadKind.Blocked && root.Files.SequenceEqual([root.Legacy]), "Busy gate let migration write: " + string.Join(", ", root.Files));

        gate.Busy = false;
        var store = new ConverterSettingsStore(root.Path, gate.Enter);
        var load = store.Load();
        Check(load.Kind == ConverterLoadKind.Migrated && gate.Entered == 1 && gate.Held == 0,
            $"Migration took {gate.Entered} leases or failed: {load.Message}");
        Check(File.Exists(root.Workspace) && File.Exists(root.Library) &&
            System.IO.Directory.GetFiles(Path.Combine(root.Path, "migration"), "*.pre-migration.json").Length == 1, "Migration did not write all parts");

        // The store and its profile library share one reentrant gate; each write still takes one lease.
        Check(store.Save(load.State with { Layout = new(false) }, out _) && gate.Entered == 2, "Settings write did not take one lease");
        var profiles = store.Profiles!;
        var draft = profiles.BeginDraft(profiles.Inspect().LastActiveId!.Value);
        draft.Value = draft.Value with { Conversion = draft.Value.Conversion with { Quality = 12 } };
        draft.Save();
        Check(gate.Entered == 3 && gate.Held == 0, "Profile write did not take one lease");

        // First save of a new installation: initial profile and document under one lease.
        using var fresh = new Root();
        var first = new ConverterSettingsStore(fresh.Path, gate.Enter);
        first.Load();
        Check(first.Save(WithQuality(55), out string? error) && gate.Entered == 4 && gate.Held == 0, "First save: " + error);
        Check(Library(fresh.Path).Inspect().Profiles.Count == 1, "First save did not create the profile");
    }

    private static void Initialization()
    {
        // Interrupted after the profile, before workspace.json: the restart completes without a duplicate.
        using var root = new Root();
        var store = new ConverterSettingsStore(root.Path);
        store.Load();
        System.IO.Directory.CreateDirectory(root.Workspace);
        Check(!store.Save(WithQuality(55), out string? error) && error is not null, "Blocked document write succeeded");
        Check(Library(root.Path).Inspect().Profiles.Count == 1, "Profile step did not run first");
        System.IO.Directory.Delete(root.Workspace);
        var restarted = new ConverterSettingsStore(root.Path);
        Check(restarted.Load().Kind == ConverterLoadKind.Fresh && restarted.Save(WithQuality(55), out _), "Restart did not complete");
        var selection = Library(root.Path).Inspect();
        Check(selection.Profiles.Count == 1 && selection.LastActiveId == selection.Profiles[0].Id && File.Exists(root.Workspace),
            "Completed initialization duplicated or lost the profile");

        // A profile deleted after the completed initialization is never recreated.
        var library = Library(root.Path);
        library.Remove(library.Inspect().Profiles.Single().Id);
        var again = new ConverterSettingsStore(root.Path);
        Check(again.Load().Kind == ConverterLoadKind.Current && again.Save(WithQuality(56), out _), "Reopen after deletion failed");
        Check(Library(root.Path).Inspect().Profiles.Count == 0, "Deleted profile was recreated");

        // The same after a migration.
        using var migrated = new Root();
        File.WriteAllText(migrated.Legacy, Legacy);
        Check(new ConverterSettingsStore(migrated.Path).Load().Kind == ConverterLoadKind.Migrated);
        var migratedLibrary = Library(migrated.Path);
        migratedLibrary.Remove(migratedLibrary.Inspect().Profiles.Single().Id);
        var reopened = new ConverterSettingsStore(migrated.Path);
        Check(reopened.Load().Kind == ConverterLoadKind.Current && reopened.Save(WithQuality(57), out _) &&
            Library(migrated.Path).Inspect().Profiles.Count == 0, "Migration recreated a deleted profile");

        // A failing profile step fails the first save; nothing is marked complete.
        using var failing = new Root();
        var guarded = new ConverterSettingsStore(failing.Path);
        guarded.Load();
        System.IO.Directory.CreateDirectory(failing.Library);
        Check(!guarded.Save(WithQuality(58), out error) && error!.Contains("profil") && !File.Exists(failing.Workspace),
            "First save completed without its profile: " + error);
        System.IO.Directory.Delete(failing.Library);
        Check(guarded.Save(WithQuality(58), out _) && Library(failing.Path).Inspect().Profiles.Count == 1, "Retry did not complete");

        // A user who saved an own profile before the first autosave does not get an extra factory profile.
        using var own = new Root();
        var ownStore = new ConverterSettingsStore(own.Path);
        ownStore.Load();
        ownStore.Profiles!.Create("Můj", WithQuality(40).Draft);
        Check(ownStore.Save(WithQuality(40), out _) && Library(own.Path).Inspect().Profiles.Single().Name == "Můj", "Factory profile added next to an own profile");
    }

    private static void Location()
    {
        // Data directory behind a junction: nothing is read or written there.
        using (var target = new Root())
        using (var root = new Root())
        {
            File.WriteAllText(target.Legacy, Legacy);
            string link = Path.Combine(root.Path, "data");
            Linked(link, target.Path, () =>
            {
                var store = new ConverterSettingsStore(link);
                var load = store.Load();
                Check(load.Kind == ConverterLoadKind.Blocked && store.Profiles is null && store.ProfilesError is not null, "Junction data directory accepted");
                Check(!store.Save(ConverterState.Factory, out _) && target.Files.SequenceEqual([target.Legacy]), "Junction target was written");
            });
        }

        // Write-lock sidecar replaced by a junction.
        using (var target = new Root())
        using (var root = new Root())
        {
            Linked(root.Workspace + ".write.lock", target.Path, () =>
                Check(new ConverterSettingsStore(root.Path).Load().Kind == ConverterLoadKind.Blocked && target.Files.Length == 0, "Sidecar junction accepted"));
        }

        // Migration directory behind a junction: no copy, no profile, no document.
        using (var target = new Root())
        using (var root = new Root())
        {
            File.WriteAllText(root.Legacy, Legacy);
            Linked(Path.Combine(root.Path, ConverterSettingsStore.MigrationDirectoryName), target.Path, () =>
            {
                var load = new ConverterSettingsStore(root.Path).Load();
                Check(load.Kind == ConverterLoadKind.Blocked && load.Message!.Contains("kopii") && target.Files.Length == 0 &&
                    !File.Exists(root.Workspace) && !File.Exists(root.Library), "Migration copy followed a junction: " + load.Message);
            });
        }

        // Profile library behind a junction: profiles unavailable, initialization does not complete without them.
        using (var target = new Root())
        using (var root = new Root())
        {
            Linked(Path.Combine(root.Path, "profiles"), target.Path, () =>
            {
                var store = new ConverterSettingsStore(root.Path);
                Check(store.Profiles is null && store.ProfilesError is not null, "Junction library accepted");
                Check(store.Load().Kind == ConverterLoadKind.Fresh && !store.Save(WithQuality(50), out _) && !File.Exists(root.Workspace),
                    "First save completed without a reachable library");
                bool refused = false;
                try { _ = new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family, null, ConverterSettingsStore.RequireLocal); }
                catch (IOException) { refused = true; }
                Check(refused && target.Files.Length == 0, "Profile store guard did not refuse the junction");

                File.WriteAllText(root.Legacy, Legacy);
                Check(new ConverterSettingsStore(root.Path).Load().Kind == ConverterLoadKind.Blocked && !File.Exists(root.Workspace),
                    "Migration completed without a reachable library");
            });
        }
    }

    /// <summary>Creates a junction for the duration of <paramref name="body"/> and removes the link itself afterwards.</summary>
    private static void Linked(string link, string target, Action body)
    {
        ShellComponentTests.Junction(link, target);
        try { body(); }
        finally { System.IO.Directory.Delete(link); }
    }

    private static void Editing()
    {
        using var s = new ImageWorkspaceTests.Session(Legacy);
        var view = s.View;
        var library = Library(DataDir(s));
        var initial = library.Inspect();
        Guid first = initial.LastActiveId!.Value;
        var combo = Find<ComboBox>(view, "ProfileChoice");
        Check(view.ActiveProfileId == first && !view.ProfileDirty && view.ProfileStateText == "Uloženo v profilu" && combo.Text == "Výchozí",
            "Migrated profile is not active and clean");
        Check(Find<Button>(view, "SaveProfile").Enabled == false && Find<Button>(view, "SaveProfile").Text == "Uložit do profilu", "Clean profile can be saved");

        string stored = File.ReadAllText(library.FilePath);
        Quality(view).Value = 55;
        Check(view.ProfileDirty && view.ProfileStateText.Contains("Neuložené") && Find<Button>(view, "SaveProfile").Enabled, "Change not indicated");
        Autosave(view);
        Check(ConverterSettingsStore.Decode(File.ReadAllBytes(view.Store.FilePath)).Draft.Conversion.Quality == 55 &&
            File.ReadAllText(library.FilePath) == stored && view.ProfileDirty, "Autosave changed the profile");

        Check(view.SaveProfile() && !view.ProfileDirty && Value(Library(DataDir(s)), first).Conversion.Quality == 55, "Uložit failed");
        Check(Status(view).Contains("Výchozí"), "Save not reported");

        // Uložit jako nový: a duplicate name is reported in the dialog, a cancel creates nothing.
        Quality(view).Value = 70;
        view.ProfileNameForTest = (_, _) => false;
        Check(!view.SaveProfileAs() && Library(DataDir(s)).Inspect().Profiles.Count == 1, "Canceled dialog created a profile");
        var answers = new List<string?>();
        string? suggested = null;
        view.ProfileNameForTest = (name, create) =>
        {
            suggested = name;
            answers.Add(create("výchozí"));
            answers.Add(create("  Web  "));
            return answers[^1] is null;
        };
        Check(view.SaveProfileAs(), "Uložit jako nový failed");
        Check(suggested == "Výchozí (kopie)" && answers[0]!.Contains("existuje") && answers[1] is null, "Name conflict not reported");
        library = Library(DataDir(s));
        Guid web = Id(library, "Web");
        Check(view.ActiveProfileId == web && library.Inspect().LastActiveId == web && !view.ProfileDirty && combo.Text == "Web",
            "New profile is not active");
        Check(Value(library, web).Conversion.Quality == 70 && Value(library, first).Conversion.Quality == 55, "Profiles hold wrong values");
        Check(combo.Items.Cast<string>().SequenceEqual(["Výchozí", "Web"]), "Combo items differ");

        // Zahodit loads the stored profile again.
        Quality(view).Value = 20;
        Find<ComboBox>(view, "CollisionPolicy").SelectedIndex = 0;
        Check(view.ProfileDirty && view.DiscardProfileChanges(), "Discard refused");
        Check(Quality(view).Value == 70 && view.Settings.CollisionPolicy == BatchCollisionPolicy.Number && !view.ProfileDirty, "Discard did not restore");
        Check(!view.DiscardProfileChanges(), "Clean discard did something");
        Check(Value(Library(DataDir(s)), web).Conversion.Quality == 70, "Discard changed the profile");
    }

    private static void Commit(ComboBox combo, int index)
    {
        combo.SelectedIndex = index;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(combo, [EventArgs.Empty]);
    }

    private static void Switching()
    {
        using var s = new ImageWorkspaceTests.Session(Legacy);
        var view = s.View;
        Guid first = view.ActiveProfileId!.Value;
        Quality(view).Value = 60;
        view.ProfileNameForTest = (_, create) => create("Web") is null;
        Check(view.SaveProfileAs());
        Guid web = view.ActiveProfileId!.Value;
        var combo = Find<ComboBox>(view, "ProfileChoice");

        // Clean switch: no question, values of the profile, remembered as last active.
        view.ProfileSwitchForTest = (_, _) => throw new InvalidOperationException("No question expected");
        Commit(combo, 0);
        Check(view.ActiveProfileId == first && Quality(view).Value == 77 && !view.ProfileDirty &&
            Library(DataDir(s)).Inspect().LastActiveId == first, "Clean switch failed");
        Check(ConverterSettingsStore.Decode(File.ReadAllBytes(view.Store.FilePath)).Draft.Conversion.Quality == 77, "Switch did not autosave the draft");

        // Stay keeps profile, values and selection.
        Quality(view).Value = 33;
        (string, string)? asked = null;
        view.ProfileSwitchForTest = (current, target) => { asked = (current, target); return ProfileSwitch.Stay; };
        string stored = File.ReadAllText(Library(DataDir(s)).FilePath);
        Commit(combo, 1);
        Check(asked == ("Výchozí", "Web") && view.ActiveProfileId == first && Quality(view).Value == 33 && view.ProfileDirty &&
            combo.SelectedIndex == 0 && File.ReadAllText(Library(DataDir(s)).FilePath) == stored, "Stay changed something");

        // Discard switches without saving.
        view.ProfileSwitchForTest = (_, _) => ProfileSwitch.Discard;
        Check(view.SelectProfile(web) && view.ActiveProfileId == web && Quality(view).Value == 60 && !view.ProfileDirty, "Discard switch failed");
        Check(Value(Library(DataDir(s)), first).Conversion.Quality == 77, "Discarded changes were saved");

        // Save stores the changes in the profile being left.
        Quality(view).Value = 44;
        view.ProfileSwitchForTest = (_, _) => ProfileSwitch.Save;
        Check(view.SelectProfile(first) && view.ActiveProfileId == first && Quality(view).Value == 77, "Save switch failed");
        Check(Value(Library(DataDir(s)), web).Conversion.Quality == 44, "Changes of the left profile were not saved");

        // A save that cannot happen keeps the user on the profile.
        Quality(view).Value = 45;
        Find<TextBox>(view, "OutputSubfolder").Text = "a/b";
        Check(!view.SelectProfile(web) && view.ActiveProfileId == first && Quality(view).Value == 45, "Invalid save still switched");
    }

    private static void ReorderedProfiles()
    {
        using var session = new ImageWorkspaceTests.Session(Legacy);
        var view = session.View;
        Guid active = view.ActiveProfileId!.Value;
        var combo = Find<FluentComboBox>(view, "ProfileChoice");
        Check(combo.SelectedIndex == 0 && combo.Text == "Výchozí");

        var library = Library(DataDir(session));
        library.Create("Alfa", ConverterRules.Factory);
        library.Rename(active, "Záložní");

        combo.Focus();
        combo.DroppedDown = true;
        Application.DoEvents();
        Check(combo.DroppedDown && combo.SelectedIndex == 1 && combo.CheckedIndex == 1 &&
            Equals(combo.Items[combo.CheckedIndex], "Záložní") && view.ActiveProfileId == active,
            "The open list did not mark the active profile after reloading and reordering");
        combo.DroppedDown = false;
        Application.DoEvents();
        Check(view.ActiveProfileId == active, "Opening the list changed the active profile");
    }

    private static void Conflicts()
    {
        using var s = new ImageWorkspaceTests.Session(Legacy);
        var view = s.View;
        Guid first = view.ActiveProfileId!.Value;
        var other = Library(DataDir(s));

        // Changed elsewhere: the first save reports it, the second overwrites knowingly.
        Quality(view).Value = 50;
        var foreign = other.BeginDraft(first);
        foreign.Value = foreign.Value with { Conversion = foreign.Value.Conversion with { Quality = 90 } };
        foreign.Save();
        Check(!view.SaveProfile() && Status(view).Contains("mezitím") && view.ActiveProfileId == first && Quality(view).Value == 50 && view.ProfileDirty,
            "External change not reported");
        Check(view.SaveProfile() && Value(Library(DataDir(s)), first).Conversion.Quality == 50, "Second save did not overwrite");

        // Zahodit takes the stored version, including an external change.
        other.Reload();
        foreign = other.BeginDraft(first);
        foreign.Value = foreign.Value with { Conversion = foreign.Value.Conversion with { Quality = 91 } };
        foreign.Save();
        Quality(view).Value = 10;
        Check(view.DiscardProfileChanges() && Quality(view).Value == 91 && !view.ProfileDirty, "Discard did not load the stored profile");

        // Deleted elsewhere: the settings stay, the profile is no longer active.
        other.Reload();
        other.Create("Druhý", ConverterRules.Factory);
        other.Remove(first);
        Quality(view).Value = 12;
        Check(!view.SaveProfile() && view.ActiveProfileId is null && Quality(view).Value == 12, "Deleted profile still active");
        var combo = Find<ComboBox>(view, "ProfileChoice");
        Check(combo.Items.Cast<string>().SequenceEqual(["(bez profilu)", "Druhý"]) && combo.SelectedIndex == 0 &&
            view.ProfileStateText.StartsWith("Vyberte") && Find<Button>(view, "SaveProfile").Text == "Uložit jako nový…", "Detached state differs");
        view.ProfileNameForTest = (_, create) => create("Obnovený") is null;
        Find<Button>(view, "SaveProfile").PerformClick();
        Check(view.ActiveProfileName == "Obnovený" && Value(Library(DataDir(s)), view.ActiveProfileId!.Value).Conversion.Quality == 12,
            "Save as from the detached state failed");

        // Unreadable library: the module works, profiles are unavailable and nothing touches the file.
        using var root = new Root();
        using var tasks = new TaskService();
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(root.Library)!);
        File.WriteAllText(root.Library, "{ poškozeno");
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var broken = (ConverterWorkspace)module.Screen;
            Check(broken.Store.Profiles is null && !Find<ComboBox>(broken, "ProfileChoice").Enabled && !Find<Button>(broken, "SaveProfile").Enabled &&
                broken.ProfileStateText == "Profily nejsou dostupné." && !broken.SaveProfileAs() && !broken.SaveProfile(), "Unavailable library usable");
            Quality(broken).Value = 30;
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
            Check(Status(broken).Contains("profil"), "Refused first save not reported: " + Status(broken));
        }
        // The first save of a new installation needs the initial profile, so nothing is marked complete.
        Check(File.ReadAllText(root.Library) == "{ poškozeno" && !File.Exists(root.Workspace), "Library touched or initialization completed");
    }

    private static void FreshUi()
    {
        using var root = new Root();
        using var tasks = new TaskService();
        Guid created;
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.ActiveProfileId is null && view.ProfileStateText.StartsWith("Nastavení zatím") &&
                Find<Button>(view, "SaveProfile").Text == "Uložit jako nový…" && Find<Button>(view, "SaveProfile").Enabled &&
                !Find<ComboBox>(view, "ProfileChoice").Enabled && root.Files.Length == 0, "Fresh state differs");
            Quality(view).Value = 55;
            Autosave(view);
            var library = Library(root.Path);
            created = library.Inspect().Profiles.Single().Id;
            Check(view.ActiveProfileId == created && view.ProfileDirty && Value(library, created) == ConverterRules.Factory,
                "First save did not create and adopt the factory profile");
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.ActiveProfileId == created && view.ProfileDirty && Quality(view).Value == 55, "Unsaved changes not kept across restart");
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    private static void RunningBatch()
    {
        using var s = new ImageWorkspaceTests.Session(Legacy);
        var view = s.View;
        Guid first = view.ActiveProfileId!.Value;
        view.ProfileNameForTest = (_, create) => create("Web") is null;
        Check(view.SaveProfileAs());
        Guid web = view.ActiveProfileId!.Value;
        string folder = Path.Combine(s.Root, "many");
        System.IO.Directory.CreateDirectory(folder);
        for (int i = 0; i < 180; i++) File.Copy(s.A, Path.Combine(folder, $"image-{i:D4}.png"));
        Load(s, new ImageBatchInput(folder));
        Find<ComboBox>(view, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(view, "OutputDirectory").Text = Path.Combine(s.Root, "output");
        Find<ComboBox>(view, "OutputFormat").SelectedIndex = 3;
        Check(view.SaveProfile(), "Profile not saved before the batch");
        view.StartBatch();
        Pump(() => view.CurrentProgress is { Active: > 0 }, 30);
        var request = view.LastBatchRequest!;
        Check(view.BatchRunning && !Find<ComboBox>(view, "ProfileChoice").Enabled && !Find<Button>(view, "SaveProfile").Enabled &&
            !Find<Button>(view, "ProfileMenu").Enabled, "Profile controls usable during the batch");
        view.ProfileSwitchForTest = (_, _) => ProfileSwitch.Discard;
        string stored = File.ReadAllText(Library(DataDir(s)).FilePath);
        Check(!view.SelectProfile(first) && !view.SaveProfileAs() && !view.DiscardProfileChanges() && view.ActiveProfileId == web,
            "Profile operation ran during the batch");
        Check(request.Settings.Conversion.Format == ImageFileFormat.Avif && request.Settings.Conversion.Quality == 77 &&
            File.ReadAllText(Library(DataDir(s)).FilePath) == stored, "Snapshot or library changed");
        view.CancelBatch();
        Pump(() => !view.BatchRunning, 120); Pump(() => s.Tasks.IsQuiescent, 120);
        Check(Find<ComboBox>(view, "ProfileChoice").Enabled && view.SelectProfile(first) && view.Settings.Conversion.Format == ImageFileFormat.Jpeg,
            "Profiles not usable after the batch");
    }

    private static void ForeignRelease()
    {
        var gate = new StrictGate();
        var reentrant = new ReentrantWriterGate(gate.Enter);
        var lease = reentrant.Enter();
        var nested = reentrant.Enter();
        Exception? foreign = null;
        var thread = new Thread(() => { try { nested.Dispose(); } catch (Exception error) { foreign = error; } });
        thread.Start(); thread.Join();
        Check(foreign is InvalidOperationException && reentrant.IsHeld && gate.Held == 1, "Foreign release changed the lease");
        nested.Dispose();
        Check(reentrant.IsHeld && gate.Held == 1, "Owner could not release the refused nested lease");
        thread = new Thread(() => { try { lease.Dispose(); } catch (Exception error) { foreign = error; } });
        foreign = null;
        thread.Start(); thread.Join();
        Check(foreign is InvalidOperationException && gate.Held == 1, "Foreign release freed the gate");
        lease.Dispose();
        Check(!reentrant.IsHeld && gate.Held == 0, "Owner release failed");
    }

    private static void UnreadableLibrary()
    {
        // Unreadable when the store opens: no first save, no migration.
        using (var root = new Root())
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(root.Library)!);
            File.WriteAllText(root.Library, "{ poškozeno");
            var store = new ConverterSettingsStore(root.Path);
            Check(store.Load().Kind == ConverterLoadKind.Fresh && !store.Save(WithQuality(50), out string? error) &&
                error!.Contains("profil") && !File.Exists(root.Workspace), "First save completed without the library");
            File.WriteAllText(root.Legacy, Legacy);
            Check(new ConverterSettingsStore(root.Path).Load().Kind == ConverterLoadKind.Blocked && !File.Exists(root.Workspace),
                "Migration completed without the library");
            File.Delete(root.Library);
            var repaired = new ConverterSettingsStore(root.Path).Load();
            Check(repaired.Kind == ConverterLoadKind.Migrated && Library(root.Path).Inspect().Profiles.Single().Id == repaired.State.ProfileId,
                "Migration did not complete after the repair");
        }

        // Damaged after the store opened: the reload before the profile step refuses.
        using (var root = new Root())
        {
            var store = new ConverterSettingsStore(root.Path);
            store.Load();
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(root.Library)!);
            File.WriteAllText(root.Library, "{ poškozeno");
            Check(!store.Save(WithQuality(51), out _) && !File.Exists(root.Workspace) && File.ReadAllText(root.Library) == "{ poškozeno",
                "Damaged library let the first save complete");
            File.WriteAllText(root.Legacy, Legacy);
            File.Delete(root.Library);
            var migrating = new ConverterSettingsStore(root.Path);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(root.Library)!);
            File.WriteAllText(root.Library, "{ poškozeno");
            Check(migrating.Load().Kind == ConverterLoadKind.Blocked && !File.Exists(root.Workspace), "Damaged library let the migration complete");
        }

        // After a completed initialization the library is no longer needed for saving the draft.
        using (var root = new Root())
        {
            var store = new ConverterSettingsStore(root.Path);
            store.Load();
            Check(store.Save(WithQuality(52), out _));
            File.WriteAllText(root.Library, "{ poškozeno");
            var reopened = new ConverterSettingsStore(root.Path);
            Check(reopened.Load().Kind == ConverterLoadKind.Current && reopened.Profiles is null && reopened.Save(WithQuality(53), out _),
                "Initialized workspace could not save without the library");
        }
    }

    private static void InterruptedSwitch()
    {
        using var root = new Root();
        using var tasks = new TaskService();
        File.WriteAllText(root.Legacy, Legacy);
        Guid first, web;
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            first = view.ActiveProfileId!.Value;
            Quality(view).Value = 60;
            view.ProfileNameForTest = (_, create) => create("Web") is null;
            Check(view.SaveProfileAs());
            web = view.ActiveProfileId!.Value;
            Check(ConverterSettingsStore.Decode(File.ReadAllBytes(root.Workspace)).ProfileId == web, "Save as did not attach the draft");
            Quality(view).Value = 61;
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        // Interrupted after the draft was written, before the library remembered the switch.
        var library = Library(root.Path);
        library.SetLastActive(first);
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.ActiveProfileId == web && view.ProfileDirty && Quality(view).Value == 61, "Draft was attached to the last active profile");
            Check(Library(root.Path).Inspect().LastActiveId == web, "Last active choice did not follow the draft");

            // The draft cannot be written: the switch is shown but not remembered.
            var foreign = ConverterSettingsStore.Decode(File.ReadAllBytes(root.Workspace)) with { ProfileId = web };
            File.WriteAllBytes(root.Workspace, ConverterSettingsStore.Encode(foreign with { Layout = new(false, 333) }));
            view.ProfileSwitchForTest = (_, _) => ProfileSwitch.Discard;
            Check(view.SelectProfile(first) && Status(view).Contains("Po restartu platí předchozí profil") &&
                Library(root.Path).Inspect().LastActiveId == web, "Unwritten switch was remembered: " + Status(view));
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.ActiveProfileId == web && Quality(view).Value == 61, "Restart did not keep the stored association");

            // A profile deleted while the module was closed leaves the draft without a profile.
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        library = Library(root.Path);
        library.Remove(web);
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.ActiveProfileId is null && Quality(view).Value == 61 && Status(view).Contains("už neexistuje") &&
                Library(root.Path).Inspect().LastActiveId != web, "Deleted profile handling differs: " + Status(view));
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        Check(ConverterSettingsStore.Decode(File.ReadAllBytes(root.Workspace)).ProfileId is null, "Dangling association kept");
    }

    private static void Screenshots(string directory)
    {
        System.IO.Directory.CreateDirectory(directory);
        using var s = new ImageWorkspaceTests.Session(Legacy);
        var view = s.View;
        view.ProfileNameForTest = (_, create) => create("Web – náhledy pro e-shop") is null;
        Check(view.SaveProfileAs());
        s.Shell.ClientSize = new(1280, 820);
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            string suffix = theme.ToString().ToLowerInvariant();
            s.Shell.SetTheme(theme);
            Quality(view).Value = 77;
            view.DiscardProfileChanges();
            Save(Capture(s.Shell), directory, "profile-clean-" + suffix);
            Quality(view).Value = 64;
            Check(view.ProfileDirty);
            Save(Capture(s.Shell), directory, "profile-dirty-" + suffix);

            using (var question = view.CreateProfileSwitchDialog("Web – náhledy pro e-shop", "Výchozí"))
            {
                question.Show(s.Shell); Pump(() => question.Visible);
                Save(Capture(question), directory, "profile-switch-" + suffix);
                question.Close();
            }
            using (var naming = view.CreateProfileNameDialog("Web – náhledy pro e-shop (kopie)", _ => "Profil s tímto názvem už existuje. Zvolte jiný název."))
            {
                naming.Show(s.Shell); Pump(() => naming.Visible);
                Save(Capture(naming), directory, "profile-name-" + suffix);
                Find<Button>(naming, "CreateProfile").PerformClick();
                Check(Find<Label>(naming, "ProfileNameError").Visible, "Name error not shown");
                Save(Capture(naming), directory, "profile-name-error-" + suffix);
                naming.Close();
            }
            var size = s.Shell.Size;
            s.Shell.Size = s.Shell.MinimumSize;
            Save(Capture(s.Shell), directory, "profile-minimum-" + suffix);
            s.Shell.Size = size;
        }
    }

    private static void Save(Bitmap image, string directory, string name)
    {
        using (image) image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }

    private static Bitmap Capture(Form form)
    {
        form.Refresh(); Application.DoEvents();
        var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using var graphics = Graphics.FromImage(bitmap);
        nint dc = graphics.GetHdc();
        try { Check(PrintWindow(form.Handle, dc, 1), "Live PrintWindow capture failed"); }
        finally { graphics.ReleaseHdc(dc); }
        return bitmap;
    }

    [DllImport("user32.dll")] private static extern bool PrintWindow(nint form, nint dc, uint flags);
}
