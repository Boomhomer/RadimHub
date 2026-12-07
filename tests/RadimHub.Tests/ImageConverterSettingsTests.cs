using System.Reflection;
using System.Text;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Profiles;

/// <summary>SPB-07C.1: versioned settings document, one-time migration, typed profile family and writer gate.</summary>
internal static class ImageConverterSettingsTests
{
    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07C.1 model: every engine setting is classified and survives profile and workspace round trips", Classification);
        run("SPB-07C.1 model: normalization matches the settings panel for all option combinations", PanelEquivalence);
        run("SPB-07C.1 legacy: unversioned file is interpreted with the previous rules, valid parts independently", LegacyInterpretation);
        run("SPB-07C.1 migration: exact copy, untouched legacy file, initial profile equal to the draft", Migration);
        run("SPB-07C.1 migration: interrupted or repeated migration reuses copy and profile, keeps user choices", RepeatedMigration);
        run("SPB-07C.1 migration: invalid legacy and unreadable library keep originals and report them", InvalidSources);
        run("SPB-07C.1 fresh: nothing is written before the first save, which adds the factory profile", Fresh);
        run("SPB-07C.1 persistence: damaged, newer or externally changed documents block writing", Blocked);
        run("SPB-07C.1 concurrency: the writer gate guards settings, profiles and migration", GateScenarios);
        run("SPB-07C.1 module: migrated values load, autosave keeps the profile and reopen is identical", Module);
    }

    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Root : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RadimHub-SPB07C-" + Guid.NewGuid().ToString("N"));
        internal Root() => Directory.CreateDirectory(Path);
        internal string Workspace => System.IO.Path.Combine(Path, ConverterSettingsStore.FileName);
        internal string Legacy => System.IO.Path.Combine(Path, ConverterSettingsStore.LegacyFileName);
        internal string Library => System.IO.Path.Combine(Path, "profiles", "component-imageconverter", "kind-conversion.json");
        internal string[] Copies => Directory.Exists(System.IO.Path.Combine(Path, "migration"))
            ? Directory.GetFiles(System.IO.Path.Combine(Path, "migration"), "*.pre-migration.json") : [];
        internal string[] Files => Directory.GetFiles(Path, "*", SearchOption.AllDirectories);
        public void Dispose()
        {
            Check(System.IO.Path.GetFileName(Path).StartsWith("RadimHub-SPB07C-", StringComparison.Ordinal));
            if (Directory.Exists(Path)) Directory.Delete(Path, true);
        }
    }

    /// <summary>A valid legacy setup in which every stored field except the percentage differs from its default.</summary>
    private static ImageBatchSettings Rich(string? directory = @"D:\Export\Fotky") => new()
    {
        Conversion = new()
        {
            Format = ImageFileFormat.Jpeg, Quality = 77, TiffCompression = TiffCompression.Zip, PngCompression = 3,
            WebPLossless = false, JpegProgressive = true, AvifSpeed = 5, GifColors = 128, JpegBackground = new(8, 24, 55),
            Resize = new() { Mode = ImageResizeMode.Pad, Width = 800, Height = 600, AllowUpscale = true,
                Anchor = CropAnchor.BottomRight, PaddingColor = RgbaColor.Transparent },
            WhiteBorderTrim = new() { Enabled = true, Threshold = 240, Padding = 5 },
            Metadata = ImageMetadataMode.Preserve, PreserveGps = true
        },
        OutputMode = BatchOutputMode.PreserveDirectoryTree, OutputDirectory = directory, SubfolderName = "Hotovo",
        RememberTree = true, CollisionPolicy = BatchCollisionPolicy.Number,
        Workers = 3, QueueCapacity = 9, MaxSources = 1234, ValidateBeforeProcessing = true
    };

    /// <summary>The bytes the workspace wrote before SPB-07C.</summary>
    private static string OldWriter(ImageBatchSettings settings, bool? visible = false, double? width = 420.5, double? height = null)
    {
        var document = JsonSerializer.SerializeToNode(settings)!.AsObject();
        document["CollisionPolicyConfigured"] = true;
        if (visible is not null) document["PreviewLayout"] = JsonSerializer.SerializeToNode(new { Visible = visible, Width = width, Height = height });
        return document.ToJsonString();
    }

    /// <summary>The settings the workspace kept before SPB-07C for a legacy file (on the current panel).</summary>
    private static ConverterProfile OldEffective(string json)
    {
        using var panel = new ConverterSettingsPanel();
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.Deserialize<ImageBatchSettings>() is { } saved && saved.Conversion is { Resize: not null, WhiteBorderTrim: not null } &&
                new ImageProcessor().ValidateOptions(saved.Conversion) is null && Enum.IsDefined(saved.OutputMode) && Enum.IsDefined(saved.CollisionPolicy))
                panel.Restore(saved.CollisionPolicy == BatchCollisionPolicy.Skip && !root.TryGetProperty("CollisionPolicyConfigured", out _)
                    ? saved with { CollisionPolicy = BatchCollisionPolicy.Overwrite } : saved);
        }
        catch (Exception error) when (error is JsonException or ArgumentException or OverflowException)
        {
            panel.Restore(new() { CollisionPolicy = BatchCollisionPolicy.Overwrite });
        }
        var result = ConverterProfile.From(panel.ForStorage(panel.Settings));
        panel.Basic.Dispose();
        return result;
    }

    private static ProfileStore<ConverterProfile> Profiles(string root, Func<IDisposable>? gate = null) => new(root, ConverterRules.Family, gate);

    private static void Classification()
    {
        foreach (var (type, names) in ConverterRules.Classified)
        {
            var actual = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).Order().ToArray();
            Check(actual.SequenceEqual(names.Order()), $"{type.Name} fields changed: {string.Join(", ", actual.Except(names).Concat(names.Except(actual)))}");
        }
        var rich = Rich();
        Check(ConverterProfile.From(rich).ToSettings(ConverterBatch.Of(rich)) == rich, "Model round trip lost a value");

        using var root = new Root();
        var profiles = Profiles(root.Path);
        var profile = ConverterProfile.From(rich with { Conversion = rich.Conversion with { Format = ImageFileFormat.Jpeg, PreserveGps = true } });
        var created = profiles.Create("Fotky", profile);
        Check(Profiles(root.Path).BeginDraft(created.Id).Value == profile, "Profile JSON round trip lost a value");
        string json = File.ReadAllText(root.Library);
        Check(json.Contains("\"format\": \"Jpeg\"") && json.Contains("\"collision\": \"Number\""), "Choices are not stored by name");
        var state = new ConverterState(ConverterProfile.From(rich), ConverterBatch.Of(rich), new(false, 420.5, 310));
        Check(ConverterSettingsStore.Decode(ConverterSettingsStore.Encode(state)) == state, "Workspace round trip lost a value");
        Check(!Encoding.UTF8.GetString(ConverterSettingsStore.Encode(state)).Contains("usesOutputDirectory"), "Derived value stored");

        // Profiles must carry a valid subfolder, drafts may hold an unfinished one.
        var unfinished = profile with { Output = profile.Output with { Subfolder = "a/b" } };
        ConverterRules.ValidateDraft(unfinished);
        bool rejected = false;
        try { profiles.Create("Neplatný", unfinished); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Profile accepted an invalid subfolder");
    }

    private static IEnumerable<ImageBatchSettings> Matrix()
    {
        var rich = Rich();
        foreach (var mode in Enum.GetValues<ImageResizeMode>())
            yield return rich with { Conversion = rich.Conversion with { Resize = rich.Conversion.Resize with { Mode = mode, Percent = 33.333333333333336 } } };
        foreach (var output in Enum.GetValues<BatchOutputMode>())
            foreach (bool tree in new[] { false, true })
                foreach (string? directory in new[] { null, "   ", @"E:\Výstup" })
                    yield return rich with { OutputMode = output, RememberTree = tree, OutputDirectory = directory };
        foreach (var format in Enum.GetValues<ImageFileFormat>())
            foreach (bool lossless in new[] { false, true })
                yield return rich with { Conversion = rich.Conversion with { Format = format, WebPLossless = lossless, Metadata = ImageMetadataMode.Remove } };
        foreach (var color in new RgbaColor[] { RgbaColor.White, RgbaColor.Transparent, new(10, 20, 30), new(0, 0, 0) })
            yield return rich with { Conversion = rich.Conversion with { Resize = rich.Conversion.Resize with { PaddingColor = color } } };
        foreach (string subfolder in new[] { "a/b", "", "CON", "Výsledky" })
            yield return rich with { SubfolderName = subfolder };
        yield return rich with { Conversion = rich.Conversion with { Resize = new() { Width = null, Height = null, Percent = null } } };
        yield return new ImageBatchSettings();
    }

    private static void PanelEquivalence()
    {
        using var panel = new ConverterSettingsPanel();
        Check(ConverterProfile.From(panel.ForStorage(panel.Settings)) == ConverterRules.Factory, "Factory differs from a new panel");
        int index = 0;
        foreach (var saved in Matrix())
        {
            panel.Restore(saved);
            var actual = ConverterProfile.From(panel.ForStorage(panel.Settings));
            Check(actual == ConverterRules.Effective(saved), $"Case {index} differs from the panel: {actual} / {ConverterRules.Effective(saved)}");
            Check((panel.Settings.Conversion is { AvifSpeed: 5, GifColors: 128, JpegBackground: { R: 8, G: 24, B: 55 } } && panel.Settings.Conversion.JpegProgressive == (panel.Settings.Conversion.Format == ImageFileFormat.Jpeg)) || saved == new ImageBatchSettings(),
                "Panel dropped a conversion option without a control");
            index++;
        }
        panel.Basic.Dispose();
    }

    private static void LegacyInterpretation()
    {
        var rich = Rich();
        string[] valid =
        [
            OldWriter(rich),
            """{"OutputMode":1,"CollisionPolicy":0}""",
            """{"CollisionPolicy":0,"CollisionPolicyConfigured":true}""",
            """{"CollisionPolicy":1}""",
            """{"OutputMode":2,"CollisionPolicy":2,"SubfolderName":"a/b"}""",
            OldWriter(rich with { Conversion = rich.Conversion with { Resize = new() { Mode = ImageResizeMode.Width, Width = 420 } } }, null),
        ];
        foreach (string json in valid)
        {
            var (state, ok) = ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes(json));
            Check(ok && state.Draft == OldEffective(json), "Legacy settings differ from the previous workspace: " + json);
            var (bom, _) = ConverterSettingsStore.ReadLegacy([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json)]);
            Check(bom == state, "BOM changed the interpretation");
        }
        Check(ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes("""{"OutputMode":1,"CollisionPolicy":0}""")).State.Draft.Output.Collision ==
            BatchCollisionPolicy.Overwrite, "Unconfigured Skip must mean Overwrite");
        Check(ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes("""{"CollisionPolicy":0,"CollisionPolicyConfigured":true}""")).State.Draft.Output.Collision ==
            BatchCollisionPolicy.Skip, "Configured Skip must stay Skip");

        var first = ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes(OldWriter(rich)));
        Check(first.State.Layout == new PreviewLayout(false, 420.5, null) && first.State.Batch == ConverterBatch.Of(rich), "Layout or batch lost");

        // Invalid settings keep a valid layout; a valid layout is not needed for valid settings.
        var invalid = ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes(
            """{"Conversion":{"Quality":0},"PreviewLayout":{"Visible":false,"Width":300,"Height":200}}"""));
        Check(!invalid.Valid && invalid.State == new ConverterState(ConverterRules.Factory, ConverterBatch.Default, new(false, 300, 200)),
            "Invalid settings did not fall back with the valid layout");
        var badLayout = ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes(OldWriter(rich, true, -5)));
        Check(badLayout.Valid && badLayout.State.Draft == first.State.Draft && badLayout.State.Layout == new PreviewLayout(), "Layout error reset settings");
        string outOfRange = OldWriter(rich with { Conversion = rich.Conversion with { Resize = new() { Mode = ImageResizeMode.None, Width = 99999 } } });
        Check(!ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes(outOfRange)).Valid, "Values outside the controls must be invalid as before");
        foreach (string broken in new[] { "{", "[]", "null", """{"Conversion":{"Format":"Jpeg"}}""", """{"OutputMode":9}""" })
            Check(ConverterSettingsStore.ReadLegacy(Encoding.UTF8.GetBytes(broken)) is { Valid: false, State.Draft: var d } && d == ConverterRules.Factory,
                "Broken legacy accepted: " + broken);
    }

    private static void Migration()
    {
        using var root = new Root();
        string json = OldWriter(Rich());
        File.WriteAllText(root.Legacy, json);
        var stamp = File.GetLastWriteTimeUtc(root.Legacy);
        var load = new ConverterSettingsStore(root.Path).Load();
        Check(load is { Kind: ConverterLoadKind.Migrated, Message: null }, "Migration did not complete: " + load.Message);
        Check(File.ReadAllText(root.Legacy) == json && File.GetLastWriteTimeUtc(root.Legacy) == stamp, "Legacy file changed");
        Check(root.Copies.Length == 1 && File.ReadAllText(root.Copies[0]) == json, "Exact copy is missing");
        Check(load.State.Draft == OldEffective(json) && load.State.Layout == new PreviewLayout(false, 420.5, null), "Migrated values differ");
        Check(ConverterSettingsStore.Decode(File.ReadAllBytes(root.Workspace)) == load.State, "Workspace document differs");

        var profiles = Profiles(root.Path);
        var selection = profiles.Inspect();
        var initial = selection.Profiles.Single();
        Check(initial.Name == ConverterRules.InitialProfileName && selection.DefaultId == initial.Id && selection.LastActiveId == initial.Id,
            "Initial profile is not default and active");
        var draft = profiles.BeginDraft(initial.Id);
        Check(draft.Value == load.State.Draft && !draft.IsDirty, "Initial profile differs from the draft");

        var files = root.Files.Select(f => (f, File.ReadAllText(f))).ToArray();
        var again = new ConverterSettingsStore(root.Path).Load();
        Check(again.Kind == ConverterLoadKind.Current && again.State == load.State, "Reload differs");
        Check(root.Files.Select(f => (f, File.ReadAllText(f))).SequenceEqual(files), "Reload wrote files");
    }

    private static void RepeatedMigration()
    {
        using var root = new Root();
        string json = OldWriter(Rich());
        File.WriteAllText(root.Legacy, json);
        var first = new ConverterSettingsStore(root.Path).Load();
        File.Delete(root.Workspace);                               // interrupted before the document was published
        var second = new ConverterSettingsStore(root.Path).Load();
        Check(second.Kind == ConverterLoadKind.Migrated && second.State == first.State, "Repeated migration differs");
        Check(root.Copies.Length == 1 && Profiles(root.Path).Inspect().Profiles.Count == 1, "Repeated migration duplicated copy or profile");

        using var other = new Root();
        File.WriteAllText(other.Legacy, json);
        var library = Profiles(other.Path);
        var own = library.Create(ConverterRules.InitialProfileName, ConverterRules.Factory);
        library.SetDefault(own.Id);
        var migrated = new ConverterSettingsStore(other.Path).Load();
        var selection = Profiles(other.Path).Inspect();
        var added = selection.Profiles.Single(p => p.Id != own.Id);
        Check(added.Name == ConverterRules.InitialProfileName + " 2" && selection.DefaultId == own.Id && selection.LastActiveId == added.Id,
            "Existing profile or user choice was overridden");
        Check(Profiles(other.Path).BeginDraft(added.Id).Value == migrated.State.Draft, "Added profile differs");
    }

    private static void InvalidSources()
    {
        using var root = new Root();
        const string invalid = """{"Conversion":{"Quality":0},"PreviewLayout":{"Visible":false}}""";
        File.WriteAllText(root.Legacy, invalid);
        var load = new ConverterSettingsStore(root.Path).Load();
        Check(load.Kind == ConverterLoadKind.Migrated && load.Message is { } message && message.Contains(root.Copies.Single()),
            "Invalid legacy was not reported with its copy: " + load.Message);
        Check(File.ReadAllText(root.Legacy) == invalid && File.ReadAllText(root.Copies[0]) == invalid, "Invalid legacy changed or copy differs");
        Check(load.State with { ProfileId = null } == new ConverterState(ConverterRules.Factory, ConverterBatch.Default, new(false)), "Invalid legacy did not use defaults");
        var profiles = Profiles(root.Path);
        Check(profiles.Inspect().Profiles is [var factory] && profiles.BeginDraft(factory.Id).Value == ConverterRules.Factory, "Factory profile missing");

        using var damaged = new Root();
        string json = OldWriter(Rich());
        File.WriteAllText(damaged.Legacy, json);
        Directory.CreateDirectory(Path.GetDirectoryName(damaged.Library)!);
        File.WriteAllText(damaged.Library, "{ poškozeno");
        var store = new ConverterSettingsStore(damaged.Path);
        var migrated = store.Load();
        // An unreadable library never lets the initialization complete without its profile (SPB-07C.3).
        Check(store.Profiles is null && migrated.Kind == ConverterLoadKind.Blocked && migrated.Message?.Contains("profil") == true &&
            !File.Exists(damaged.Workspace), "Unreadable library did not hold the migration back: " + migrated.Message);
        Check(File.ReadAllText(damaged.Library) == "{ poškozeno" && migrated.State.Draft == OldEffective(json), "Library changed or values lost");
    }

    private static void Fresh()
    {
        using var root = new Root();
        var store = new ConverterSettingsStore(root.Path);
        var load = store.Load();
        Check(load is { Kind: ConverterLoadKind.Fresh, Message: null } && load.State == ConverterState.Factory, "Fresh load differs");
        Check(root.Files.Length == 0, "Fresh load wrote files");
        var changed = load.State with { Draft = load.State.Draft with { Conversion = load.State.Draft.Conversion with { Quality = 55 } } };
        Check(store.Save(changed, out var saved, out _) && ConverterSettingsStore.Decode(File.ReadAllBytes(root.Workspace)) == saved &&
            saved == changed with { ProfileId = saved.ProfileId } && saved.ProfileId is not null, "First save failed");
        var profiles = Profiles(root.Path);
        Check(profiles.Inspect() is { Profiles: [var factory], DefaultId: var d, LastActiveId: var a } && d == factory.Id && a == factory.Id &&
            factory.Name == ConverterRules.InitialProfileName && profiles.BeginDraft(factory.Id).Value == ConverterRules.Factory &&
            saved.ProfileId == factory.Id,
            "First save did not add the factory profile");
        Check(store.Save(changed with { Layout = new(false) }, out _) && Profiles(root.Path).Inspect().Profiles.Count == 1, "Second save added a profile");
        Check(!Directory.Exists(Path.Combine(root.Path, "migration")), "Fresh install made a migration copy");
    }

    private static void Blocked()
    {
        var valid = ConverterSettingsStore.Encode(ConverterState.Factory);
        string text = Encoding.UTF8.GetString(valid);
        string[] documents =
        [
            "{ poškozeno",
            text.Replace("\"formatVersion\": 2", "\"formatVersion\": 3"),
            text.Replace("\"format\": \"radimhub-imageconverter-workspace\"", "\"format\": \"jiny\""),
            text.Replace("\"batch\":", "\"neznamy\": 1, \"batch\":"),
            text.Replace("\"quality\": 90", "\"quality\": 0"),
            text.Replace("\"quality\": 90", "\"quality\": 90, \"quality\": 91"),
        ];
        foreach (string document in documents)
        {
            using var root = new Root();
            File.WriteAllText(root.Workspace, document);
            File.WriteAllText(root.Legacy, OldWriter(Rich()));
            var store = new ConverterSettingsStore(root.Path);
            var load = store.Load();
            Check(load.Kind == ConverterLoadKind.Blocked && load.Message is not null && store.BlockReason is not null, "Damaged document accepted: " + document);
            Check(!store.Save(ConverterState.Factory, out string? error) && error == store.BlockReason, "Blocked store saved");
            Check(File.ReadAllText(root.Workspace) == document && root.Copies.Length == 0, "Blocked document changed or migrated");
            if (document.Contains("\"formatVersion\": 3")) Check(load.Message!.Contains("novější"), "Newer version not explained");
        }

        foreach (bool delete in new[] { false, true })
        {
            using var root = new Root();
            var store = new ConverterSettingsStore(root.Path);
            store.Load();
            Check(store.Save(ConverterState.Factory with { Layout = new(false) }, out _));
            if (delete) File.Delete(root.Workspace);
            else File.WriteAllText(root.Workspace, "cizí změna");
            Check(!store.Save(ConverterState.Factory, out string? error) && error!.Contains(delete ? "zmizel" : "jiný program"), "Stale write: " + error);
            Check(delete ? !File.Exists(root.Workspace) : File.ReadAllText(root.Workspace) == "cizí změna", "External change was overwritten");
            Check(!store.Save(ConverterState.Factory, out _), "Block was not permanent");
        }

        using (var race = new Root())
        {
            var first = new ConverterSettingsStore(race.Path);
            var second = new ConverterSettingsStore(race.Path);
            first.Load(); second.Load();
            var mine = ConverterState.Factory with { Layout = new(false, 100) };
            Check(first.Save(mine, out _) && !second.Save(ConverterState.Factory with { Layout = new(true, 200) }, out _), "Both first writes succeeded");
            Check(ConverterSettingsStore.Decode(File.ReadAllBytes(race.Workspace)) is { } stored && stored.Layout == mine.Layout &&
                stored.Draft == mine.Draft, "First writer was overwritten");
        }
    }

    private sealed class FakeGate
    {
        internal bool Busy;
        internal int Entered;
        internal int Held;
        internal IDisposable Enter()
        {
            if (Busy) throw new IOException("Brána je obsazená.");
            Entered++; Held++;
            return new Lease(this);
        }
        private sealed class Lease(FakeGate gate) : IDisposable
        {
            public void Dispose() => gate.Held--;
        }
    }

    private static void GateScenarios()
    {
        using var root = new Root();
        var gate = new FakeGate();
        var store = new ConverterSettingsStore(root.Path, gate.Enter);
        store.Load();
        gate.Busy = true;
        Check(!store.Save(ConverterState.Factory with { Layout = new(false) }, out string? error) && error!.Contains("obnov") &&
            store.BlockReason is null && !File.Exists(root.Workspace), "Busy gate must refuse only the current write");
        gate.Busy = false;
        Check(store.Save(ConverterState.Factory with { Layout = new(false) }, out _) && gate.Held == 0, "Write after release failed");
        Check(gate.Entered == 1, "The initial profile and the settings must share one lease");

        // Profile writes take the gate; a busy gate leaves the library unchanged.
        var profiles = Profiles(root.Path, gate.Enter);
        string before = File.ReadAllText(root.Library);
        int entered = gate.Entered;
        var created = profiles.Create("Druhý", ConverterRules.Factory with
        {
            Conversion = ConverterRules.Factory.Conversion with { Quality = 60 }
        });
        profiles.Rename(created.Id, "Třetí"); profiles.SetDefault(created.Id);
        var draft = profiles.BeginDraft(created.Id);
        draft.Value = draft.Value with { Conversion = draft.Value.Conversion with { Quality = 61 } };
        draft.Save();
        profiles.Remove(created.Id);
        Check(gate.Entered - entered == 5 && gate.Held == 0, $"Profile writes took the gate {gate.Entered - entered} times");
        Check(File.ReadAllText(root.Library) != before, "Profile writes did not happen");
        string current = File.ReadAllText(root.Library);
        gate.Busy = true;
        bool refused = false;
        try { profiles.Create("Čtvrtý", ConverterRules.Factory with { Output = ConverterRules.Factory.Output with { Subfolder = "Jiné" } }); }
        catch (IOException) { refused = true; }
        Check(refused && File.ReadAllText(root.Library) == current && profiles.Inspect().Profiles.Count == 1, "Busy gate changed the library");

        // A migration waiting for the gate writes nothing, not even the copy, and runs once the gate is free.
        using var waiting = new Root();
        string json = OldWriter(Rich());
        File.WriteAllText(waiting.Legacy, json);
        var blocked = new ConverterSettingsStore(waiting.Path, gate.Enter).Load();
        Check(blocked.Kind == ConverterLoadKind.Blocked && !File.Exists(waiting.Workspace) && !File.Exists(waiting.Library) && waiting.Copies.Length == 0 &&
            File.ReadAllText(waiting.Legacy) == json, "Migration wrote while the gate was busy");
        Check(blocked.State.Draft == OldEffective(json), "Values were not available while migration waited");
        gate.Busy = false;
        Check(new ConverterSettingsStore(waiting.Path, gate.Enter).Load().Kind == ConverterLoadKind.Migrated && gate.Held == 0,
            "Migration did not run after the gate was released");
    }

    private static void Module()
    {
        using var root = new Root();
        using var tasks = new TaskService();
        string json = OldWriter(Rich(@"C:\Výstup"));
        File.WriteAllText(root.Legacy, json);
        var expected = OldEffective(json).ToSettings(ConverterBatch.Default);
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.Settings == view.Store.Profiles!.BeginDraft(view.Store.Profiles.Inspect().LastActiveId!.Value).Value.ToSettings(ConverterBatch.Default) with
            {
                OutputDirectory = view.Settings.OutputDirectory
            }, "Workspace and initial profile differ");
            Check(ConverterProfile.From(view.Settings with { OutputDirectory = expected.OutputDirectory }) == ConverterProfile.From(expected) &&
                view.Settings.Conversion.JpegProgressive, "Module did not load the migrated values");
            byte[] workspace = File.ReadAllBytes(root.Workspace);
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
            Check(File.ReadAllBytes(root.Workspace).AsSpan().SequenceEqual(workspace), "Unchanged settings were rewritten");
        }
        string library = File.ReadAllText(root.Library);
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            view.Controls.Find("Quality", true).OfType<TrackBar>().Single().Value = 55;
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
            Check(ConverterSettingsStore.Decode(File.ReadAllBytes(root.Workspace)).Draft.Conversion.Quality == 55, "Autosave lost the change");
        }
        Check(File.ReadAllText(root.Library) == library && File.ReadAllText(root.Legacy) == json, "Autosave changed the profile or legacy file");
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(root.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.Settings.Conversion.Quality == 55 && view.Settings.Conversion.Format == expected.Conversion.Format, "Reopen differs");
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        // A blocked document keeps the module usable without writing.
        using var damaged = new Root();
        File.WriteAllText(damaged.Workspace, "{ poškozeno");
        using (var module = new ImageConverterModule())
        {
            module.Initialize(new(damaged.Path, tasks, CancellationToken.None));
            var view = (ConverterWorkspace)module.Screen;
            Check(view.Controls.Find("WorkspaceStatus", true).Single().Text.Contains(ConverterSettingsStore.FileName), "Block reason not shown");
            view.Controls.Find("Quality", true).OfType<TrackBar>().Single().Value = 40;
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        Check(File.ReadAllText(damaged.Workspace) == "{ poškozeno", "Blocked document was overwritten");
    }
}
