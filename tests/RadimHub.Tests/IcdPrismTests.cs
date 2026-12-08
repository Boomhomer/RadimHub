using System.Collections.Immutable;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;

/// <summary>
/// IC-D D2: the library of graphic assets of Prism, the "overlay" profile step and conversions through the shared
/// orchestration with a snapshot of the assets. Only isolated temporary data folders are used.
/// </summary>
internal static class IcdPrismTests
{
    private static readonly List<object> Evidence = [];
    private static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    internal static void AddEvidence(object value) => Evidence.Add(value);

    internal static void Register(Action<string, Action> run)
    {
        run("IC-D D2 import: real format, metadata, deduplication, unique names, originals untouched", Import);
        run("IC-D D2 import refuses invalid, oversized, animated content and respects the library limits", ImportRefusals);
        run("IC-D D2 rename and category keep the identity; names unique; manifest is strict", Metadata);
        run("IC-D D2 integrity: missing or damaged content is reported and blocks a conversion", Integrity);
        run("IC-D D2 interrupted import and orphan content are cleaned at the next write", Orphans);
        run("IC-D D2 removal is blocked by profiles, workspace, live draft and running conversions", Usage);
        run("IC-D D2 restore gate refuses library writes", Gate);
        run("IC-D D2 profile step overlay: round trip, strict values, summary, profiles without graphics unchanged", Profile);
        run("IC-D D2 conversion from a profile: Black Friday, snapshot independent of later library changes, retry", Conversion);
        run("IC-D D4 profile target size: round trip, absent when unset, strict values, lossy formats only, summary", TargetSize);
        IcdTransferTests.Register(run);
        IcdReviewPrismTests.Register(run);
        Directory.CreateDirectory("TestResults/prism-icd");
        File.WriteAllText("TestResults/prism-icd/evidence.json", JsonSerializer.Serialize(Evidence, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Root = Directory.CreateTempSubdirectory("RadimHub-ICD-").FullName;
        internal readonly TaskService Tasks = new();
        internal readonly CancellationTokenSource Lifetime = new();
        internal readonly ImageBatchTaskService Batches;
        internal readonly ImageConverterServices Services;
        internal readonly PrismConversionService Conversions;
        internal bool Frozen;
        internal Fixture()
        {
            Batches = new(Tasks, Lifetime.Token);
            Services = new(Path.Combine(Root, "data"), () => Frozen ? throw new IOException("Obnova dat právě probíhá.") : new Lease());
            Conversions = new(Batches, Services);
        }
        internal PrismAssetLibrary Library => Services.Assets;
        internal string File(string name, byte[] content)
        {
            string path = Path.GetFullPath(Path.Combine(Root, "originals", name));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllBytes(path, content);
            return path;
        }
        internal string Image(string name, int width, int height, Color color)
        {
            string path = Path.GetFullPath(Path.Combine(Root, "in", name)); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var bitmap = new Bitmap(width, height); using (var g = Graphics.FromImage(bitmap)) g.Clear(color);
            bitmap.Save(path, ImageFormat.Png); return path;
        }
        internal PrismAsset Import(byte[] content, string name, string category = "Logo")
        {
            var result = Library.ImportAsync(content, name, null, category).GetAwaiter().GetResult();
            Check(result.Succeeded, result.Error ?? "");
            return result.Asset!;
        }
        public void Dispose()
        {
            Lifetime.Cancel();
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        private sealed class Lease : IDisposable { public void Dispose() { } }
    }

    /// <summary>PNG of a solid colour; alpha below 255 makes it translucent.</summary>
    internal static byte[] Png(int width, int height, Color color)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap)) g.Clear(color);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static byte[] Jpeg(int width, int height, Color color)
    {
        using var bitmap = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bitmap)) g.Clear(color);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Jpeg);
        return stream.ToArray();
    }

    private static void Import()
    {
        using var f = new Fixture();
        string logo = f.File("Logo firmy.png", Png(40, 20, Color.FromArgb(128, 255, 0, 0)));
        string photo = f.File("foto.jpg", Jpeg(30, 30, Color.Blue));
        string copy = f.File("jiný název.png", System.IO.File.ReadAllBytes(logo));
        string before = Hash(logo);
        var results = f.Library.ImportFilesAsync([logo, photo, copy], "Logo").GetAwaiter().GetResult();
        Check(results.Count == 3 && results.All(r => r.Succeeded), string.Join("; ", results.Select(r => r.Error)));
        var a = results[0].Asset!;
        Check(!results[0].Existing && a.Name == "Logo firmy" && a.Category == "Logo" && a.OriginalName == "Logo firmy.png" &&
            a.Format == ImageFileFormat.Png && a.Width == 40 && a.Height == 20 && a.HasAlpha && a.Bytes == new FileInfo(logo).Length &&
            a.Sha256 == ImageAsset.HashOf(System.IO.File.ReadAllBytes(logo)) && a.ImportedUtc.Kind == DateTimeKind.Utc, "metadata " + a);
        Check(results[1].Asset!.Format == ImageFileFormat.Jpeg && !results[1].Asset!.HasAlpha, "jpeg");
        Check(results[2].Existing && results[2].Asset!.Id == a.Id, "identical content was not reused");
        Check(Hash(logo) == before && System.IO.File.Exists(logo), "the original changed");
        using (new FileStream(logo, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } // not left open
        Check(Directory.GetFiles(f.Library.BlobDirectory).Length == 2 && f.Library.List().Count == 2, "redundant copy");
        Check(System.IO.File.ReadAllBytes(f.Library.BlobPath(a.Sha256)).AsSpan().SequenceEqual(System.IO.File.ReadAllBytes(logo)), "stored content differs");
        string manifest = System.IO.File.ReadAllText(f.Library.ManifestPath);
        Check(!manifest.Contains(Path.GetDirectoryName(logo)!.Replace("\\", "\\\\"), StringComparison.OrdinalIgnoreCase) &&
            !manifest.Contains("originals", StringComparison.OrdinalIgnoreCase), "a user path was stored");
        // Same original name with different content: a second, numbered name.
        var second = f.Import(Png(40, 20, Color.Green), "Logo firmy.png");
        Check(second.Name == "Logo firmy (2)" && second.Id != a.Id, "name " + second.Name);
        // The extension does not decide the format.
        var renamed = f.Import(Jpeg(10, 10, Color.Yellow), "obrázek.png");
        Check(renamed.Format == ImageFileFormat.Jpeg, "format from the extension");
        Evidence.Add(new { test = "icd-d2-import", assets = f.Library.List().Count });
    }

    private static void ImportRefusals()
    {
        using var f = new Fixture();
        void Refused(byte[] content, string name, string expected)
        {
            var result = f.Library.ImportAsync(content, name, null, "Logo").GetAwaiter().GetResult();
            Check(!result.Succeeded && result.Error!.Contains(expected, StringComparison.OrdinalIgnoreCase), $"{name}: {result.Error}");
        }
        Refused(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'/>"), "logo.svg", "formát");
        Refused(Encoding.UTF8.GetBytes("not an image, just text pretending"), "fake.png", "formát");
        Refused(Png(4097, 2, Color.Red), "wide.png", "limit");
        Refused(Png(10, 10, Color.Red), "bad<name>.png", "název");
        var big = f.File("big.png", new byte[ImageAssetLimits.DefaultMaxEncodedBytes + 1]);
        var bigResult = f.Library.ImportFilesAsync([big, Path.Combine(f.Root, "missing.png")], "Logo").GetAwaiter().GetResult();
        Check(!bigResult[0].Succeeded && bigResult[0].Error!.Contains("MiB") && !bigResult[1].Succeeded && bigResult[1].Error!.Contains("nelze přečíst"),
            string.Join("; ", bigResult.Select(r => r.Error)));
        {
            // A GIF with two frames.
            using var frames = new ImageMagick.MagickImageCollection();
            frames.Add(new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, 8, 8)); frames.Add(new ImageMagick.MagickImage(ImageMagick.MagickColors.Blue, 8, 8));
            foreach (var frame in frames) frame.AnimationDelay = 10;
            using var gif = new MemoryStream(); frames.Write(gif, ImageMagick.MagickFormat.Gif);
            Refused(gif.ToArray(), "anim.gif", "animovaný");
        }
        Check(f.Library.List().Count == 0 && !Directory.Exists(f.Library.BlobDirectory) || Directory.GetFiles(f.Library.BlobDirectory).Length == 0,
            "a refused file left content");
        // Library limits: the count is checked before any content is written.
        var manifest = new PrismAssetManifest(PrismAssetManifest.DocumentFormat, 1, Enumerable.Range(0, PrismAssetLibrary.MaxAssets).Select(i =>
            new PrismAsset(Guid.NewGuid(), $"a{i}", "Logo", $"a{i}.png", ImageFileFormat.Png, 1, 1, 1, false, DateTime.UtcNow,
                Convert.ToHexStringLower(SHA256.HashData(BitConverter.GetBytes(i))))).ToImmutableArray());
        Directory.CreateDirectory(f.Library.Root);
        System.IO.File.WriteAllBytes(f.Library.ManifestPath, PrismAssetLibrary.Encode(manifest));
        Refused(Png(5, 5, Color.Red), "one-more.png", "nejvýše");
    }

    private static void Metadata()
    {
        using var f = new Fixture();
        var a = f.Import(Png(10, 10, Color.Red), "a.png");
        var b = f.Import(Png(10, 10, Color.Blue), "b.png");
        var renamed = f.Library.Rename(a.Id, "  Černé logo  ");
        Check(renamed.Id == a.Id && renamed.Sha256 == a.Sha256 && renamed.Name == "Černé logo", "rename");
        bool refused = false;
        try { f.Library.Rename(b.Id, "ČERNÉ LOGO"); } catch (InvalidOperationException) { refused = true; }
        Check(refused, "a duplicate name differing in case was accepted");
        Check(f.Library.Rename(a.Id, "černé LOGO").Name == "černé LOGO", "own name in another case");
        Check(f.Library.SetCategory(a.Id, "vodoznak").Category == "Vodoznak" && f.Library.SetCategory(b.Id, "Kampaně 2026").Category == "Kampaně 2026",
            "categories");
        foreach (string bad in new[] { "", "   ", new string('x', 41), "a\tb" })
        {
            bool rejected = false;
            try { f.Library.SetCategory(a.Id, bad); } catch (ArgumentException) { rejected = true; }
            Check(rejected, $"category '{bad}' accepted");
        }
        // Strict manifest: unknown members, a newer version, duplicate names and invalid hashes are refused.
        string json = System.IO.File.ReadAllText(f.Library.ManifestPath);
        void Bad(string text, string label)
        {
            bool failed = false;
            try { PrismAssetLibrary.Decode(Encoding.UTF8.GetBytes(text)); } catch (InvalidDataException) { failed = true; }
            Check(failed, label);
        }
        Bad(json.Replace("\"formatVersion\": 1", "\"formatVersion\": 2"), "newer version");
        Bad(json.Replace("\"hasAlpha\"", "\"unknown\": 1, \"hasAlpha\""), "unknown member");
        Check(json.Contains("\"name\": \"b\""), "name b");
        Bad(json.Replace("\"name\": \"b\"", "\"name\": " + JsonSerializer.Serialize("ČERNÉ logo")), "duplicate name");
        Bad(json.Replace(b.Sha256, b.Sha256.ToUpperInvariant()), "upper-case hash");
        Bad(json.Replace("\"originalName\": \"b.png\"", "\"originalName\": \"C:\\\\x\\\\b.png\""), "path as original name");
        Check(PrismAssetLibrary.Decode(Encoding.UTF8.GetBytes(json)).Assets.Length == 2, "valid manifest refused");
    }

    private static void Integrity()
    {
        using var f = new Fixture();
        var asset = f.Import(Png(20, 10, Color.Red), "logo.png");
        Check(f.Library.LoadAsync(asset.Id).GetAwaiter().GetResult().Sha256 == asset.Sha256, "load");
        string blob = f.Library.BlobPath(asset.Sha256);
        byte[] original = System.IO.File.ReadAllBytes(blob);
        string Reason(Action damage)
        {
            damage();
            try { f.Library.LoadAsync(asset.Id).GetAwaiter().GetResult(); return ""; }
            catch (InvalidDataException error) { return error.Message; }
            finally { System.IO.File.WriteAllBytes(blob, original); }
        }
        Check(Reason(() => { var b = (byte[])original.Clone(); b[^5] ^= 0xFF; System.IO.File.WriteAllBytes(blob, b); }).Contains("poškozená"), "damaged content");
        Check(Reason(() => System.IO.File.WriteAllBytes(blob, original[..^1])).Contains("poškozená"), "truncated content");
        Check(Reason(() => System.IO.File.Delete(blob)).Contains("chybí"), "missing content");
        Check(f.Library.LoadAsync(Guid.NewGuid()).ContinueWith(t => t.Exception?.InnerException is InvalidDataException).GetAwaiter().GetResult(), "unknown asset");
        // A conversion with a damaged asset does not start.
        System.IO.File.Delete(blob);
        var settings = Settings(f, Overlay(asset.Id));
        string? reason = null;
        try { f.Conversions.ResolveAssetsAsync(settings).GetAwaiter().GetResult(); }
        catch (InvalidOperationException error) { reason = error.Message; }
        Check(reason?.Contains("chybí") == true, "conversion with a missing asset: " + reason);
        bool refused = false;
        try { f.Conversions.Start(new([new(f.Image("x.png", 10, 10, Color.White))], settings)); } catch (InvalidOperationException) { refused = true; }
        Check(refused && !Directory.Exists(Path.Combine(f.Root, "out")), "unresolved start");
    }

    private static void Orphans()
    {
        using var f = new Fixture();
        f.Library.StepForTest = step => { if (step == "after-blob") throw new IOException("simulated crash"); };
        var failed = f.Library.ImportAsync(Png(10, 10, Color.Red), "a.png", null, "Logo").GetAwaiter().GetResult();
        Check(!failed.Succeeded && f.Library.List().Count == 0 && Directory.GetFiles(f.Library.BlobDirectory, "*.bin").Length == 1, "interrupted import");
        f.Library.StepForTest = null;
        System.IO.File.WriteAllBytes(Path.Combine(f.Library.BlobDirectory, new string('a', 64) + ".bin.0123.tmp"), [1, 2, 3]);
        var next = f.Import(Png(10, 10, Color.Blue), "b.png");
        var files = Directory.GetFiles(f.Library.BlobDirectory).Select(Path.GetFileName).ToArray();
        Check(files.SequenceEqual([next.Sha256 + ".bin"]), "orphans left: " + string.Join(", ", files));
        // Importing the interrupted content again works and stores it once.
        var again = f.Import(Png(10, 10, Color.Red), "a.png");
        Check(f.Library.List().Count == 2 && Directory.GetFiles(f.Library.BlobDirectory).Length == 2 && again.Name == "a", "re-import");
    }

    private static void Usage()
    {
        using var f = new Fixture();
        var used = f.Import(Png(10, 10, Color.Red), "used.png");
        var free = f.Import(Png(10, 10, Color.Blue), "free.png");
        var profile = f.Services.Profiles!.Create("Akce", WithOverlay(ConverterRules.Factory, Overlay(used.Id) with { Enabled = false }));
        string Blocked(Guid id)
        {
            try { f.Library.Remove(id); return ""; } catch (InvalidOperationException error) { return error.Message; }
        }
        Check(Blocked(used.Id).Contains("profil „Akce“"), "profile use (even of a disabled step) did not block");
        f.Services.Profiles.Remove(profile.Id);
        var state = new ConverterState(WithOverlay(ConverterRules.Factory, Overlay(used.Id)), ConverterBatch.Default, new());
        string workspace = Path.Combine(f.Services.DataDirectory, ConverterSettingsStore.FileName);
        System.IO.File.WriteAllBytes(workspace, ConverterSettingsStore.Encode(state));
        Check(Blocked(used.Id).Contains("pracovní nastavení"), "workspace use did not block");
        System.IO.File.Delete(workspace);
        using (f.Services.AssetUsage.RegisterDraft(() => [used.Id]))
            Check(Blocked(used.Id).Contains("neuložené změny"), "live draft did not block");
        using (f.Services.AssetUsage.RegisterConversion([used.Id]))
            Check(Blocked(used.Id).Contains("probíhající konverze"), "running conversion did not block");
        // An unreadable profile library cannot be verified, so it blocks too.
        string library = RadimHub.Profiles.ProfileStore<ConverterProfile>.PathOf(f.Services.DataDirectory, ConverterRules.Family);
        System.IO.File.WriteAllText(library, "{ broken");
        Check(Blocked(free.Id).Contains("nelze ověřit"), "unverifiable use did not block");
        System.IO.File.Delete(library);
        Check(Blocked(free.Id) == "" && Blocked(used.Id) == "", "unused assets were not removed");
        Check(f.Library.List().Count == 0 && Directory.GetFiles(f.Library.BlobDirectory).Length == 0, "removed content left");
        // A real conversion registers its assets until it ends.
        var asset = f.Import(Png(10, 10, Color.Red), "run.png");
        var inputs = Enumerable.Range(0, 24).Select(i => new ImageBatchInput(f.Image($"r{i}.png", 1200, 900, Color.White))).ToImmutableArray();
        var session = f.Conversions.StartAsync(new(inputs, Settings(f, Overlay(asset.Id)))).GetAwaiter().GetResult();
        bool sawRunning = !session.Completion.IsCompleted && f.Library.Usage(asset.Id).Any(u => u.Contains("probíhající"));
        var result = session.Completion.WaitAsync(TimeSpan.FromSeconds(180)).GetAwaiter().GetResult();
        Check(result.Items.All(i => i.State == BatchItemState.Completed), "batch failed");
        var spin = System.Diagnostics.Stopwatch.StartNew();
        while (f.Library.Usage(asset.Id).Count > 0 && spin.ElapsedMilliseconds < 2000) Thread.Sleep(10);
        Check(f.Library.Usage(asset.Id).Count == 0, "registration outlived the conversion");
        Evidence.Add(new { test = "icd-d2-usage", runningUseObserved = sawRunning });
    }

    private static void Gate()
    {
        using var f = new Fixture();
        var asset = f.Import(Png(10, 10, Color.Red), "a.png");
        f.Frozen = true;
        var refused = f.Library.ImportAsync(Png(10, 10, Color.Blue), "b.png", null, "Logo").GetAwaiter().GetResult();
        Check(!refused.Succeeded && refused.Error!.Contains("Obnova"), "import during restore: " + refused.Error);
        bool blocked = false;
        try { f.Library.Rename(asset.Id, "x"); } catch (IOException) { blocked = true; }
        Check(blocked && f.Library.List().Single().Name == "a", "rename during restore");
        f.Frozen = false;
        Check(f.Library.Rename(asset.Id, "x").Name == "x", "rename after restore");
    }

    internal static OverlayOperation Overlay(Guid assetId) => new(Guid.NewGuid(), assetId)
    {
        SizeMode = OverlaySizeMode.PercentOfImage, Percent = 30, Reference = OverlayReference.ShorterSide, Measured = OverlayDimension.Width,
        Anchor = CropAnchor.BottomLeft, OffsetUnit = GeometryUnit.Percent, OffsetX = 3, OffsetY = 3, OffsetReference = OverlayOffsetReference.ShorterSide,
    };

    internal static ConverterProfile WithOverlay(ConverterProfile profile, params OverlayOperation[] overlays) =>
        profile with { Operations = profile.Operations.AddRange(overlays.Select(ConverterOperation.Of)) };

    private static ImageBatchSettings Settings(Fixture f, params OverlayOperation[] overlays)
    {
        var profile = WithOverlay(ConverterRules.Factory, overlays) with
        {
            Conversion = ConverterRules.Factory.Conversion with { Format = ImageFileFormat.Png },
            Output = new(BatchOutputMode.CommonDirectory, Path.Combine(f.Root, "out"), "Converted", false, BatchCollisionPolicy.Number)
        };
        return profile.ToSettings(ConverterBatch.Default);
    }

    private static void Profile()
    {
        using var f = new Fixture();
        var id = Guid.NewGuid();
        var step = Overlay(id) with { Opacity = 70, Filter = ResampleFilter.Mitchell, Overflow = OverlayOverflow.Clip };
        var value = WithOverlay(ConverterRules.Factory, step, Overlay(id) with { SizeMode = OverlaySizeMode.Pixels, Percent = 0, Reference = OverlayReference.ImageWidth, Width = 120, Enabled = false });
        var info = f.Services.Profiles!.Create("Grafika", value);
        var read = f.Services.Profiles.BeginDraft(info.Id).Value;
        Check(read == value && read.Pipeline().Operations.OfType<OverlayOperation>().First() == step with { Id = step.Id }, "round trip");
        string exported = Encoding.UTF8.GetString(f.Services.Profiles.Export(info.Id));
        Check(exported.Contains("\"type\": \"overlay\"") && exported.Contains("\"assetId\": \"" + id) && exported.Contains("\"anchor\": \"BottomLeft\""), "stored form");
        Check(!exported.Contains(":\\\\") && !exported.Contains("sha256"), "a path or content in the profile");
        // Profiles without graphics keep their exact bytes; an IC-C step never gets an "overlay" member.
        string factory = JsonSerializer.Serialize(ConverterRules.Factory, ConverterSettingsStore.Wire);
        Check(!factory.Contains("overlay", StringComparison.OrdinalIgnoreCase), "overlay member written for a profile without graphics");
        // Invalid values are refused even in a disabled step; an operation with two parameter sets is refused.
        foreach (var bad in new[] { step with { Opacity = 101, Enabled = false }, step with { AssetId = Guid.Empty }, step with { SizeMode = OverlaySizeMode.Pixels } })
        {
            bool refused = false;
            try { ConverterRules.ValidateProfile(WithOverlay(ConverterRules.Factory, bad)); } catch (InvalidDataException) { refused = true; }
            Check(refused, "invalid overlay accepted");
        }
        var mixed = ConverterOperation.Of(step) with { Border = new(GeometryUnit.Pixels, new(1, 1, 1, 1), new(0, 0, 0, 255)) };
        Check(!mixed.Complete, "two parameter sets accepted");
        string summary = ImageConverterServices.Summary(value);
        Check(summary.Contains("grafika šířka 30 % kratší strany, vlevo dole, odsazení 3 / 3 % kratší strany, krytí 70 %, přesah oříznout") &&
            summary.Contains("(vypnuto)"), summary);
        // An unknown step type is refused, never skipped (the same rule an older build applies to "overlay").
        string unknown = exported.Replace("\"type\": \"overlay\"", "\"type\": \"overlayV9\"");
        bool rejected = false;
        try { f.Services.Profiles.Import(Encoding.UTF8.GetBytes(unknown), RadimHub.Profiles.ProfileImportMode.Copy); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "unknown step type imported");
    }

    private static void TargetSize()
    {
        using var f = new Fixture();
        var target = new ConverterTargetSize(250_000, 40, null, true, 50, TargetSizePolicy.Fail);
        var jpeg = ConverterRules.Factory with { Conversion = ConverterRules.Factory.Conversion with { Format = ImageFileFormat.Jpeg, Quality = 90 } };
        var value = jpeg with { Conversion = jpeg.Conversion with { TargetSize = target } };
        ConverterRules.ValidateProfile(value);
        var info = f.Services.Profiles!.Create("Do 250 kB", value);
        Check(f.Services.Profiles.BeginDraft(info.Id).Value == value, "round trip");
        string exported = Encoding.UTF8.GetString(f.Services.Profiles.Export(info.Id));
        Check(exported.Contains("\"targetSize\": {") && exported.Contains("\"maxBytes\": 250000") && exported.Contains("\"policy\": \"Fail\"") &&
            exported.Contains("\"maxQuality\": null"), "stored form: " + exported);
        // Absent unless set: a profile without it keeps its exact form.
        Check(!JsonSerializer.Serialize(jpeg, ConverterSettingsStore.Wire).Contains("targetSize", StringComparison.OrdinalIgnoreCase), "member written when unset");
        // The engine settings carry it; the model round trip keeps it.
        var settings = value.ToSettings(ConverterBatch.Default);
        Check(settings.TargetSize == new ImageTargetSize { MaxBytes = 250_000, MinQuality = 40, AllowDownscale = true, MinScalePercent = 50, Policy = TargetSizePolicy.Fail },
            "engine settings: " + settings.TargetSize);
        Check(ConverterProfile.From(settings) == value && jpeg.ToSettings(ConverterBatch.Default).TargetSize is null, "model round trip");
        // Strict values; a lossless or unsupported format refuses it.
        foreach (var bad in new[]
        {
            value with { Conversion = value.Conversion with { Format = ImageFileFormat.Png } },
            value with { Conversion = value.Conversion with { Format = ImageFileFormat.WebP, WebPLossless = true } },
            value with { Conversion = value.Conversion with { TargetSize = target with { MaxBytes = 10 } } },
            value with { Conversion = value.Conversion with { TargetSize = target with { MinQuality = 0 } } },
            value with { Conversion = value.Conversion with { TargetSize = target with { MinQuality = 95 } } },
            value with { Conversion = value.Conversion with { TargetSize = target with { MinScalePercent = 0 } } },
            value with { Conversion = value.Conversion with { TargetSize = target with { Policy = (TargetSizePolicy)9 } } },
        })
        {
            bool refused = false;
            try { ConverterRules.ValidateProfile(bad); } catch (InvalidDataException) { refused = true; }
            Check(refused, "invalid target accepted: " + bad.Conversion);
        }
        string unknownPolicy = exported.Replace("\"policy\": \"Fail\"", "\"policy\": \"Shrink\"");
        bool rejected = false;
        try { f.Services.Profiles.Import(Encoding.UTF8.GetBytes(unknownPolicy), RadimHub.Profiles.ProfileImportMode.Copy); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "unknown policy imported");
        // The panel keeps it only for a format that can use it.
        Check(ConverterRules.Effective(settings).Conversion.TargetSize == target, "effective lost the target");
        Check(ConverterRules.Effective(settings with { Conversion = settings.Conversion with { Format = ImageFileFormat.Png } }).Conversion.TargetSize is null,
            "effective kept a target for PNG");
        var culture = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
        string summary = ImageConverterServices.Summary(value);
        Check(summary.Contains("kvalita 90 · soubor nejvýše 250 kB (kvalita 40–90, zmenšení až na 50 %, jinak chyba)"), summary);
        Check(ImageConverterServices.SizeText(1_500_000, culture) == "1,5 MB" && ImageConverterServices.SizeText(2_000_000, culture) == "2 MB" &&
            ImageConverterServices.SizeText(1234, culture).EndsWith(" B", StringComparison.Ordinal), "size text");
        Evidence.Add(new { test = "icd-d4-profile", summary });
    }

    private static void Conversion()
    {
        using var f = new Fixture();
        var asset = f.Import(Png(400, 100, Color.Red), "black-friday.png", "Štítek");
        var profile = f.Services.Profiles!.Create("Black Friday", WithOverlay(ConverterRules.Factory, Overlay(asset.Id)) with
        {
            Conversion = ConverterRules.Factory.Conversion with { Format = ImageFileFormat.Png },
            Output = new(BatchOutputMode.CommonDirectory, Path.Combine(f.Root, "out"), "Converted", false, BatchCollisionPolicy.Number)
        });
        var sizes = new[] { (1000, 1000), (800, 1200), (1920, 1080) };
        var inputs = sizes.Select((s, i) => new ImageBatchInput(f.Image($"bf{i}.png", s.Item1, s.Item2, Color.White))).ToImmutableArray();
        var settings = f.Conversions.ResolveAssetsAsync(f.Conversions.SettingsFromProfile(profile.Id)).GetAwaiter().GetResult();
        Check(settings.Pipeline!.Assets.Count == 1 && settings.Pipeline.Assets[asset.Id].Sha256 == asset.Sha256, "resolution");
        // Snapshot: the library changes after resolution (rename, removal of the step, removal of the asset) do not matter.
        f.Library.Rename(asset.Id, "přejmenováno");
        f.Services.Profiles.Remove(profile.Id);
        f.Library.Remove(asset.Id);
        Check(f.Library.List().Count == 0, "asset not removed");
        var session = f.Conversions.Start(new(inputs, settings));
        var result = session.Completion.WaitAsync(TimeSpan.FromSeconds(120)).GetAwaiter().GetResult();
        Check(result.Items.All(i => i.State == BatchItemState.Completed), string.Join("; ", result.Items.Select(i => i.Error?.Message)));
        var rows = new List<object>();
        for (int i = 0; i < sizes.Length; i++)
        {
            var (W, H) = sizes[i];
            int s = Math.Min(W, H), w = (int)Math.Round(0.3 * s, MidpointRounding.AwayFromZero), h = (int)Math.Round(w / 4.0, MidpointRounding.AwayFromZero);
            int offset = (int)Math.Round(0.03 * s, MidpointRounding.AwayFromZero);
            using var output = new Bitmap(result.Items[i].Image!.OutputPath!);
            bool Red(int x, int y) { var c = output.GetPixel(x, y); return c.R > 200 && c.G < 60 && c.B < 60; }
            Check(Red(offset, H - offset - 1) && Red(offset + w - 1, H - offset - h) && !Red(offset - 1, H - offset - 1) &&
                !Red(offset, H - offset) && !Red(offset + w, H - offset - 1) && !Red(offset, H - offset - h - 1), $"{W}×{H}: wrong placement");
            rows.Add(new { imageWidth = W, imageHeight = H, graphicWidth = w, graphicHeight = h, offset });
        }
        // A retry keeps the snapshot.
        var retry = session.Request with { Inputs = [inputs[0]] };
        Check(retry.Settings.Pipeline!.Assets.ContainsKey(asset.Id), "retry lost the assets");
        // A profile naming an asset that is not in the library does not start, with the reason.
        string? reason = null;
        try { f.Conversions.StartAsync(new(inputs, Settings(f, Overlay(Guid.NewGuid())))).GetAwaiter().GetResult(); }
        catch (InvalidOperationException error) { reason = error.Message; }
        Check(reason?.Contains("v knihovně není") == true, "unknown asset: " + reason);
        // Settings without graphics are not touched.
        var plain = ConverterRules.Factory.ToSettings(ConverterBatch.Default);
        Check(ReferenceEquals(f.Conversions.ResolveAssetsAsync(plain).GetAwaiter().GetResult(), plain), "plain settings changed");
        Evidence.Add(new { test = "icd-d2-black-friday", rows });
    }
}
