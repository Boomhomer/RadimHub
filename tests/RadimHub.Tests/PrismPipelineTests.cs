using System.Collections.Immutable;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Profiles;
using RadimHub.Restore;
using static ImageWorkspaceTests;

/// <summary>
/// IC-B B3: orderable editing steps in Prism – the profile and workspace model version 2, the one-way upgrade of
/// version 1 with verified copies, restore of version 1 backups, the step editor and a batch with a custom order.
/// </summary>
internal static class PrismPipelineTests
{
    private static readonly List<object> Evidence = [];

    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-B B3 profile v2: the default order stays the fixed options, another order round-trips as steps", Model);
        run("IC-B B3 profile v2: unknown, incomplete, duplicate and too many steps are refused", InvalidModel);
        run("IC-B B3 upgrade: workspace and library v1 become v2 once, with exact copies and the same engine settings", Upgrade);
        run("IC-B B3 upgrade: a failed upgrade keeps the originals and blocks writing until it succeeds", FailedUpgrade);
        run("IC-B5 P3-01 workspace upgrade: failures before, at and after the atomic write and concurrent changes", WorkspaceUpgradePhases);
        run("IC-B5 P3-01 library upgrade: failures after the atomic write and concurrent changes", LibraryUpgradePhases);
        run("IC-B B3 backup: payload v2 with steps, version 1 backups still restore", Backup);
        run("IC-B B3 editor: buttons, keys, drag and drop, repetition, limits, reset and cancel", Editor);
        run("IC-B B3 batch: a profile with a custom order converts with that order without the Prism screen", Batch);
        if (screenshots is not null) run("IC-B B3 editor captures in both themes", () => Screenshots(screenshots));
        Directory.CreateDirectory("TestResults/prism-pipeline");
        File.WriteAllText("TestResults/prism-pipeline/evidence.json", JsonSerializer.Serialize(Evidence, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private sealed class Root : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RadimHub-ICB3-" + Guid.NewGuid().ToString("N"));
        internal Root() => Directory.CreateDirectory(Path);
        internal string Workspace => System.IO.Path.Combine(Path, ConverterSettingsStore.FileName);
        internal string Library => System.IO.Path.Combine(Path, "profiles", "component-imageconverter", "kind-conversion.json");
        internal string WorkspaceCopies => System.IO.Path.Combine(Path, ConverterSettingsStore.MigrationDirectoryName);
        internal string LibraryCopies => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Library)!, "migration");
        internal static string[] In(string directory) => Directory.Exists(directory) ? Directory.GetFiles(directory) : [];
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
    }

    private static ImageBatchSettings Rich => new()
    {
        Conversion = new()
        {
            Format = ImageFileFormat.Png, PngCompression = 7,
            Resize = new() { Mode = ImageResizeMode.Fit, Width = 300, Height = 200, AllowUpscale = true },
            WhiteBorderTrim = new() { Enabled = true, Threshold = 240, Padding = 3 }
        },
        OutputMode = BatchOutputMode.ConvertedBesideSource, SubfolderName = "Hotovo", CollisionPolicy = BatchCollisionPolicy.Number
    };

    private static ImageEditPipeline Custom => new([
        new ResizeOperation(Guid.Parse("00000000-0000-0000-0000-00000000a001"), new() { Mode = ImageResizeMode.Pad, Width = 400, Height = 400 }),
        new WhiteBorderTrimOperation(Guid.Parse("00000000-0000-0000-0000-00000000a002"), threshold: 240, padding: 0),
        new ResizeOperation(Guid.Parse("00000000-0000-0000-0000-00000000a003"), new() { Mode = ImageResizeMode.Percentage, Percent = 50 }, enabled: false)]);

    private static ImageBatchSettings Reordered => Rich with
    {
        Conversion = Rich.Conversion with { Resize = new(), WhiteBorderTrim = new() }, Pipeline = Custom
    };

    /// <summary>The payload as Prism wrote it before IC-B: one trim and one resize inside the conversion.</summary>
    private static JsonObject ToV1(ConverterProfile profile)
    {
        Check(ConverterRules.IsDefaultOrder(profile.Pipeline()), "Version 1 can hold only the default order");
        var node = JsonSerializer.SerializeToNode(profile, ConverterSettingsStore.Wire)!.AsObject();
        var operations = node["operations"]!.AsArray();
        node.Remove("operations");
        var conversion = node["conversion"]!.AsObject();
        var trim = operations[0]!["trim"]!.AsObject();
        conversion["resize"] = operations[1]!["resize"]!.DeepClone();
        conversion["trim"] = new JsonObject
        {
            ["enabled"] = operations[0]!["enabled"]!.DeepClone(), ["threshold"] = trim["threshold"]!.DeepClone(), ["padding"] = trim["padding"]!.DeepClone()
        };
        return node;
    }

    private static void Model()
    {
        var plain = ConverterProfile.From(Rich);
        Check(plain.Operations.Length == 2 && ConverterRules.IsDefaultOrder(plain.Pipeline()), "Fixed options did not become the default order");
        var back = plain.ToSettings(ConverterBatch.Default);
        Check(back.Pipeline is null && back.Conversion.Resize == Rich.Conversion.Resize && back.Conversion.WhiteBorderTrim == Rich.Conversion.WhiteBorderTrim,
            "The default order is not passed as the fixed options");
        Check(ConverterRules.Factory.ToSettings(ConverterBatch.Default).Pipeline is null);

        var custom = ConverterProfile.From(Reordered);
        ConverterRules.ValidateProfile(custom);
        var settings = custom.ToSettings(ConverterBatch.Default);
        Check(settings.Pipeline is { } pipeline && pipeline.Equals(Custom) && settings.Conversion.Resize.Mode == ImageResizeMode.None &&
            !settings.Conversion.WhiteBorderTrim.Enabled, "Custom order lost");
        Check(ConverterProfile.From(settings) == custom && ConverterRules.Effective(settings) == custom, "Custom order does not round-trip");
        Check(custom != plain && custom.GetHashCode() == ConverterProfile.From(Reordered).GetHashCode());

        // Library and workspace keep the steps exactly.
        using var root = new Root();
        var library = new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family);
        var created = library.Create("Vlastní pořadí", custom);
        Check(created.PayloadVersion == 2 && new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family).BeginDraft(created.Id).Value == custom);
        string text = File.ReadAllText(root.Library);
        Check(text.Contains("\"payloadVersion\": 2") && text.Contains("\"type\": \"whiteBorderTrim\"") && text.Contains("\"type\": \"resize\""));
        var state = ConverterState.Factory with { Draft = custom, ProfileId = created.Id };
        var store = new ConverterSettingsStore(root.Path);
        store.Load();
        Check(store.Save(state, out string? error), error ?? "");
        Check(new ConverterSettingsStore(root.Path).Load() is { Kind: ConverterLoadKind.Current } load && load.State == state);
        Check(File.ReadAllText(root.Workspace).Contains("\"formatVersion\": 2"));

        // The central library describes another order step by step, the default order as before.
        string summary = ImageConverterServices.Summary(custom);
        Check(summary.Contains("Úpravy: doplnit do 400 × 400 px → ořez bílých okrajů (práh 240, okraj 0 px) → 50 % (vypnuto)"), summary);
        Check(ImageConverterServices.Summary(plain).Contains("Rozměry: vměstnat do 300 × 200 px · ořez bílých okrajů"));
        Evidence.Add(new { test = "icb-b3-model", summary, profile = text.Length });
    }

    private static void InvalidModel()
    {
        var custom = ConverterProfile.From(Reordered);
        var resize = custom.Operations[0];
        ConverterProfile With(params ConverterOperation[] operations) => custom with { Operations = [.. operations] };
        var cases = new (string Name, ConverterProfile Profile)[]
        {
            ("unknown type", With(resize with { Type = "blur" })),
            ("resize without parameters", With(resize with { Resize = null })),
            ("trim parameters on resize", With(resize with { Trim = new(250, 2) })),
            ("duplicate ID", With(resize, resize)),
            ("empty ID", With(resize with { Id = Guid.Empty })),
            ("too many", With([.. Enumerable.Range(0, ImageEditPipeline.MaxOperations + 1).Select(_ => resize with { Id = Guid.NewGuid() })])),
            ("range", With(resize with { Resize = resize.Resize! with { Width = 0 } })),
            ("missing list", custom with { Operations = default }),
        };
        foreach (var (name, profile) in cases)
            Check(Throws<InvalidDataException>(() => ConverterRules.ValidateProfile(profile)).Message.Contains("Prism"), "Accepted: " + name);
        // No steps at all is a valid choice: no editing.
        ConverterRules.ValidateProfile(With());
        Check(With().ToSettings(ConverterBatch.Default).Pipeline is { Operations.IsEmpty: true });
        // Stored JSON with an unknown step type is refused when the library is read.
        using var root = new Root();
        var library = new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family);
        library.Create("Vlastní", custom);
        string text = File.ReadAllText(root.Library);
        File.WriteAllText(root.Library, text.Replace("\"type\": \"whiteBorderTrim\"", "\"type\": \"sharpen\""));
        Throws<InvalidDataException>(() => new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family));
    }

    /// <summary>A library and a workspace exactly as written before IC-B.</summary>
    private static (byte[] Workspace, byte[] Library, ConverterState State, Guid Profile) WriteV1(Root root)
    {
        var draft = ConverterProfile.From(Rich);
        var profile = Guid.NewGuid();
        var state = new ConverterState(draft, ConverterBatch.Default, new(true, 600, 400), profile);
        var workspace = JsonNode.Parse(ConverterSettingsStore.Encode(state))!.AsObject();
        workspace["formatVersion"] = 1;
        workspace["draft"] = ToV1(draft);
        var library = new JsonObject
        {
            ["format"] = "radimhub-profile-library", ["formatVersion"] = 1, ["componentId"] = "imageconverter", ["profileKind"] = "conversion",
            ["profiles"] = new JsonArray(
                new JsonObject { ["id"] = profile.ToString(), ["name"] = "Fotky", ["payloadVersion"] = 1, ["payload"] = ToV1(draft) },
                new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["name"] = "Výchozí", ["payloadVersion"] = 1, ["payload"] = ToV1(ConverterRules.Factory) }),
            ["defaultId"] = profile.ToString(), ["lastActiveId"] = profile.ToString()
        };
        var indented = new JsonSerializerOptions { WriteIndented = true };
        byte[] workspaceBytes = Encoding.UTF8.GetBytes(workspace.ToJsonString(indented));
        byte[] libraryBytes = Encoding.UTF8.GetBytes(library.ToJsonString(indented));
        File.WriteAllBytes(root.Workspace, workspaceBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(root.Library)!);
        File.WriteAllBytes(root.Library, libraryBytes);
        return (workspaceBytes, libraryBytes, state, profile);
    }

    private static void Upgrade()
    {
        using var root = new Root();
        var (workspace, library, state, profile) = WriteV1(root);
        var store = new ConverterSettingsStore(root.Path);
        var load = store.Load();
        Check(load.Kind == ConverterLoadKind.Current && store.BlockReason is null && load.Message!.Contains("převedeno"), load.Message ?? "");
        Check(load.State == state, "Upgraded workspace differs");
        // The engine gets exactly the settings of version 1: same fixed options, no pipeline.
        var settings = load.State.ToSettings();
        Check(settings.Pipeline is null && settings.Conversion == Rich.Conversion with { } && settings.Conversion.Resize == Rich.Conversion.Resize &&
            settings.Conversion.WhiteBorderTrim == Rich.Conversion.WhiteBorderTrim, "Engine settings changed by the upgrade");
        Check(File.ReadAllText(root.Workspace).Contains("\"formatVersion\": 2") && File.ReadAllText(root.Library).Contains("\"payloadVersion\": 2") &&
            !File.ReadAllText(root.Library).Contains("\"payloadVersion\": 1"));
        var workspaceCopy = Root.In(root.WorkspaceCopies).Single();
        var libraryCopy = Root.In(root.LibraryCopies).Single();
        Check(File.ReadAllBytes(workspaceCopy).AsSpan().SequenceEqual(workspace) && File.ReadAllBytes(libraryCopy).AsSpan().SequenceEqual(library),
            "Copies are not exact");
        var profiles = new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family);
        Check(profiles.BeginDraft(profile).Value == state.Draft && profiles.Inspect().DefaultId == profile && !profiles.UpgradePending);
        Check(profiles.Inspect().Profiles.Single(p => p.Name == "Výchozí") is { } factory && profiles.BeginDraft(factory.Id).Value == ConverterRules.Factory);

        // Done once: a second start neither copies nor writes again.
        byte[] upgradedWorkspace = File.ReadAllBytes(root.Workspace), upgradedLibrary = File.ReadAllBytes(root.Library);
        var again = new ConverterSettingsStore(root.Path).Load();
        Check(again.Kind == ConverterLoadKind.Current && again.Message is null && Root.In(root.WorkspaceCopies).Length == 1 && Root.In(root.LibraryCopies).Length == 1);
        Check(File.ReadAllBytes(root.Workspace).AsSpan().SequenceEqual(upgradedWorkspace) && File.ReadAllBytes(root.Library).AsSpan().SequenceEqual(upgradedLibrary));

        // An older build cannot read the result and does not change it (a documented one-way upgrade).
        var older = new ProfileFamily<ConverterProfile>("ImageConverter", "conversion", 1, _ => { });
        Check(Throws<InvalidDataException>(() => new ProfileStore<ConverterProfile>(root.Path, older)).Message.Contains("novější"));

        // Restoring the copies gives back the exact version 1 files (manual downgrade path).
        File.Copy(workspaceCopy, Path.Combine(root.Path, "restored-workspace.json"));
        Check(File.ReadAllBytes(Path.Combine(root.Path, "restored-workspace.json")).AsSpan().SequenceEqual(workspace));
        Evidence.Add(new { test = "icb-b3-upgrade", workspaceCopy = Path.GetFileName(workspaceCopy), libraryCopy = Path.GetFileName(libraryCopy) });
    }

    private static void FailedUpgrade()
    {
        using var root = new Root();
        var (workspace, library, state, _) = WriteV1(root);
        // The copy cannot be written: a file stands where the migration folder should be.
        File.WriteAllText(root.WorkspaceCopies, "blocker");
        var store = new ConverterSettingsStore(root.Path);
        var load = store.Load();
        Check(load.Kind == ConverterLoadKind.Blocked && store.BlockReason!.Contains("původní soubor zůstal beze změny"), load.Message ?? "");
        Check(load.State == state, "The blocked session does not show the upgraded settings");
        Check(!store.Save(state, out _) && File.ReadAllBytes(root.Workspace).AsSpan().SequenceEqual(workspace), "Original workspace changed");
        Check(File.ReadAllBytes(root.Library).AsSpan().SequenceEqual(library), "Library changed although the workspace was not upgraded");

        // The library copy cannot be written either: the workspace upgrades, the library stays version 1 and is read upgraded.
        File.Delete(root.WorkspaceCopies);
        File.WriteAllText(root.LibraryCopies, "blocker");
        var second = new ConverterSettingsStore(root.Path);
        var partial = second.Load();
        Check(partial.Kind == ConverterLoadKind.Current && partial.Message!.Contains("Knihovnu profilů Prismu se zatím nepodařilo převést"), partial.Message ?? "");
        Check(File.ReadAllBytes(root.Library).AsSpan().SequenceEqual(library) && second.Profiles!.UpgradePending);
        Check(second.Profiles!.BeginDraft(state.ProfileId!.Value).Value == state.Draft);

        // Once possible, the next start completes it.
        File.Delete(root.LibraryCopies);
        var third = new ConverterSettingsStore(root.Path).Load();
        Check(third.Kind == ConverterLoadKind.Current && File.ReadAllText(root.Library).Contains("\"payloadVersion\": 2") &&
            Root.In(root.LibraryCopies).Single() is { } copy && File.ReadAllBytes(copy).AsSpan().SequenceEqual(library));
    }

    /// <summary>IC-B5 P3-01: what each phase of the workspace upgrade leaves behind, and that it can be recovered.</summary>
    private static void WorkspaceUpgradePhases()
    {
        // Before the atomic write: the copy is made, but the original cannot be replaced (opened without delete sharing).
        using (var root = new Root())
        {
            var (workspace, _, state, _) = WriteV1(root);
            File.Delete(root.Library);
            var store = new ConverterSettingsStore(root.Path);
            FileStream? hold = null;
            store.UpgradeStepForTest = step => { if (step == "before-write") hold = new FileStream(root.Workspace, FileMode.Open, FileAccess.Read, FileShare.Read); };
            ConverterLoad load;
            try { load = store.Load(); } finally { hold?.Dispose(); }
            Check(load.Kind == ConverterLoadKind.Blocked && store.BlockReason!.Contains("původní soubor zůstal beze změny"), load.Message ?? "");
            Check(File.ReadAllBytes(root.Workspace).AsSpan().SequenceEqual(workspace) && !store.Save(state, out _), "Original changed before the write");
            Check(Root.In(root.WorkspaceCopies).Single() is { } copy && File.ReadAllBytes(copy).AsSpan().SequenceEqual(workspace));
            // Recovery: the next start upgrades with a new copy.
            var next = new ConverterSettingsStore(root.Path).Load();
            Check(next.Kind == ConverterLoadKind.Current && next.State == state && File.ReadAllText(root.Workspace).Contains("\"formatVersion\": 2") &&
                Root.In(root.WorkspaceCopies).Length == 2, next.Message ?? "");
            Evidence.Add(new { test = "icb5-p301-before-write", blocked = load.Message });
        }
        // After the atomic write the check cannot read the file: the upgraded file stays, nothing is restored, writing is
        // blocked for the session and the next start uses the upgraded file without upgrading again.
        using (var root = new Root())
        {
            var (workspace, _, state, _) = WriteV1(root);
            File.Delete(root.Library);
            var store = new ConverterSettingsStore(root.Path);
            FileStream? hold = null;
            store.UpgradeStepForTest = step => { if (step == "after-write") hold = new FileStream(root.Workspace, FileMode.Open, FileAccess.Read, FileShare.None); };
            ConverterLoad load;
            try { load = store.Load(); } finally { hold?.Dispose(); }
            Check(load.Kind == ConverterLoadKind.Blocked && store.BlockReason!.Contains("bylo převedeno") &&
                store.BlockReason.Contains("nic se automaticky neobnovuje") && !store.BlockReason.Contains("beze změny"), load.Message ?? "");
            Check(load.State == state && !store.Save(state, out _), "Blocked session wrote");
            byte[] upgraded = File.ReadAllBytes(root.Workspace);
            Check(Encoding.UTF8.GetString(upgraded).Contains("\"formatVersion\": 2"), "The upgraded file was rolled back");
            Check(Root.In(root.WorkspaceCopies).Single() is { } copy && File.ReadAllBytes(copy).AsSpan().SequenceEqual(workspace) &&
                store.BlockReason!.Contains(copy), "Copy missing or not named");
            var next = new ConverterSettingsStore(root.Path).Load();
            Check(next.Kind == ConverterLoadKind.Current && next.Message is null && next.State == state && Root.In(root.WorkspaceCopies).Length == 1 &&
                File.ReadAllBytes(root.Workspace).AsSpan().SequenceEqual(upgraded), next.Message ?? "");
            Evidence.Add(new { test = "icb5-p301-after-write-check", blocked = load.Message });
        }
        // Another writer before the write: nothing is copied or written, its document is read.
        // Another writer right after the write: its document is read and kept, never replaced by the upgrade or the original.
        foreach (string step in new[] { "before-write", "after-write" })
        using (var root = new Root())
        {
            var (workspace, _, state, _) = WriteV1(root);
            File.Delete(root.Library);
            var foreignState = state with { ProfileId = null };
            byte[] foreign = ConverterSettingsStore.Encode(foreignState);
            var store = new ConverterSettingsStore(root.Path);
            store.UpgradeStepForTest = current => { if (current == step) File.WriteAllBytes(root.Workspace, foreign); };
            var load = store.Load();
            Check(load.Kind == ConverterLoadKind.Current && load.State == foreignState && store.BlockReason is null, step + ": " + load.Message);
            Check(File.ReadAllBytes(root.Workspace).AsSpan().SequenceEqual(foreign), step + ": the other writer's document was replaced");
            Check(step == "before-write" ? Root.In(root.WorkspaceCopies).Length == 0
                : Root.In(root.WorkspaceCopies).Single() is { } copy && File.ReadAllBytes(copy).AsSpan().SequenceEqual(workspace), step + ": copies");
            Check(store.Save(foreignState with { ProfileId = state.ProfileId }, out _), step + ": the session cannot write after reading the change");
            Evidence.Add(new { test = "icb5-p301-concurrent-" + step, kept = true });
        }
    }

    /// <summary>IC-B5 P3-01: the library upgrade after the atomic write and with concurrent writers.</summary>
    private static void LibraryUpgradePhases()
    {
        // The check after the atomic write fails: the upgraded library stays, the store must be reloaded, nothing is restored.
        using (var root = new Root())
        {
            var (_, library, state, profile) = WriteV1(root);
            var store = new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family);
            FileStream? hold = null;
            store.UpgradeStepForTest = step => { if (step == "after-write") hold = new FileStream(root.Library, FileMode.Open, FileAccess.Read, FileShare.None); };
            ProfileUpgradeVerificationException error;
            try { error = Throws<ProfileUpgradeVerificationException>(store.CompleteUpgrade); } finally { hold?.Dispose(); }
            Check(error.Message.Contains("nic se automaticky neobnovuje") && File.ReadAllBytes(error.RecoveryFile).AsSpan().SequenceEqual(library), error.Message);
            Check(File.ReadAllText(root.Library).Contains("\"payloadVersion\": 2"), "The upgraded library was rolled back");
            Throws<InvalidOperationException>(() => store.Inspect());
            store.Reload();
            Check(!store.UpgradePending && store.BeginDraft(profile).Value == state.Draft && Root.In(root.LibraryCopies).Length == 1);
            Evidence.Add(new { test = "icb5-p301-library-after-write-check", error.Message });
        }
        foreach (string step in new[] { "before-write", "after-write" })
        using (var root = new Root())
        {
            var (_, library, _, _) = WriteV1(root);
            byte[] foreign = [.. library, (byte)'\n'];
            var store = new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family);
            store.UpgradeStepForTest = current => { if (current == step) File.WriteAllBytes(root.Library, foreign); };
            Throws<RadimHub.Storage.DocumentChangedException>(store.CompleteUpgrade);
            Check(File.ReadAllBytes(root.Library).AsSpan().SequenceEqual(foreign), step + ": the other writer's library was replaced");
            Check(step == "before-write" ? Root.In(root.LibraryCopies).Length == 0
                : Root.In(root.LibraryCopies).Single() is { } copy && File.ReadAllBytes(copy).AsSpan().SequenceEqual(library), step + ": copies");
            Throws<InvalidOperationException>(() => store.Inspect());
            store.Reload();
            Check(store.UpgradePending, step + ": the reloaded library is still to be upgraded");
            store.UpgradeStepForTest = null;
            store.CompleteUpgrade();
            Check(!store.UpgradePending && File.ReadAllText(root.Library).Contains("\"payloadVersion\": 2"), step + ": recovery");
        }
    }

    private static byte[] Document(string component)
    {
        string body = $$"""{"backupId":"9e1735b9-7ea5-40c0-9ec2-c862bdd06e1a","createdUtc":"2026-12-02T08:00:00Z","kind":"manual","components":[{{component}}]}""";
        return Encoding.UTF8.GetBytes($$$"""{"format":"radimhub-backup","formatVersion":1,"body":{{{body}}},"integrity":{"algorithm":"SHA-256","bodySha256":"{{{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)))}}}"}}""");
    }

    private static void Backup()
    {
        using var root = new Root();
        var (_, _, state, profile) = WriteV1(root);
        var portableV1 = JsonNode.Parse(JsonSerializer.Serialize(ImageConverterTransfer.Capture(root.Path), ImageConverterTransfer.PayloadJson))!.AsObject();
        // Capture reads the version 1 files without writing them; their profiles come out as version 2.
        Check(File.ReadAllText(root.Workspace).Contains("\"formatVersion\": 1") && Root.In(root.WorkspaceCopies).Length == 0, "Capture wrote files");
        Check(portableV1["workspace"]!["draft"]!["operations"] is JsonArray, "Capture is not version 2");
        // IC-D: the current payload (version 3) adds the asset library; version 2 is the same without it.
        Check(portableV1["assets"] is JsonArray { Count: 0 }, "Capture has no asset library");
        string current = portableV1.ToJsonString();
        var v2 = portableV1.DeepClone().AsObject();
        v2.Remove("assets");
        string version2 = v2.ToJsonString();

        // A version 1 backup: the same content in the old shape.
        var old = v2.DeepClone().AsObject();
        old["workspace"]!["draft"] = ToV1(state.Draft);
        foreach (var entry in old["profiles"]!.AsArray())
            entry!["settings"] = ToV1(JsonSerializer.Deserialize<ConverterProfile>(entry["settings"]!.ToJsonString(), ImageConverterTransfer.PayloadJson)!);
        var engine = new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(root.Path)]), null, null);
        var component = engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":1,"payload":{{old.ToJsonString()}}}""")).Components.Single();
        Check(component.Status == BackupComponentStatus.Supported && component.PayloadVersion == 1);
        var incoming = ImageConverterTransfer.Incoming(component, new PathRemapper([]));
        Check(incoming.Draft == state.Draft && incoming.ProfileId == profile && incoming.Library.Profiles.Single(p => p.Id == profile).Value == state.Draft,
            "Version 1 backup content changed");
        foreach (var (version, payload) in new[] { (2, version2), (3, current) })
        {
            var currentComponent = engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":{{version}},"payload":{{payload}}}""")).Components.Single();
            var currentIncoming = ImageConverterTransfer.Incoming(currentComponent, new PathRemapper([]));
            Check(currentIncoming.Draft == incoming.Draft && currentIncoming.Library.Profiles.Select(p => p.Value).SequenceEqual(incoming.Library.Profiles.Select(p => p.Value)));
            Check(version == 2 ? currentIncoming.Assets is null : currentIncoming.Assets is { Count: 0 }, "assets of version " + version);
        }
        Check(engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":4,"payload":{{current}}}""")).Components.Single().Status ==
            BackupComponentStatus.UnsupportedPayloadVersion);
        // A version 2 payload never carried assets.
        Throws<InvalidDataException>(() => engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":2,"payload":{{current}}}""")));
        // A version 1 payload claiming steps (or a damaged one) is refused.
        Throws<InvalidDataException>(() => engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":1,"payload":{{current}}}""")));

        // A custom order goes into the backup and back unchanged.
        var custom = ConverterProfile.From(Reordered);
        new ProfileStore<ConverterProfile>(root.Path, ConverterRules.Family).Create("Vlastní pořadí", custom);
        string withCustom = JsonSerializer.Serialize(ImageConverterTransfer.Capture(root.Path), ImageConverterTransfer.PayloadJson);
        var restored = ImageConverterTransfer.Incoming(engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":3,"payload":{{withCustom}}}""")).Components.Single(),
            new PathRemapper([]));
        Check(restored.Library.Profiles.Single(p => p.Name == "Vlastní pořadí").Value == custom);
        Check(ImageConverterTransfer.Describe(custom).Contains("· úpravy 1. Resize Pad 400×400"), ImageConverterTransfer.Describe(custom));
    }

    private static void Pump(Func<bool> condition) => ImageWorkspaceTests.Pump(condition, 30);

    private static (Form Host, ConverterSettingsPanel Panel) Host()
    {
        var host = new Form { ClientSize = new(420, 900), StartPosition = FormStartPosition.Manual, Location = new(30, 30), ShowInTaskbar = false };
        var panel = new ConverterSettingsPanel();
        host.Controls.Add(panel);
        host.Show();
        var tabs = panel.Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        tabs.SelectedIndex = tabs.TabPages.Cast<TabPage>().ToList().FindIndex(page => page.Text == "Úpravy obrazu");
        Application.DoEvents();
        return (host, panel);
    }

    private static void Click(Control root, string name)
    {
        var button = Find<Button>(root, name);
        Check(button.Enabled && button.Visible, name + " is not available");
        button.PerformClick();
        Application.DoEvents();
    }

    private static void Key(ListBox list, Keys keys) =>
        typeof(ListBox).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [new KeyEventArgs(keys)]);

    private static ImageEditOperationType[] Types(ConverterSettingsPanel panel) => panel.Steps.Select(step => step.Type).ToArray();

    private static void Editor()
    {
        var (host, panel) = Host();
        using var _ = host;
        panel.Restore(Rich);
        var list = Find<ListBox>(panel, "PipelineSteps");
        Check(panel.Steps.Count == 2 && panel.SelectedStepIndex == 1 && panel.Settings.Pipeline is null && list.Items.Count == 2);
        Check(Find<Control>(panel, "PipelinePreparation").Visible && Find<Control>(panel, "PipelineFinish").Visible);
        Check(!Find<Button>(panel, "ResetPipeline").Enabled && Find<ComboBox>(panel, "ResizeMode").Visible && !Find<CheckBox>(panel, "TrimWhite").Visible);

        // Buttons: resize first, then trim. The engine now gets a pipeline; the parameters stay.
        Click(panel, "MoveStepUp");
        Check(Types(panel).SequenceEqual([ImageEditOperationType.Resize, ImageEditOperationType.WhiteBorderTrim]) && panel.SelectedStepIndex == 0);
        Check(panel.Settings.Pipeline is { } moved && moved.Operations[0] is ResizeOperation { Resize.Width: 300 } &&
            panel.Settings.Conversion.Resize.Mode == ImageResizeMode.None && !panel.Settings.Conversion.WhiteBorderTrim.Enabled);
        Check(Find<Button>(panel, "ResetPipeline").Enabled && !Find<Button>(panel, "MoveStepUp").Enabled);

        // Keys: Alt+Down moves back, Space switches the selected step off and on.
        list.Focus();
        Key(list, Keys.Alt | Keys.Down);
        Check(Types(panel).SequenceEqual([ImageEditOperationType.WhiteBorderTrim, ImageEditOperationType.Resize]) && panel.Settings.Pipeline is null);
        Key(list, Keys.Space);
        Check(!panel.Steps[1].Enabled && panel.Settings.Pipeline is not null && list.Items[1]!.ToString()!.EndsWith("vypnuto"));
        Key(list, Keys.Space);
        Check(panel.Steps[1].Enabled && panel.Settings.Pipeline is null);

        // Repetition: a second resize after the selected one; the controls edit the selected step only.
        Click(panel, "AddResizeStep");
        Check(panel.Steps.Count == 3 && panel.SelectedStepIndex == 2);
        Find<ComboBox>(panel, "ResizeMode").SelectedIndex = (int)ImageResizeMode.Width;
        Find<NumericUpDown>(panel, "TargetWidth").Value = 120;
        Check(panel.Steps[2] is ResizeOperation { Resize: { Mode: ImageResizeMode.Width, Width: 120 } } &&
            panel.Steps[1] is ResizeOperation { Resize: { Mode: ImageResizeMode.Fit, Width: 300 } }, "Edit went to another step");
        list.SelectedIndex = 0; Application.DoEvents();
        Check(panel.SelectedStepIndex == 0 && Find<CheckBox>(panel, "TrimWhite").Visible && !Find<ComboBox>(panel, "ResizeMode").Visible);
        Check(Find<NumericUpDown>(panel, "TrimThreshold").Value == 240);

        // Drag and drop: the trim row dropped below the last row.
        var dropAt = list.PointToScreen(new Point(10, list.GetItemRectangle(2).Bottom - 2));
        var data = new DataObject(typeof(PipelineStepList).FullName!, 0);
        typeof(PipelineStepList).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(list, [new DragEventArgs(data, 0, dropAt.X, dropAt.Y, DragDropEffects.Move, DragDropEffects.Move)]);
        Check(Types(panel).SequenceEqual([ImageEditOperationType.Resize, ImageEditOperationType.Resize, ImageEditOperationType.WhiteBorderTrim]) &&
            panel.SelectedStepIndex == 2, string.Join(",", Types(panel)));

        // Validation: an impossible size in a step is reported and the dialog value stays visible.
        list.SelectedIndex = 1; Application.DoEvents();
        Find<ComboBox>(panel, "ResizeMode").SelectedIndex = (int)ImageResizeMode.Pad;
        Find<NumericUpDown>(panel, "TargetWidth").Value = 16384; Find<NumericUpDown>(panel, "TargetHeight").Value = 16384;
        Check(Find<Label>(panel, "PipelineProblems") is { Visible: true } problems && problems.Text.Contains("Krok 2"), Find<Label>(panel, "PipelineProblems").Text);
        Key(list, Keys.Delete);
        Check(panel.Steps.Count == 2 && !Find<Label>(panel, "PipelineProblems").Visible);

        // Limit: 16 steps; the add buttons are then disabled.
        while (panel.Steps.Count < ImageEditPipeline.MaxOperations) Click(panel, "AddTrimStep");
        Check(!Find<Button>(panel, "AddTrimStep").Enabled && !Find<Button>(panel, "AddResizeStep").Enabled);
        Check(panel.Settings.Pipeline!.Operations.Length == ImageEditPipeline.MaxOperations && panel.Settings.Pipeline.Problems().Count == 0);

        // Cancel restores the steps of the edit start; reset gives the default order with the first parameters.
        panel.BeginEdit(null);
        Click(panel, "RemoveStep");
        panel.EndEdit(false);
        Check(panel.Steps.Count == ImageEditPipeline.MaxOperations, "Cancel did not restore the steps");
        Click(panel, "ResetPipeline");
        Check(panel.Settings.Pipeline is null && panel.Steps.Count == 2 && panel.Settings.Conversion.Resize is { Mode: ImageResizeMode.Fit, Width: 300, Height: 200 } &&
            panel.Settings.Conversion.WhiteBorderTrim is { Enabled: true, Threshold: 240, Padding: 3 }, JsonSerializer.Serialize(panel.Settings.Conversion));
        Evidence.Add(new { test = "icb-b3-editor", steps = panel.Steps.Count });
    }

    private static string Image(string directory, string name, int width, int height, int border)
    {
        string path = Path.Combine(directory, name);
        using var bitmap = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bitmap)) { g.Clear(Color.White); using var brush = new SolidBrush(Color.SteelBlue); g.FillRectangle(brush, border, border, width - 2 * border, height - 2 * border); }
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }

    private static void Batch()
    {
        using var root = new Root();
        using var tasks = new TaskService();
        using var lifetime = new CancellationTokenSource();
        var batches = new ImageBatchTaskService(tasks, lifetime.Token);
        var services = new ImageConverterServices(Path.Combine(root.Path, "data"));
        var conversions = new PrismConversionService(batches, services);
        string source = Image(root.Path, "photo.png", 300, 200, 30);
        // Pad to 400 × 400, then trim the white again: only the blue content (240 × 140) remains; the disabled 50 % stays unused.
        var profile = services.Profiles!.Create("Vlastní pořadí", ConverterProfile.From(Reordered));
        var settings = conversions.SettingsFromProfile(profile.Id);
        Check(settings.Pipeline is not null);
        var session = conversions.Start(new PrismConversionRequest([new(source)], settings));
        var result = session.Completion.WaitAsync(TimeSpan.FromSeconds(120)).GetAwaiter().GetResult();
        Check(SpinWait.SpinUntil(() => batches.IsQuiescent, 10_000));
        var item = result.Items.Single();
        Check(item.State == BatchItemState.Completed && item.Image is { Width: 240, Height: 140 }, JsonSerializer.Serialize(result));
        // The same profile in the default order: trim first, then pad back to 400 × 400.
        var plain = conversions.Start(new PrismConversionRequest([new(source)], settings with { Pipeline = null,
            Conversion = settings.Conversion with { WhiteBorderTrim = new() { Enabled = true, Threshold = 240, Padding = 0 },
                Resize = new() { Mode = ImageResizeMode.Pad, Width = 400, Height = 400 } } }));
        var plainItem = plain.Completion.WaitAsync(TimeSpan.FromSeconds(120)).GetAwaiter().GetResult().Items.Single();
        Check(plainItem.Image is { Width: 400, Height: 400 } && plainItem.Image.OutputPath != item.Image!.OutputPath);
        // The CSV report lists the steps.
        string csv = Path.Combine(root.Path, "report.csv");
        var catalog = new ImageSourceCatalog();
        var scanned = catalog.ScanAsync([new(source)], null, CancellationToken.None).GetAwaiter().GetResult().Items.Single();
        var saved = new ImageBatchCsvExporter().SaveAsync(csv, [new ImageBatchCsvRow(scanned, item, session.BatchRequest.Settings)]).GetAwaiter().GetResult();
        Check(saved.Succeeded, saved.Error?.Message ?? "");
        string report = File.ReadAllText(csv);
        Check(report.Contains("\"1. Resize Pad 400×400, barva #FFFFFFFF; 2. Bílý ořez (práh 240, padding 0); 3. [vypnuto] Resize Percentage 50 %\""), report);
        batches.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        batches.Dispose();
        Evidence.Add(new { test = "icb-b3-batch", custom = new { item.Image!.Width, item.Image.Height }, fixedOrder = new { plainItem.Image!.Width, plainItem.Image.Height } });
    }

    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);

    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            s.Shell.SetTheme(theme);
            // IC-C C3: the advanced settings are a non-modal panel docked in the workspace.
            Find<Button>(s.View, "AdvancedSettings").PerformClick();
            var dialog = Find<Panel>(s.View, "AdvancedSettingsPanel");
            try
            {
                var tabs = dialog.Controls.Find("ConverterSettings", true).Single().Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
                tabs.SelectedIndex = 1;
                Application.DoEvents();
                Find<Button>(dialog, "AddResizeStep").PerformClick();
                Find<Button>(dialog, "MoveStepUp").PerformClick();
                Find<Button>(dialog, "MoveStepUp").PerformClick();
                var list = Find<ListBox>(dialog, "PipelineSteps");
                typeof(ListBox).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [new KeyEventArgs(Keys.Space)]);
                list.SelectedIndex = 1;
                s.Shell.Refresh(); Application.DoEvents();
                using var bitmap = new Bitmap(s.Shell.ClientSize.Width, s.Shell.ClientSize.Height);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    nint dc = graphics.GetHdc();
                    try { Check(PrintWindow(s.Shell.Handle, dc, 1)); } finally { graphics.ReleaseHdc(dc); }
                }
                string name = theme.ToString().ToLowerInvariant();
                bitmap.Save(Path.Combine(directory, "workspace-" + name + ".png"), ImageFormat.Png);
                var bounds = Rectangle.Intersect(s.Shell.RectangleToClient(dialog.RectangleToScreen(dialog.ClientRectangle)), new(Point.Empty, bitmap.Size));
                using var panel = bitmap.Clone(bounds, PixelFormat.Format32bppArgb);
                panel.Save(Path.Combine(directory, "pipeline-" + name + ".png"), ImageFormat.Png);
            }
            finally { if (s.View.AdvancedOpen) Find<Button>(dialog, "CloseAdvancedSettings").PerformClick(); }
        }
    }
}
