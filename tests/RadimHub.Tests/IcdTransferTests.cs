using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Backup;
using RadimHub.Modules.ImageConverter;
using RadimHub.Profiles;
using RadimHub.Restore;
using static IcdPrismTests;

/// <summary>
/// IC-D D3: export and import of profiles with graphic assets, backup payload v3 with the asset library and the restore
/// target of the library in every mode and conflict. Only isolated temporary data folders are used.
/// </summary>
internal static class IcdTransferTests
{
    private static readonly List<object> Evidence = [];
    private static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    internal static void Register(Action<string, Action> run)
    {
        run("IC-D D3 profile package: each asset once, plain export unchanged, import on a clean machine keeps the identities", Package);
        run("IC-D D3 package import: reuse of identical content, ID and name collisions, damaged packages, rollback of added assets", PackageConflicts);
        run("IC-D D3 backup v3: library with content, replace onto a clean machine, references valid", BackupReplace);
        run("IC-D D3 restore merge: same ID and content, same content under other ID, same ID with other content, name conflict", Merge);
        run("IC-D D3 restore replace drops local assets; backups v1/v2 leave the library unchanged", ReplaceAndOld);
        run("IC-D D3 restore refuses damaged content, an unreadable local library and dangling references", Refusals);
        run("IC-D D3 restore interrupted after each target rolls everything back; a concurrent library change stops it", Interrupted);
        Directory.CreateDirectory("TestResults/prism-icd");
        File.WriteAllText("TestResults/prism-icd/evidence-transfer.json", JsonSerializer.Serialize(Evidence, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed class Machine
    {
        internal Machine(string root, string name) => Services = new(Path.Combine(root, name));
        internal ImageConverterServices Services { get; }
        internal string Directory => Services.DataDirectory;
        internal PrismAssetLibrary Assets => Services.Assets;
        internal ProfileStore<ConverterProfile> Profiles => Services.Profiles!;
        internal PrismAsset Import(byte[] content, string name, Guid? id = null)
        {
            var result = Assets.ImportAsync(content, name, null, "Logo", id: id).GetAwaiter().GetResult();
            Check(result.Succeeded, result.Error ?? "");
            return result.Asset!;
        }
        internal void Workspace(ConverterProfile draft, Guid? profile = null) =>
            File.WriteAllBytes(ImageConverterTransfer.WorkspacePath(Directory), ConverterSettingsStore.Encode(new(draft, ConverterBatch.Default, new(), profile)));
        internal ConverterState ReadWorkspace() => ImageConverterTransfer.ReadWorkspace(Directory).State;
        internal Dictionary<string, byte[]> Snapshot() => System.IO.Directory.Exists(Directory)
            ? System.IO.Directory.GetFiles(Directory, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".lock", StringComparison.Ordinal))
                .ToDictionary(f => Path.GetRelativePath(Directory, f), File.ReadAllBytes) : [];
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Root = Directory.CreateTempSubdirectory("RadimHub-ICD3-").FullName;
        internal Machine Source { get; }
        internal Machine Target { get; }
        internal RestoreGate Gate { get; }
        internal RestorePlanner Planner { get; }
        internal Fixture()
        {
            Source = new(Root, "source");
            Target = new(Root, "target");
            Gate = new(Path.Combine(Root, "recovery"));
            Planner = new(new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(Target.Directory)])), ImageConverterTransfer.Restore(Target.Directory));
        }
        internal byte[] Export(Machine machine)
        {
            string path = Path.Combine(Root, $"backup-{Guid.NewGuid():N}.json");
            new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(machine.Directory)])).ExportManualAsync(path).GetAwaiter().GetResult();
            return File.ReadAllBytes(path);
        }
        internal RestorePlan Preview(byte[] backup, RestoreMode mode, IEnumerable<RestoreResolution>? resolutions = null) =>
            Planner.Preview(backup, [BackupComponentIds.ImageConverter], mode, resolutions, null);
        internal RestoreResult Apply(RestorePlan plan, Action<RestorePoint, int>? checkpoint = null)
        {
            var coordinator = new RestoreCoordinator(Gate, Planner) { Checkpoint = checkpoint };
            return coordinator.Apply(plan, plan.ConfirmationHash);
        }
        public void Dispose()
        {
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static readonly byte[] Red = Png(40, 10, Color.Red), Green = Png(40, 10, Color.Green), Blue = Png(20, 20, Color.Blue),
        Yellow = Png(10, 30, Color.Yellow), Teal = Png(12, 12, Color.Teal);

    private static ConverterProfile Uses(params Guid[] assets) =>
        WithOverlay(ConverterRules.Factory, assets.Select(id => Overlay(id)).ToArray());

    private static void Package()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        var green = f.Source.Import(Green, "label.png");
        var withGraphics = f.Source.Profiles.Create("Akce", WithOverlay(ConverterRules.Factory, Overlay(red.Id), Overlay(green.Id) with { Enabled = false }, Overlay(red.Id)));
        var plain = f.Source.Profiles.Create("Bez grafiky", ConverterRules.Factory);
        var library = f.Source.Services.Library;
        // Without graphics: the plain profile export, byte for byte.
        Check(library.Export(plain.Id).AsSpan().SequenceEqual(f.Source.Profiles.Export(plain.Id)), "plain export changed");
        byte[] package = library.Export(withGraphics.Id);
        var root = JsonNode.Parse(package)!.AsObject();
        Check((string?)root["format"] == PrismProfilePackage.Format && (int?)root["formatVersion"] == 1 && root["assets"]!.AsArray().Count == 2,
            "package shape: " + root.ToJsonString()[..200]);
        Check(root["assets"]!.AsArray().Select(a => (string?)a!["sha256"]).Distinct().Count() == 2, "an asset is carried more than once");
        // Import on a clean machine: the assets keep their IDs, the profile references them, the content decodes.
        var imported = f.Target.Services.Library.Import(package);
        Check(imported.Id == withGraphics.Id, "profile identity");
        var assets = f.Target.Assets.List();
        Check(assets.Count == 2 && assets.Any(a => a.Id == red.Id && a.Sha256 == red.Sha256 && a.Name == "logo") && assets.Any(a => a.Id == green.Id),
            "imported assets");
        var value = f.Target.Profiles.BeginDraft(imported.Id).Value;
        Check(value == f.Source.Profiles.BeginDraft(withGraphics.Id).Value, "imported profile differs");
        Check(f.Target.Assets.LoadAsync(red.Id).GetAwaiter().GetResult().Sha256 == red.Sha256, "imported content");
        // An old plain export still imports through the decorator.
        Check(f.Target.Services.Library.Import(f.Source.Profiles.Export(plain.Id)).Id == plain.Id, "plain import");
        // A profile naming an asset the library lacks cannot be exported half.
        var orphan = f.Source.Profiles.Create("Sirotek", Uses(Guid.NewGuid()));
        Check(Throws<InvalidDataException>(() => library.Export(orphan.Id)).Message.Contains("není"), "export with a missing asset");
        Evidence.Add(new { test = "icd-d3-package", bytes = package.Length });
    }

    private static void PackageConflicts()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        var green = f.Source.Import(Green, "label.png");
        var blue = f.Source.Import(Blue, "badge.png");
        var profile = f.Source.Profiles.Create("Akce", Uses(red.Id, green.Id, blue.Id));
        byte[] package = f.Source.Services.Library.Export(profile.Id);
        // Target: the red content under another ID, the green ID used by other content, the name "badge" taken.
        var localRed = f.Target.Import(Red, "můj červený.png");
        var squatter = f.Target.Import(Yellow, "cizí.png", green.Id);
        var badge = f.Target.Import(Teal, "badge.png");
        Check(squatter.Id == green.Id && localRed.Id != red.Id && badge.Name == "badge", "target setup");
        var before = f.Target.Snapshot();

        // Damaged packages change nothing.
        string text = Encoding.UTF8.GetString(package);
        var tampered = JsonNode.Parse(package)!.AsObject();
        tampered["assets"]![2]!["data"] = Convert.ToBase64String(Teal);
        Check(Throws<InvalidDataException>(() => f.Target.Services.Library.Import(Encoding.UTF8.GetBytes(tampered.ToJsonString()))).Message.Contains("poškozená"), "tampered content");
        string newer = text.Replace("\"formatVersion\": 1", "\"formatVersion\": 2");
        Check(Throws<InvalidDataException>(() => f.Target.Services.Library.Import(Encoding.UTF8.GetBytes(newer))).Message.Contains("novější"), "newer package");
        var node = JsonNode.Parse(package)!.AsObject();
        node["assets"]!.AsArray().RemoveAt(2);
        Check(Throws<InvalidDataException>(() => f.Target.Services.Library.Import(Encoding.UTF8.GetBytes(node.ToJsonString()))).Message.Contains("neobsahuje"),
            "missing asset in package");
        Check(Same(before, f.Target.Snapshot()), "a refused package changed the target");

        // The profile import fails (ID conflict): the assets the import added are removed again.
        f.Target.Profiles.Create("Jiný", ConverterRules.Factory);
        var existing = f.Target.Profiles.Inspect().Profiles.Single();
        var conflicting = JsonNode.Parse(package)!.AsObject();
        conflicting["profile"]!["profile"]!["id"] = existing.Id.ToString();
        var beforeConflict = f.Target.Assets.List();
        Throws<ProfileConflictException>(() => f.Target.Services.Library.Import(Encoding.UTF8.GetBytes(conflicting.ToJsonString())));
        Check(f.Target.Assets.List().Select(a => a.Id).Order().SequenceEqual(beforeConflict.Select(a => a.Id).Order()), "assets of a failed import stayed");

        // A successful import: red reused, green gets a new ID, blue keeps its ID under a numbered name.
        var imported = f.Target.Services.Library.Import(package);
        var ids = f.Target.Profiles.BeginDraft(imported.Id).Value.AssetIds().ToArray();
        var assets = f.Target.Assets.List();
        Check(ids[0] == localRed.Id, "identical content was not reused");
        Check(ids[1] != green.Id && assets.Single(a => a.Id == ids[1]).Sha256 == green.Sha256 && assets.Single(a => a.Id == green.Id).Sha256 == squatter.Sha256,
            "ID collision overwrote or reused the wrong asset");
        Check(ids[2] == blue.Id && assets.Single(a => a.Id == blue.Id).Name == "badge (2)" && assets.Single(a => a.Id == badge.Id).Name == "badge", "name conflict");
        Check(assets.Count == 5 && System.IO.Directory.GetFiles(f.Target.Assets.BlobDirectory).Length == 5, "redundant content");
        foreach (var id in ids) f.Target.Assets.LoadAsync(id).GetAwaiter().GetResult();
    }

    private static bool Same(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other) && other.AsSpan().SequenceEqual(pair.Value));

    private static void BackupReplace()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        var green = f.Source.Import(Green, "label.png");
        f.Source.Assets.SetCategory(green.Id, "Štítek");
        var profile = f.Source.Profiles.Create("Akce", Uses(red.Id));
        f.Source.Workspace(Uses(green.Id), profile.Id);
        byte[] backup = f.Export(f.Source);
        string text = Encoding.UTF8.GetString(backup);
        Check(text.Contains("\"payloadVersion\":3") || text.Contains("\"payloadVersion\": 3"), "payload version");
        var plan = f.Preview(backup, RestoreMode.Replace);
        Check(plan.CanApply && !System.IO.Directory.Exists(f.Target.Directory), "preview created the target");
        var changes = plan.Preview.Where(p => p.TargetId == ImageConverterTransfer.AssetsTargetId).SelectMany(p => p.Changes).ToArray();
        Check(changes.Length == 2 && changes.All(c => c.Kind == RestoreChangeKind.Added && c.AfterName!.Contains("Grafický podklad")), "asset changes");
        Check(f.Apply(plan).Outcome == RestoreOutcome.Committed, "replace did not commit");
        Check(File.ReadAllBytes(f.Target.Assets.ManifestPath).AsSpan().SequenceEqual(File.ReadAllBytes(f.Source.Assets.ManifestPath)), "manifest differs");
        foreach (var asset in f.Source.Assets.List())
            Check(File.ReadAllBytes(f.Target.Assets.BlobPath(asset.Sha256)).AsSpan().SequenceEqual(File.ReadAllBytes(f.Source.Assets.BlobPath(asset.Sha256))), "content differs");
        Check(f.Target.Assets.List().Single(a => a.Id == green.Id).Category == "Štítek", "metadata");
        Check(f.Target.Profiles.BeginDraft(profile.Id).Value.AssetIds().Single() == red.Id && f.Target.ReadWorkspace().Draft.AssetIds().Single() == green.Id, "references");
        Check(new PrismConversionService(new(new RadimHub.Core.TaskService(), CancellationToken.None), f.Target.Services)
            .ResolveAssetsAsync(f.Target.Profiles.BeginDraft(profile.Id).Value.ToSettings(ConverterBatch.Default)).GetAwaiter().GetResult().Pipeline!.Assets.Count == 1,
            "restored assets do not resolve");
        // A second restore of the same backup changes nothing.
        var again = f.Preview(backup, RestoreMode.Merge);
        Check(again.Preview.Where(p => p.TargetId == ImageConverterTransfer.AssetsTargetId).SelectMany(p => p.Changes).All(c => c.Kind == RestoreChangeKind.Preserved),
            "repeated restore changes assets");
        Evidence.Add(new { test = "icd-d3-backup", bytes = backup.Length });
    }

    private static void Merge()
    {
        using var f = new Fixture();
        var same = f.Source.Import(Red, "same.png");           // same ID and content on the target
        var moved = f.Source.Import(Green, "moved.png");       // same content under another ID on the target
        var clash = f.Source.Import(Blue, "clash.png");        // its ID holds other content on the target
        var named = f.Source.Import(Yellow, "logo.png");       // new, but its name is taken on the target
        var profile = f.Source.Profiles.Create("Ze zálohy", Uses(same.Id, moved.Id, clash.Id, named.Id));
        f.Source.Workspace(Uses(moved.Id, clash.Id));
        byte[] backup = f.Export(f.Source);

        f.Target.Import(Red, "same.png", same.Id);
        var localGreen = f.Target.Import(Green, "zelená.png");
        var occupant = f.Target.Import(Teal, "obsazeno.png", clash.Id);
        var localLogo = f.Target.Import(Png(5, 5, Color.Black), "logo.png");
        var local = f.Target.Profiles.Create("Místní", Uses(occupant.Id));
        f.Target.Workspace(ConverterRules.Factory);

        var plan = f.Preview(backup, RestoreMode.Merge, [new(new(ImageConverterTransfer.WorkspaceTargetId, ImageConverterTransfer.DraftGroup, RestoreConflictKind.Identity), RestoreChoice.UseIncoming)]);
        Check(plan.CanApply, "merge has conflicts: " + string.Join("; ", plan.Preview.SelectMany(p => p.Conflicts).Select(c => c.Description)));
        Check(f.Preview(backup, RestoreMode.Merge, [new(new(ImageConverterTransfer.WorkspaceTargetId, ImageConverterTransfer.DraftGroup, RestoreConflictKind.Identity), RestoreChoice.UseIncoming)])
            .ConfirmationHash == plan.ConfirmationHash, "merge is not deterministic");
        Check(f.Apply(plan).Outcome == RestoreOutcome.Committed, "merge did not commit");
        f.Target.Profiles.Reload(); // the store of this session was opened before the restore wrote the library

        var assets = f.Target.Assets.List();
        Guid derived = PrismAssetMerge.DerivedId(clash.Id, clash.Sha256);
        Check(assets.Count == 6, "asset count " + assets.Count);
        Check(assets.Single(a => a.Id == occupant.Id).Sha256 == occupant.Sha256 && assets.Single(a => a.Id == localGreen.Id).Name == "zelená" &&
            assets.Single(a => a.Id == localLogo.Id).Name == "logo", "a local asset changed");
        Check(assets.Single(a => a.Id == derived).Sha256 == clash.Sha256, "same ID with other content did not get the derived ID");
        Check(assets.Single(a => a.Id == named.Id).Name == "logo (2)", "name conflict");
        Check(assets.Count(a => a.Sha256 == moved.Sha256) == 1, "duplicate content");
        var ids = f.Target.Profiles.BeginDraft(profile.Id).Value.AssetIds().ToArray();
        Check(ids.SequenceEqual([same.Id, localGreen.Id, derived, named.Id]), "profile references not remapped: " + string.Join(", ", ids));
        Check(f.Target.ReadWorkspace().Draft.AssetIds().SequenceEqual([localGreen.Id, derived]), "draft references not remapped");
        Check(f.Target.Profiles.BeginDraft(local.Id).Value.AssetIds().Single() == occupant.Id, "a local profile changed");
        foreach (var asset in assets) f.Target.Assets.LoadAsync(asset.Id).GetAwaiter().GetResult();
        Evidence.Add(new { test = "icd-d3-merge", assets = assets.Count, derived });
    }

    private static void ReplaceAndOld()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        f.Source.Profiles.Create("Akce", Uses(red.Id));
        byte[] backup = f.Export(f.Source);
        var local = f.Target.Import(Blue, "místní.png");
        f.Target.Profiles.Create("Místní", Uses(local.Id));
        Check(f.Apply(f.Preview(backup, RestoreMode.Replace)).Outcome == RestoreOutcome.Committed, "replace");
        Check(f.Target.Assets.List().Select(a => a.Id).SequenceEqual([red.Id]), "replace kept local assets");
        // The dropped content is removed at the next library write.
        f.Target.Assets.Rename(red.Id, "logo nové");
        Check(System.IO.Directory.GetFiles(f.Target.Assets.BlobDirectory).Select(Path.GetFileName).SequenceEqual([red.Sha256 + ".bin"]), "orphan content");

        // Backups without assets (payload 2 written by IC-C) keep the library in both modes.
        byte[] v2 = Version2(f.Export(f.Source));
        var beforeAssets = File.ReadAllBytes(f.Target.Assets.ManifestPath);
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var plan = f.Preview(v2, mode);
            Check(plan.Preview.Where(p => p.TargetId == ImageConverterTransfer.AssetsTargetId).SelectMany(p => p.Changes).All(c => c.Kind == RestoreChangeKind.Preserved), "v2 changes assets");
        }
        // A version 2 profile set without graphics restores; the library bytes stay.
        var v2Plain = Version2(f.Export(new Machine(f.Root, "plain")));
        Check(f.Apply(f.Preview(v2Plain, RestoreMode.Replace)).Outcome == RestoreOutcome.Committed, "v2 replace");
        Check(File.ReadAllBytes(f.Target.Assets.ManifestPath).AsSpan().SequenceEqual(beforeAssets), "v2 restore changed the library");
    }

    /// <summary>The same backup as payload version 2: without the asset library, as an IC-C build wrote it.</summary>
    private static byte[] Version2(byte[] backup)
    {
        var root = JsonNode.Parse(backup)!.AsObject();
        var component = root["body"]!["components"]!.AsArray().Single()!.AsObject();
        component["payloadVersion"] = 2;
        component["payload"]!.AsObject().Remove("assets");
        string body = root["body"]!.ToJsonString();
        root["integrity"]!["bodySha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        return Encoding.UTF8.GetBytes($$$"""{"format":"radimhub-backup","formatVersion":1,"body":{{{body}}},"integrity":{{{root["integrity"]!.ToJsonString()}}}}""");
    }

    private static byte[] Resealed(JsonObject root)
    {
        string body = root["body"]!.ToJsonString();
        root["integrity"]!["bodySha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        return Encoding.UTF8.GetBytes($$$"""{"format":"radimhub-backup","formatVersion":1,"body":{{{body}}},"integrity":{{{root["integrity"]!.ToJsonString()}}}}""");
    }

    private static void Refusals()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        f.Source.Profiles.Create("Akce", Uses(red.Id));
        byte[] backup = f.Export(f.Source);
        f.Target.Profiles.Create("Místní", ConverterRules.Factory);
        var before = f.Target.Snapshot();

        // Content that does not match its hash (resealed, so only the payload check can find it).
        var root = JsonNode.Parse(backup)!.AsObject();
        var asset = root["body"]!["components"]![0]!["payload"]!["assets"]![0]!.AsObject();
        asset["data"] = Convert.ToBase64String(Green);
        var damaged = Resealed(root);
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
            Throws<InvalidDataException>(() => f.Preview(damaged, mode));
        // A profile in the backup naming an asset the backup does not carry.
        root = JsonNode.Parse(backup)!.AsObject();
        root["body"]!["components"]![0]!["payload"]!["assets"] = new JsonArray();
        var dangling = Resealed(root);
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
            Check(Throws<InvalidDataException>(() => f.Preview(dangling, mode)).Message.Contains("grafický podklad"), "dangling reference");
        // An unreadable local library is never overwritten.
        System.IO.Directory.CreateDirectory(f.Target.Assets.Root);
        File.WriteAllText(f.Target.Assets.ManifestPath, "{ broken");
        before = f.Target.Snapshot();
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
            Check(Throws<InvalidDataException>(() => f.Preview(backup, mode)).Message.Contains("podkladů"), "damaged local library");
        Check(Same(before, f.Target.Snapshot()), "a refused preview changed files");
    }

    private static void Interrupted()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        var green = f.Source.Import(Green, "label.png");
        f.Source.Profiles.Create("Akce", Uses(red.Id, green.Id));
        f.Source.Workspace(Uses(green.Id));
        byte[] backup = f.Export(f.Source);
        var local = f.Target.Import(Blue, "místní.png");
        f.Target.Profiles.Create("Místní", Uses(local.Id));
        f.Target.Workspace(Uses(local.Id));
        var before = f.Target.Snapshot();
        for (int step = 0; step < 3; step++)
        {
            var plan = f.Preview(backup, RestoreMode.Replace);
            int failAt = step;
            var result = f.Apply(plan, (point, index) => { if (point == RestorePoint.AfterApply && index == failAt) throw new IOException("fixture"); });
            Check(result.Outcome == RestoreOutcome.RolledBack, $"step {step}: {result.Outcome}");
            var after = f.Target.Snapshot();
            // Documents return to their exact bytes; added content may stay as orphans until the next library write.
            Check(before.Where(p => !p.Key.StartsWith("assets\\blobs", StringComparison.Ordinal)).All(p => after.TryGetValue(p.Key, out var b) && b.AsSpan().SequenceEqual(p.Value)) &&
                after.Keys.Where(k => !before.ContainsKey(k)).All(k => k.StartsWith("assets\\blobs", StringComparison.Ordinal) || k.StartsWith("migration", StringComparison.Ordinal)),
                $"step {step}: data not restored: " + string.Join(", ", after.Keys.Except(before.Keys)));
            Check(f.Target.Assets.List().Single().Id == local.Id && f.Target.Assets.LoadAsync(local.Id).GetAwaiter().GetResult() is not null, $"step {step}: library");
        }
        f.Target.Assets.Rename(local.Id, "místní 2");
        Check(System.IO.Directory.GetFiles(f.Target.Assets.BlobDirectory).Length == 1, "orphans after rollback were not cleaned");
        // A library change after the preview stops the restore before anything is written.
        var stale = f.Preview(backup, RestoreMode.Replace);
        f.Target.Import(Teal, "nový.png");
        var snapshot = f.Target.Snapshot();
        string outcome;
        try { outcome = f.Apply(stale).Outcome.ToString(); }
        catch (Exception error) when (error is RestorePlanChangedException or IOException or InvalidOperationException) { outcome = error.GetType().Name; }
        Check(outcome != nameof(RestoreOutcome.Committed) && Same(snapshot, f.Target.Snapshot()), "stale plan: " + outcome);
    }
}
