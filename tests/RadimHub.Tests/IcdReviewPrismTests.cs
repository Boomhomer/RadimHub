using System.Drawing;
using System.Text;
using RadimHub.Backup;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Profiles;
using RadimHub.Restore;
using static IcdPrismTests;

/// <summary>
/// IC-D7: regression tests of the findings of the independent review of IC-D in Prism – integrity of the asset copies in
/// restore, import, export and backup (P2-01), the decoded size of the assets of one conversion (P2-02) and the import of a
/// plain profile naming assets the library lacks. Only isolated temporary data folders are used.
/// </summary>
internal static class IcdReviewPrismTests
{
    private static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    internal static void Register(Action<string, Action> run)
    {
        run("IC-D7 P2-01 restore repairs a missing, truncated, replaced or wrong-size copy from the backup without changing the identity (merge, replace)", RestoreRepairs);
        run("IC-D7 P2-01 restore: a copy damaged after the preview is repaired; a copy that cannot be replaced stops the restore unchanged", RestoreChangedAfterPreview);
        run("IC-D7 P2-01 repeated import and profile package import repair a damaged copy; export and backup refuse it", ImportExportBackup);
        run("IC-D7 import of a plain profile naming assets the library lacks is refused; with the assets present it imports", PlainProfileImport);
        run("IC-D7 P2-02 decoded size of the assets of a conversion: checked before decoding, shared asset once, cancellation", AssetBudget);
        run("IC-D7 backup payload v3 with a library near its 16 MiB limit stays within the component limit and restores completely", FullLibraryBackup);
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
        internal bool Intact(PrismAsset asset) => Assets.IsIntact(asset.Sha256, asset.Bytes);
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Root = System.IO.Directory.CreateTempSubdirectory("RadimHub-ICD7-").FullName;
        internal Machine Source { get; }
        internal Machine Target { get; }
        internal RestorePlanner Planner { get; }
        private readonly RestoreGate _gate;
        internal Fixture()
        {
            Source = new(Root, "source");
            Target = new(Root, "target");
            _gate = new(Path.Combine(Root, "recovery"));
            Planner = new(new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(Target.Directory)])), ImageConverterTransfer.Restore(Target.Directory));
        }
        internal byte[] Export(Machine machine)
        {
            string path = Path.Combine(Root, $"backup-{Guid.NewGuid():N}.json");
            new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(machine.Directory)])).ExportManualAsync(path).GetAwaiter().GetResult();
            return File.ReadAllBytes(path);
        }
        internal RestorePlan Preview(byte[] backup, RestoreMode mode) => Planner.Preview(backup, [BackupComponentIds.ImageConverter], mode, null, null);
        internal RestoreResult Apply(RestorePlan plan) => new RestoreCoordinator(_gate, Planner).Apply(plan, plan.ConfirmationHash);
        public void Dispose()
        {
            try { System.IO.Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static readonly byte[] Red = Png(40, 10, Color.Red), Green = Png(30, 30, Color.Green);

    internal static ConverterProfile Uses(params Guid[] assets) => WithOverlay(ConverterRules.Factory, assets.Select(id => Overlay(id)).ToArray());

    /// <summary>The ways a copy can be damaged while the manifest stays correct.</summary>
    private static readonly (string Name, Action<string, byte[]> Damage)[] Damages =
    [
        ("missing", (path, _) => File.Delete(path)),
        ("truncated", (path, content) => File.WriteAllBytes(path, content[..^7])),
        ("same size, other content", (path, content) => { var b = (byte[])content.Clone(); b[^9] ^= 0x5A; File.WriteAllBytes(path, b); }),
        ("longer", (path, content) => File.WriteAllBytes(path, [.. content, 1, 2, 3])),
        ("empty", (path, _) => File.WriteAllBytes(path, [])),
    ];

    private static void RestoreRepairs()
    {
        var rows = new List<object>();
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        foreach (var (name, damage) in Damages)
        {
            using var f = new Fixture();
            var red = f.Source.Import(Red, "logo.png");
            var profile = f.Source.Profiles.Create("Akce", Uses(red.Id));
            byte[] backup = f.Export(f.Source);
            // The target holds the same asset (same ID and content) whose copy is damaged; its manifest is correct.
            var local = f.Target.Import(Red, "logo.png", red.Id);
            byte[] manifest = File.ReadAllBytes(f.Target.Assets.ManifestPath);
            damage(f.Target.Assets.BlobPath(local.Sha256), Red);
            Check(!f.Target.Intact(local), $"{mode} {name}: damage not visible");

            var plan = f.Preview(backup, mode);
            var change = plan.Preview.Where(p => p.TargetId == ImageConverterTransfer.AssetsTargetId).SelectMany(p => p.Changes).Single(c => c.ItemId == red.Id);
            Check(plan.CanApply && change.Kind == RestoreChangeKind.Changed && change.AfterName!.Contains("obnovena ze zálohy"),
                $"{mode} {name}: preview does not show the repair: {change.Kind} {change.AfterName}");
            var result = f.Apply(plan);
            Check(result.Outcome == RestoreOutcome.Committed, $"{mode} {name}: {result.Outcome} {result.Failure?.Message}");
            Check(f.Target.Intact(local) && File.ReadAllBytes(f.Target.Assets.BlobPath(local.Sha256)).AsSpan().SequenceEqual(Red), $"{mode} {name}: copy not repaired");
            // Identity unchanged: merge keeps the local manifest byte for byte, replace adopts the backup's exactly; the
            // profile keeps its reference.
            byte[] expected = mode == RestoreMode.Merge ? manifest : File.ReadAllBytes(f.Source.Assets.ManifestPath);
            Check(File.ReadAllBytes(f.Target.Assets.ManifestPath).AsSpan().SequenceEqual(expected), $"{mode} {name}: manifest differs");
            f.Target.Profiles.Reload();
            Check(f.Target.Profiles.BeginDraft(profile.Id).Value.AssetIds().Single() == red.Id, $"{mode} {name}: reference");
            Check(f.Target.Assets.LoadAsync(red.Id).GetAwaiter().GetResult().Sha256 == red.Sha256, $"{mode} {name}: asset does not load");
            rows.Add(new { mode = mode.ToString(), damage = name, outcome = result.Outcome.ToString() });
        }

        // Merge: the same content under another local ID is repaired under the local ID; the backup reference is remapped.
        using (var f = new Fixture())
        {
            var red = f.Source.Import(Red, "logo.png");
            var profile = f.Source.Profiles.Create("Akce", Uses(red.Id));
            byte[] backup = f.Export(f.Source);
            var local = f.Target.Import(Red, "můj.png");
            File.Delete(f.Target.Assets.BlobPath(local.Sha256));
            Check(f.Apply(f.Preview(backup, RestoreMode.Merge)).Outcome == RestoreOutcome.Committed, "merge under another ID");
            f.Target.Profiles.Reload();
            Check(f.Target.Intact(local) && f.Target.Assets.List().Single().Id == local.Id &&
                f.Target.Profiles.BeginDraft(profile.Id).Value.AssetIds().Single() == local.Id, "repair under the local identity");
        }

        // An intact library: a repeated restore still changes nothing (all preserved, manifest bytes unchanged).
        using (var f = new Fixture())
        {
            var red = f.Source.Import(Red, "logo.png");
            f.Source.Profiles.Create("Akce", Uses(red.Id));
            byte[] backup = f.Export(f.Source);
            Check(f.Apply(f.Preview(backup, RestoreMode.Replace)).Outcome == RestoreOutcome.Committed, "first restore");
            byte[] manifest = File.ReadAllBytes(f.Target.Assets.ManifestPath);
            var again = f.Preview(backup, RestoreMode.Merge);
            Check(again.Preview.Where(p => p.TargetId == ImageConverterTransfer.AssetsTargetId).SelectMany(p => p.Changes).All(c => c.Kind == RestoreChangeKind.Preserved),
                "intact library shows changes");
            Check(f.Apply(again).Outcome == RestoreOutcome.Committed && File.ReadAllBytes(f.Target.Assets.ManifestPath).AsSpan().SequenceEqual(manifest), "repeated restore");
        }
        Evidence("icd7-p2-01-restore", rows);
    }

    private static void RestoreChangedAfterPreview()
    {
        // Intact at the preview, damaged before the apply: the candidate carries the content, so the copy is repaired.
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            using var f = new Fixture();
            var red = f.Source.Import(Red, "logo.png");
            f.Source.Profiles.Create("Akce", Uses(red.Id));
            byte[] backup = f.Export(f.Source);
            var local = f.Target.Import(Red, "logo.png", red.Id);
            var plan = f.Preview(backup, mode);
            Check(plan.Preview.Where(p => p.TargetId == ImageConverterTransfer.AssetsTargetId).SelectMany(p => p.Changes).All(c => c.Kind == RestoreChangeKind.Preserved),
                $"{mode}: intact library shows changes");
            File.WriteAllBytes(f.Target.Assets.BlobPath(local.Sha256), Red[..^3]);
            var result = f.Apply(plan);
            Check(result.Outcome == RestoreOutcome.Committed && f.Target.Intact(local), $"{mode}: copy damaged after the preview: {result.Outcome} {result.Failure?.Message}");
        }

        // A damaged copy that cannot be replaced (held open by another program): the restore stops and changes nothing.
        using (var f = new Fixture())
        {
            var red = f.Source.Import(Red, "logo.png");
            var green = f.Source.Import(Green, "label.png");
            f.Source.Profiles.Create("Akce", Uses(red.Id, green.Id));
            byte[] backup = f.Export(f.Source);
            var local = f.Target.Import(Red, "logo.png", red.Id);
            f.Target.Profiles.Create("Místní", ConverterRules.Factory);
            string blob = f.Target.Assets.BlobPath(local.Sha256);
            File.WriteAllBytes(blob, Red[..^3]);
            byte[] manifest = File.ReadAllBytes(f.Target.Assets.ManifestPath);
            byte[] profiles = File.ReadAllBytes(ImageConverterTransfer.ProfilesPath(f.Target.Directory));
            var plan = f.Preview(backup, RestoreMode.Merge);
            RestoreResult result;
            using (new FileStream(blob, FileMode.Open, FileAccess.Read, FileShare.None)) result = f.Apply(plan);
            Check(result.Outcome != RestoreOutcome.Committed, "restore with an irreparable copy committed");
            Check(File.ReadAllBytes(f.Target.Assets.ManifestPath).AsSpan().SequenceEqual(manifest) &&
                File.ReadAllBytes(ImageConverterTransfer.ProfilesPath(f.Target.Directory)).AsSpan().SequenceEqual(profiles), "a stopped restore changed documents");
            string message = result.Failure?.ToString() ?? "";
            Check(message.Contains("grafického podkladu", StringComparison.Ordinal), "unclear failure: " + message);
            Evidence("icd7-p2-01-irreparable", new { outcome = result.Outcome.ToString(), failure = result.Failure?.Message });
            // Released again, the same plan is stale or the restore repairs the copy.
            var retry = f.Apply(f.Preview(backup, RestoreMode.Merge));
            Check(retry.Outcome == RestoreOutcome.Committed && f.Target.Intact(local), "restore after the lock was released: " + retry.Failure?.Message);
        }
    }

    private static void ImportExportBackup()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        foreach (var (name, damage) in Damages)
        {
            damage(f.Source.Assets.BlobPath(red.Sha256), Red);
            var again = f.Source.Assets.ImportAsync(Red, "znovu.png", null, "Logo").GetAwaiter().GetResult();
            Check(again is { Succeeded: true, Existing: true } && again.Asset!.Id == red.Id && f.Source.Intact(red), $"repeated import, {name}: {again.Error}");
            Check(f.Source.Assets.List().Count == 1, $"repeated import, {name}: duplicate");
        }
        // A copy that cannot be replaced: the repeated import reports it; the library is unchanged.
        string blob = f.Source.Assets.BlobPath(red.Sha256);
        File.WriteAllBytes(blob, Red[..^2]);
        byte[] manifest = File.ReadAllBytes(f.Source.Assets.ManifestPath);
        PrismAssetImport locked;
        using (new FileStream(blob, FileMode.Open, FileAccess.Read, FileShare.None))
            locked = f.Source.Assets.ImportAsync(Red, "znovu.png", null, "Logo").GetAwaiter().GetResult();
        Check(!locked.Succeeded && locked.Error!.Contains("nelze uložit ani opravit", StringComparison.Ordinal) &&
            File.ReadAllBytes(f.Source.Assets.ManifestPath).AsSpan().SequenceEqual(manifest), "locked copy: " + locked.Error);

        // Export of a profile and the backup refuse a damaged copy instead of carrying it.
        var profile = f.Source.Profiles.Create("Akce", Uses(red.Id));
        Check(Throws<InvalidDataException>(() => f.Source.Services.Library.Export(profile.Id)).Message.Contains("poškozená", StringComparison.Ordinal), "export of a damaged asset");
        string backupFailure = "";
        try { f.Export(f.Source); }
        catch (Exception error) { backupFailure = error.ToString(); }
        Check(backupFailure.Contains("grafického podkladu", StringComparison.Ordinal), "backup of a damaged asset: " + backupFailure);
        File.WriteAllBytes(blob, Red);

        // Package import onto a target whose identical content is damaged: repaired, identity kept, profile imported.
        byte[] package = f.Source.Services.Library.Export(profile.Id);
        var local = f.Target.Import(Red, "místní.png");
        File.Delete(f.Target.Assets.BlobPath(local.Sha256));
        var imported = f.Target.Services.Library.Import(package);
        Check(f.Target.Intact(local) && f.Target.Assets.List().Single().Id == local.Id &&
            f.Target.Profiles.BeginDraft(imported.Id).Value.AssetIds().Single() == local.Id, "package import did not repair the copy");
        Evidence("icd7-p2-01-import", new { damages = Damages.Length, locked = locked.Error, backupFailure = backupFailure.Split('\n')[0] });
    }

    private static void PlainProfileImport()
    {
        using var f = new Fixture();
        var red = f.Source.Import(Red, "logo.png");
        var profile = f.Source.Profiles.Create("Akce", Uses(red.Id, red.Id));
        // The plain export of the profile library, as an older build or a hand-made file would carry it: no assets.
        byte[] plain = f.Source.Profiles.Export(profile.Id);
        var before = File.Exists(ImageConverterTransfer.ProfilesPath(f.Target.Directory)) ? File.ReadAllBytes(ImageConverterTransfer.ProfilesPath(f.Target.Directory)) : null;
        string message = Throws<InvalidDataException>(() => f.Target.Services.Library.Import(plain)).Message;
        Check(message.Contains("v knihovně grafiky není", StringComparison.Ordinal) && message.Contains("balíček profilu", StringComparison.Ordinal), message);
        var after = File.Exists(ImageConverterTransfer.ProfilesPath(f.Target.Directory)) ? File.ReadAllBytes(ImageConverterTransfer.ProfilesPath(f.Target.Directory)) : null;
        Check(before is null ? after is null || f.Target.Profiles.Inspect().Profiles.Count == 0 : after!.AsSpan().SequenceEqual(before), "a refused import changed the profiles");
        // With the asset in the library (same ID), the plain profile imports and works.
        f.Target.Import(Red, "logo.png", red.Id);
        var imported = f.Target.Services.Library.Import(plain);
        Check(f.Target.Profiles.BeginDraft(imported.Id).Value.AssetIds().All(id => id == red.Id), "plain import with the asset present");
        // A plain profile without graphics is unaffected, also when its JSON is not a profile (the library reports that).
        var simple = f.Source.Profiles.Create("Bez grafiky", ConverterRules.Factory);
        Check(f.Target.Services.Library.Import(f.Source.Profiles.Export(simple.Id)).Id == simple.Id, "plain profile without graphics");
        Throws<Exception>(() => f.Target.Services.Library.Import(Encoding.UTF8.GetBytes("{ not json")));
        Evidence("icd7-plain-import", new { message });
    }

    private static void AssetBudget()
    {
        using var f = new Fixture();
        var services = f.Source.Services;
        var conversions = new PrismConversionService(new(new RadimHub.Core.TaskService(), CancellationToken.None), services);
        // Two assets of 16.8 and 16.4 Mpx: each is valid, together they exceed the 32 Mpx of one conversion.
        var large = f.Source.Import(Png(4096, 4096, Color.FromArgb(128, 255, 0, 0)), "velký.png");
        var second = f.Source.Import(Png(4096, 4000, Color.Blue), "druhý.png");
        var small = f.Source.Import(Png(2000, 2000, Color.Green), "menší.png");
        ImageBatchSettings Settings(params Guid[] ids) => Uses(ids).ToSettings(ConverterBatch.Default);

        string Refusal(ImageBatchSettings settings)
        {
            try { conversions.ResolveAssetsAsync(settings).GetAwaiter().GetResult(); return ""; }
            catch (InvalidOperationException error) { return error.Message; }
        }
        string over = Refusal(Settings(large.Id, second.Id));
        Check(over.Contains("Mpx", StringComparison.Ordinal) && over.Contains("32", StringComparison.Ordinal), "over the budget: " + over);
        // Checked before anything is read or decoded: with both copies gone the refusal is still the budget.
        byte[] largeCopy = File.ReadAllBytes(f.Source.Assets.BlobPath(large.Sha256)), secondCopy = File.ReadAllBytes(f.Source.Assets.BlobPath(second.Sha256));
        File.Delete(f.Source.Assets.BlobPath(large.Sha256)); File.Delete(f.Source.Assets.BlobPath(second.Sha256));
        Check(Refusal(Settings(large.Id, second.Id)).Contains("Mpx", StringComparison.Ordinal), "budget not checked before reading");
        File.WriteAllBytes(f.Source.Assets.BlobPath(large.Sha256), largeCopy); File.WriteAllBytes(f.Source.Assets.BlobPath(second.Sha256), secondCopy);

        // Within the budget; an asset of several steps is decoded and counted once.
        var resolved = conversions.ResolveAssetsAsync(Settings(large.Id, small.Id, large.Id, large.Id)).GetAwaiter().GetResult().Pipeline!;
        Check(resolved.Assets.Count == 2 && ImageEditPipeline.DecodedPixels(resolved.Assets.Values) == 4096L * 4096 + 2000L * 2000, "shared asset counted more than once");
        // The engine refuses the same set built programmatically, without the library.
        var big = resolved.Assets[large.Id];
        var pipeline = new ImageEditPipeline([Overlay(Guid.NewGuid()), Overlay(Guid.NewGuid())]);
        var ids = pipeline.Operations.OfType<OverlayOperation>().Select(o => o.AssetId).ToArray();
        Check(pipeline.WithAssets(new Dictionary<Guid, ImageAsset> { [ids[0]] = big, [ids[1]] = big }).Assets.Count == 2, "one instance under two IDs refused");
        var other = ImageAsset.LoadAsync(largeCopy).GetAwaiter().GetResult().Asset!;
        Check(!ReferenceEquals(other, big) && Throws<ArgumentException>(() => pipeline.WithAssets(new Dictionary<Guid, ImageAsset> { [ids[0]] = big, [ids[1]] = other }))
            .Message.Contains("Mpx", StringComparison.Ordinal), "two instances over the budget accepted");

        // Cancellation while loading ends without a snapshot.
        bool cancelled = false;
        try { conversions.ResolveAssetsAsync(Settings(small.Id), new CancellationToken(true)).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "cancelled resolution completed");
        // Released settings keep the steps and drop the decoded data.
        var released = ConverterWorkspace.WithoutAssets(Settings(large.Id) with { Pipeline = resolved });
        Check(released.Pipeline!.Assets.Count == 0 && released.Pipeline.Equals(resolved), "released settings");
        Evidence("icd7-p2-02", new { over, limit = ImageEditPipeline.MaxAssetPixels });
    }

    /// <summary>A PNG of random pixels: incompressible, so its size is close to width × height × 3 bytes.</summary>
    private static byte[] NoisePng(int width, int height, int seed)
    {
        using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), System.Drawing.Imaging.ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            var bytes = new byte[data.Stride * height];
            new Random(seed).NextBytes(bytes);
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
        }
        finally { bitmap.UnlockBits(data); }
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }

    private static void FullLibraryBackup()
    {
        using var f = new Fixture();
        var assets = new List<PrismAsset>();
        for (int i = 0; i < 4; i++) assets.Add(f.Source.Import(NoisePng(1150, 1150, i), $"šum-{i}.png"));
        long total = assets.Sum(a => a.Bytes);
        Check(total > 15L * 1024 * 1024 && total <= PrismAssetLibrary.MaxTotalBytes, "library size " + total);
        // The library refuses more content; the backup carries all of it.
        var refused = f.Source.Assets.ImportAsync(NoisePng(600, 600, 9), "navíc.png", null, "Logo").GetAwaiter().GetResult();
        Check(!refused.Succeeded && refused.Error!.Contains("MiB", StringComparison.Ordinal), "library limit: " + refused.Error);
        f.Source.Profiles.Create("Vše", Uses([.. assets.Select(a => a.Id)]));
        byte[] backup = f.Export(f.Source);
        Check(backup.Length < BackupLimits.DocumentBytes, "backup size " + backup.Length);
        var plan = f.Preview(backup, RestoreMode.Replace);
        Check(plan.CanApply && f.Apply(plan).Outcome == RestoreOutcome.Committed, "restore of a full library");
        Check(assets.All(f.Target.Intact) && f.Target.Assets.List().Count == 4, "restored content");
        Evidence("icd7-backup-limit", new { libraryBytes = total, backupBytes = backup.Length, payloadLimit = BackupLimits.PayloadBytes });
    }

    private static void Evidence(string test, object value) => IcdPrismTests.AddEvidence(new { test, value });
}
