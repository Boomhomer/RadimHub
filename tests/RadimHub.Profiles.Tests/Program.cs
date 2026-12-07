using System.Text;
using System.Text.Json.Nodes;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;
using RadimHub.Storage;

internal sealed record ModelSettings(int Quality, string[] Labels);

internal static class Program
{
    private static readonly ProfileFamily<ModelSettings> Family = ModelFamily("Model", "export");

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is not [var workDirectory] || !Directory.Exists(workDirectory))
        {
            Console.Error.WriteLine("Provide an existing test work directory.");
            return 2;
        }

        (string Name, Action<string> Run)[] tests =
        [
            ("CRUD, duplication and stable IDs", Crud),
            ("Unicode normalization and case-insensitive name conflicts", Names),
            ("Default and last-active selection, deletion and reload", Selection),
            ("Family and payload isolation", Isolation),
            ("Draft isolation, dirty detection, discard and explicit save", Drafts),
            ("Individual JSON round-trip and explicit import conflict resolution", Exchange),
            ("Validation of untrusted import JSON", InvalidImport),
            ("Corrupt or unsupported library cannot be replaced", InvalidLibrary),
            ("Successful writes persist and reload with stable payloads", Persistence),
            ("Concurrent instances reject stale writes without losing updates", Concurrent),
            ("Stale drafts cannot overwrite reloaded data", StaleDraft),
            ("Write failure preserves original data and dirty draft", WriteFailure),
            ("Image Converter option types work with module-owned validation", ImageConverterOptions),
            ("IC-B older payload versions upgrade once with a verified copy; newer and conflicting writes are refused", Upgrade)
        ];
        int failures = 0;
        foreach (var test in tests)
        {
            string root = Path.Combine(workDirectory, "profiles-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                test.Run(root);
                Console.WriteLine("PASS: " + test.Name);
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine($"FAIL: {test.Name}\n{error}");
            }
            finally { Directory.Delete(root, recursive: true); }
        }
        Console.WriteLine($"RESULT: {tests.Length - failures} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private static ProfileFamily<ModelSettings> ModelFamily(string component, string kind, int version = 1) =>
        new(component, kind, version, settings =>
        {
            if (settings.Quality is < 1 or > 100 || settings.Labels is null)
                throw new InvalidDataException("Invalid model options.");
        });

    private static ModelSettings Model(int quality = 80) => new(quality, ["some label"]);
    private static ProfileStore<ModelSettings> Open(string root) => new(root, Family);

    private static void Crud(string root)
    {
        var store = Open(root);
        Check(store.Inspect().Profiles.Count == 0 && !File.Exists(store.FilePath));
        var created = store.Create("One", Model());
        Check(created.Id != Guid.Empty && created.PayloadVersion == 1);
        Equal(created.Id, store.Rename(created.Id, "Renamed").Id);
        var copy = store.Duplicate(created.Id, "Copy");
        Check(copy.Id != created.Id);
        Equal(80, store.BeginDraft(copy.Id).Value.Quality);
        store.Remove(created.Id);
        Equal(copy, store.Inspect().Profiles.Single());
        Throws<KeyNotFoundException>(() => store.BeginDraft(created.Id));
    }

    private static void Names(string root)
    {
        var store = Open(root);
        var created = store.Create("  Pr\u030Cehled  ", Model());
        Equal("Přehled", created.Name);
        Conflict(ProfileConflict.Name, () => store.Create("PŘEHLED", Model()));
        Conflict(ProfileConflict.Name, () => store.Duplicate(created.Id, "Přehled"));
        var other = store.Create("Other", Model());
        Conflict(ProfileConflict.Name, () => store.Rename(other.Id, " přehled "));
        Equal("PŘEHLED", store.Rename(created.Id, "PŘEHLED").Name);
        Throws<InvalidDataException>(() => store.Create("   ", Model()));
        Throws<InvalidDataException>(() => store.Create("a\u0000b", Model()));
    }

    private static void Selection(string root)
    {
        var store = Open(root);
        Guid first = store.Create("First", Model()).Id;
        Guid second = store.Create("Second", Model()).Id;
        Equal<Guid?>(null, store.Inspect().PreferredId);
        store.SetDefault(first);
        Equal<Guid?>(first, store.Inspect().PreferredId);
        store.SetLastActive(second);
        var loaded = Open(root);
        Equal<Guid?>(first, loaded.Inspect().DefaultId);
        Equal<Guid?>(second, loaded.Inspect().PreferredId);
        loaded.Remove(second);
        Equal<Guid?>(null, loaded.Inspect().LastActiveId);
        Equal<Guid?>(first, loaded.Inspect().PreferredId);
        loaded.SetLastActive(first);
        loaded.Remove(first);
        var cleared = Open(root).Inspect();
        Check(cleared.DefaultId is null && cleared.LastActiveId is null && cleared.PreferredId is null);
        Throws<KeyNotFoundException>(() => loaded.SetLastActive(second));
    }

    private static void Isolation(string root)
    {
        var one = Open(root);
        var otherKind = new ProfileStore<ModelSettings>(root, ModelFamily("Model", "import"));
        var otherComponent = new ProfileStore<ModelSettings>(root, ModelFamily("Other", "export"));
        var created = one.Create("Name", Model());
        byte[] export = one.Export(created.Id);
        Throws<InvalidDataException>(() => otherKind.Import(export));
        Throws<InvalidDataException>(() => otherComponent.Import(export));
        otherKind.Create("Name", Model(30));
        otherComponent.Create("Name", Model(40));
        Equal(80, Open(root).BeginDraft(created.Id).Value.Quality);
        Throws<InvalidDataException>(() => new ProfileStore<ModelSettings>(root, ModelFamily("MODEL", "EXPORT", 2)));
        Throws<ArgumentException>(() => ModelFamily("../other", "export"));
    }

    private static void Drafts(string root)
    {
        var store = Open(root);
        var original = Model();
        Guid id = store.Create("Draft", original).Id;
        original.Labels[0] = "Input mutated outside the store";
        var draft = store.BeginDraft(id);
        Check(!draft.IsDirty);
        draft.Value.Labels[0] = "Edited";
        Check(draft.IsDirty);
        Equal("some label", store.BeginDraft(id).Value.Labels[0]);
        draft.Discard();
        Check(!draft.IsDirty);
        draft.Value = Model(0);
        Check(draft.IsDirty);
        Throws<InvalidDataException>(draft.Save);
        draft.Value = new(50, ["Edited"]);
        draft.Save();
        Check(!draft.IsDirty);
        Equal("Edited", Open(root).BeginDraft(id).Value.Labels[0]);
    }

    private static void Exchange(string root)
    {
        var source = Open(Path.Combine(root, "source"));
        var profile = source.Create("Original", Model(42));
        byte[] bytes = source.Export(profile.Id);
        var target = Open(Path.Combine(root, "target"));
        Equal(profile, target.Import(bytes));
        Equal(42, Open(Path.Combine(root, "target")).BeginDraft(profile.Id).Value.Quality);
        Check(bytes.AsSpan().SequenceEqual(target.Export(profile.Id)));
        Conflict(ProfileConflict.Id, () => target.Import(bytes));
        Conflict(ProfileConflict.Name, () => target.Import(bytes, ProfileImportMode.Copy));
        var copy = target.Import(bytes, ProfileImportMode.Copy, "Copy");
        Check(copy.Id != profile.Id);
        var unavailable = Open(Path.Combine(root, "unavailable"));
        Conflict(ProfileConflict.Id, () => unavailable.Import(bytes, ProfileImportMode.ReplaceById));
        target.SetDefault(profile.Id);
        source.Rename(profile.Id, "Updated");
        var draft = source.BeginDraft(profile.Id);
        draft.Value = Model(65);
        draft.Save();
        target.Create("Updated", Model());
        Conflict(ProfileConflict.Name, () => target.Import(source.Export(profile.Id), ProfileImportMode.ReplaceById));
        Equal(profile.Id, target.Import(source.Export(profile.Id), ProfileImportMode.ReplaceById, "Accepted").Id);
        Equal<Guid?>(profile.Id, target.Inspect().DefaultId);
        Equal(65, target.BeginDraft(profile.Id).Value.Quality);
    }

    private static void InvalidImport(string root)
    {
        var source = Open(Path.Combine(root, "source"));
        string json = Encoding.UTF8.GetString(source.Export(source.Create("One", Model()).Id));
        var target = Open(Path.Combine(root, "target"));
        foreach (string invalid in new[]
        {
            "{", "null", json.Replace("\"formatVersion\": 1", "\"formatVersion\": 2"),
            json.Replace("\"payloadVersion\": 1", "\"payloadVersion\": 2"),
            json.Replace("\"quality\": 80", "\"quality\": 0"),
            json.Replace("\"quality\": 80", "\"quality\": 80, \"quality\": 70"),
            json.Replace("\"quality\": 80", "\"quality\": 80, \"unsupported\": 70"),
            json.Replace("\"quality\": 80,", ""),
            json.Replace("\"profile\": {", "\"profile\": null, \"profile\": {")
        })
            Throws<InvalidDataException>(() => target.Import(Encoding.UTF8.GetBytes(invalid)));
        Check(!File.Exists(target.FilePath));
    }

    private static void InvalidLibrary(string root)
    {
        var store = Open(root);
        Guid id = store.Create("One", Model()).Id;
        string json = File.ReadAllText(store.FilePath);
        foreach (string invalid in new[]
        {
            "{", json.Replace("\"formatVersion\": 1", "\"formatVersion\": 9"),
            json.Replace("\"defaultId\": null", $"\"defaultId\": \"{Guid.NewGuid()}\"")
        })
        {
            File.WriteAllText(store.FilePath, invalid);
            Throws<InvalidDataException>(() => Open(root));
            Throws<InvalidDataException>(store.Reload);
            Throws<InvalidOperationException>(() => store.Rename(id, "Unsafe"));
            Equal(invalid, File.ReadAllText(store.FilePath));
        }
    }

    private static void Persistence(string root)
    {
        var store = Open(root);
        var created = store.Create("One", Model(25));
        store.SetDefault(created.Id);
        store.SetLastActive(created.Id);
        var restarted = Open(root);
        Equal(created, restarted.Inspect().Profiles.Single());
        Equal(25, restarted.BeginDraft(created.Id).Value.Quality);
        Equal<Guid?>(created.Id, restarted.Inspect().LastActiveId);
        Equal<Guid?>(created.Id, restarted.Inspect().DefaultId);
    }

    private static void Concurrent(string root)
    {
        var first = Open(root);
        var other = Open(root);
        Guid original = first.Create("Original", Model()).Id;
        Throws<DocumentChangedException>(() => other.Create("First stale", Model()));
        other.Reload();
        first.Rename(original, "Latest");
        Throws<DocumentChangedException>(() => other.SetDefault(original));
        other.Reload();
        other.SetDefault(original);
        var loaded = Open(root).Inspect();
        Equal("Latest", loaded.Profiles.Single().Name);
        Equal<Guid?>(original, loaded.DefaultId);

        first.Reload();
        using var start = new Barrier(2);
        bool Rename(ProfileStore<ModelSettings> client, string name)
        {
            Check(start.SignalAndWait(TimeSpan.FromSeconds(10)));
            try { client.Rename(original, name); return true; }
            catch (IOException) { return false; }
        }

        bool firstWon = false, otherWon = false;
        Parallel.Invoke(() => firstWon = Rename(first, "Left"), () => otherWon = Rename(other, "Right"));
        Check(firstWon != otherWon);
        Equal(firstWon ? "Left" : "Right", Open(root).Inspect().Profiles.Single().Name);
    }

    private static void StaleDraft(string root)
    {
        var first = Open(root);
        Guid id = first.Create("Original", Model()).Id;
        var stale = first.BeginDraft(id);
        stale.Value = Model(42);
        var second = Open(root);
        var newer = second.BeginDraft(id);
        newer.Value = Model(61);
        newer.Save();
        Throws<DocumentChangedException>(stale.Save);
        first.Reload();
        Conflict(ProfileConflict.DraftChanged, stale.Save);
        Check(stale.IsDirty);
        Equal(61, Open(root).BeginDraft(id).Value.Quality);
        first.Remove(id);
        Conflict(ProfileConflict.DraftChanged, stale.Save);
    }

    private static void WriteFailure(string root)
    {
        var store = Open(root);
        Guid id = store.Create("Original", Model()).Id;
        byte[] original = File.ReadAllBytes(store.FilePath);
        var draft = store.BeginDraft(id);
        draft.Value = Model(49);
        using (var locked = File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Throws<UnauthorizedAccessException>(draft.Save);
            Check(draft.IsDirty);
            Equal(80, store.BeginDraft(id).Value.Quality);
            Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(store.FilePath)));
        }
        Check(!Directory.EnumerateFiles(Path.GetDirectoryName(store.FilePath)!, "*.tmp").Any());
        draft.Save();
        Equal(49, Open(root).BeginDraft(id).Value.Quality);
    }

    /// <summary>Version 2 of the model family renames quality to a percentage label; version 1 is read through the upgrade.</summary>
    private static ProfileFamily<ModelSettings> UpgradingFamily() => new("Model", "export", 2, settings =>
        {
            if (settings.Quality is < 1 or > 100 || settings.Labels is null) throw new InvalidDataException("Invalid model options.");
        }, 1, (version, payload) =>
        {
            Equal(1, version);
            var node = JsonNode.Parse(payload.GetRawText())!.AsObject();
            node["labels"] = new JsonArray([.. node["labels"]!.AsArray().Select(label => (JsonNode?)("v1:" + label!.GetValue<string>())).ToArray()]);
            return System.Text.Json.JsonSerializer.SerializeToElement(node);
        });

    private static void Upgrade(string root)
    {
        Throws<ArgumentOutOfRangeException>(() => new ProfileFamily<ModelSettings>("Model", "export", 1, _ => { }, 2, (_, p) => p));
        Throws<ArgumentNullException>(() => new ProfileFamily<ModelSettings>("Model", "export", 2, _ => { }, 1, null));
        var store = Open(root);
        Guid id = store.Create("One", Model(30)).Id;
        store.SetDefault(id);
        byte[] original = File.ReadAllBytes(store.FilePath);

        // Reading upgrades in memory only; nothing is written until a write or CompleteUpgrade.
        var upgraded = new ProfileStore<ModelSettings>(root, UpgradingFamily());
        Check(upgraded.UpgradePending && upgraded.Inspect().Profiles.Single().PayloadVersion == 2);
        Equal("v1:some label", upgraded.BeginDraft(id).Value.Labels.Single());
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(store.FilePath)) && !Directory.Exists(upgraded.MigrationDirectory));

        // A concurrent change is refused before any copy is made; the other writer's data stays.
        store.Rename(id, "Renamed elsewhere");
        byte[] concurrent = File.ReadAllBytes(store.FilePath);
        Throws<DocumentChangedException>(upgraded.CompleteUpgrade);
        Check(concurrent.AsSpan().SequenceEqual(File.ReadAllBytes(store.FilePath)) && !Directory.Exists(upgraded.MigrationDirectory));

        // An interrupted upgrade (copy kept, original still there) is simply repeated.
        upgraded.Reload();
        Directory.CreateDirectory(upgraded.MigrationDirectory);
        File.WriteAllBytes(Path.Combine(upgraded.MigrationDirectory, "kind-export.json.interrupted.pre-migration"), concurrent);
        upgraded.CompleteUpgrade();
        Check(!upgraded.UpgradePending && upgraded.UpgradeCopy is { } copy && File.Exists(copy));
        Check(concurrent.AsSpan().SequenceEqual(File.ReadAllBytes(upgraded.UpgradeCopy!)));
        string written = File.ReadAllText(store.FilePath);
        Check(written.Contains("\"payloadVersion\": 2") && written.Contains("v1:some label") && !written.Contains("\"payloadVersion\": 1"));
        var reopened = new ProfileStore<ModelSettings>(root, UpgradingFamily());
        Check(!reopened.UpgradePending && reopened.Inspect().DefaultId == id && reopened.Inspect().Profiles.Single().Name == "Renamed elsewhere");
        reopened.CompleteUpgrade();
        Equal(2, Directory.GetFiles(upgraded.MigrationDirectory).Length);

        // The previous family (an older build) refuses the upgraded library and leaves it unchanged.
        var older = Throws<InvalidDataException>(() => Open(root));
        Check(older.Message.Contains("novější"));
        Equal(written, File.ReadAllText(store.FilePath));

        // Import of a version 1 export file is upgraded as well; an export is always the current version.
        var source = Path.Combine(root, "source"); Directory.CreateDirectory(source);
        var v1 = new ProfileStore<ModelSettings>(source, Family);
        byte[] exported = v1.Export(v1.Create("Exported", Model(40)).Id);
        var imported = reopened.Import(exported);
        Equal(2, imported.PayloadVersion);
        Equal("v1:some label", reopened.BeginDraft(imported.Id).Value.Labels.Single());
        Check(Encoding.UTF8.GetString(reopened.Export(imported.Id)).Contains("\"payloadVersion\": 2"));
        Throws<InvalidDataException>(() => v1.Import(reopened.Export(imported.Id)));

        // A version below the minimum is refused, never guessed.
        File.WriteAllText(v1.FilePath, File.ReadAllText(v1.FilePath).Replace("\"payloadVersion\": 1", "\"payloadVersion\": 0"));
        Throws<InvalidDataException>(() => new ProfileStore<ModelSettings>(source, UpgradingFamily()));
    }

    private static void ImageConverterOptions(string root)
    {
        var validation = new ImageProcessor();
        var family = new ProfileFamily<ImageBatchSettings>("ImageConverter", "conversion", 1, settings =>
        {
            if (settings.Conversion is not { Resize: not null, WhiteBorderTrim: not null } ||
                validation.ValidateOptions(settings.Conversion) is not null ||
                !Enum.IsDefined(settings.OutputMode) || !Enum.IsDefined(settings.CollisionPolicy) ||
                !ImageBatchSettings.ValidSubfolder(settings.SubfolderName))
                throw new InvalidDataException("Invalid Image Converter settings.");
        });
        var source = new ProfileStore<ImageBatchSettings>(Path.Combine(root, "source"), family);
        var settings = new ImageBatchSettings
        {
            OutputMode = BatchOutputMode.PreserveDirectoryTree,
            OutputDirectory = Path.Combine(root, "images"),
            RememberTree = true,
            CollisionPolicy = BatchCollisionPolicy.Number,
            Conversion = ImageConversionPresets.ProductPhoto with
            {
                JpegBackground = new(8, 24, 55),
                Resize = new() { Mode = ImageResizeMode.Pad, Width = 800, Height = 600, PaddingColor = new(163, 128, 46) }
            }
        };
        var saved = source.Create("Products", settings);
        var target = new ProfileStore<ImageBatchSettings>(Path.Combine(root, "target"), family);
        Equal(saved, target.Import(source.Export(saved.Id)));
        Equal(settings, target.BeginDraft(saved.Id).Value);
        var invalid = JsonNode.Parse(source.Export(saved.Id))!;
        invalid["profile"]!["payload"]!["conversion"]!["quality"] = 0;
        Throws<InvalidDataException>(() => target.Import(Encoding.UTF8.GetBytes(invalid.ToJsonString())));
    }

    private static void Conflict(ProfileConflict conflict, Action action) =>
        Equal(conflict, Throws<ProfileConflictException>(action).Conflict);

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Assertion failed.");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
