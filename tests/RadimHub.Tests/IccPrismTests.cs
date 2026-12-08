using System.Collections.Immutable;
using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Profiles;
using RadimHub.Restore;

/// <summary>
/// IC-C: the Prism profile v2 extended compatibly – geometry values written only when used, profiles of IC-B unchanged in
/// bytes and results, inconsistent or unknown values refused, the IC-B shape of the record refusing new values.
/// </summary>
internal static class IccPrismTests
{
    private static readonly List<object> Evidence = [];

    internal static void Register(Action<string, Action> run)
    {
        run("IC-C profile: an IC-B profile reads and writes byte for byte and gives the same engine settings", LegacyProfile);
        run("IC-C profile: geometry values round-trip and are written only when used", NewValues);
        run("IC-C profile: inconsistent geometry values are refused", Inconsistent);
        run("IC-C profile: the IC-B shape of a resize step refuses every new value instead of ignoring it", OlderShape);
        run("IC-C profile: step texts for the list and the library", Texts);
        run("IC-C profile: crop, automatic crop, canvas and border steps round-trip; incomplete or foreign parameters are refused", Operations);
        run("IC-C backup: IC-C steps go into a backup and come back unchanged", Backup);
        run("IC-C batch: a profile with IC-C steps converts through PrismConversionService without the Prism screen", Batch);
        Directory.CreateDirectory("TestResults/prism-icc");
        File.WriteAllText("TestResults/prism-icc/evidence.json", JsonSerializer.Serialize(Evidence, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static readonly JsonSerializerOptions Payload = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };

    private static ConverterProfile Profile(params ImageEditOperation[] steps) =>
        ConverterRules.Factory with { Operations = [.. steps.Select(ConverterOperation.Of)] };

    private static ResizeOperation Resize(ImageResizeOptions resize, Guid? id = null) => new(id ?? Guid.NewGuid(), resize);

    /// <summary>The payload of a profile as IC-B wrote it: every resize field, Pad with a hidden anchor.</summary>
    private static string LegacyPayload(Guid trimId, Guid resizeId, string resize) => $$$"""
        {"conversion":{"format":"Jpeg","quality":85,"tiffCompression":"Lzw","pngCompression":6,"webPLossless":false,"jpegProgressive":false,"avifSpeed":8,"gifColors":256,"jpegBackground":{"r":255,"g":255,"b":255,"a":255},"metadata":"Remove","preserveGps":false},
         "operations":[{"id":"{{{trimId}}}","type":"whiteBorderTrim","enabled":true,"resize":null,"trim":{"threshold":245,"padding":1}},
                       {"id":"{{{resizeId}}}","type":"resize","enabled":true,"resize":{{{resize}}},"trim":null}],
         "output":{"mode":"ConvertedBesideSource","directory":null,"subfolder":"Converted","rememberTree":false,"collision":"Number"}}
        """;

    private static string Compact(string json) => JsonNode.Parse(json)!.ToJsonString();

    private static void LegacyProfile()
    {
        var resizes = new[]
        {
            """{"mode":"Pad","width":400,"height":300,"percent":null,"allowUpscale":false,"anchor":"TopLeft","paddingColor":{"r":0,"g":0,"b":0,"a":0}}""",
            """{"mode":"FillCrop","width":200,"height":200,"percent":null,"allowUpscale":true,"anchor":"BottomRight","paddingColor":{"r":255,"g":255,"b":255,"a":255}}""",
            """{"mode":"Fit","width":1000,"height":1000,"percent":null,"allowUpscale":false,"anchor":"Center","paddingColor":{"r":255,"g":255,"b":255,"a":255}}""",
        };
        int compared = 0;
        foreach (string resize in resizes)
        foreach (bool defaultIds in new[] { true, false })
        {
            Guid trimId = defaultIds ? ConverterRules.DefaultTrimId : Guid.NewGuid(), resizeId = defaultIds ? ConverterRules.DefaultResizeId : Guid.NewGuid();
            string json = LegacyPayload(trimId, resizeId, resize);
            var profile = ConverterRules.Family.Read(JsonDocument.Parse(json).RootElement);
            ConverterRules.ValidateProfile(profile);
            var step = (ResizeOperation)profile.Pipeline().Operations[1];
            Check(step.Filter == ResampleFilter.Lanczos && step.Ratio is null && step.PadAnchor == CropAnchor.Center, "Legacy step changed: " + step);
            var settings = profile.ToSettings(ConverterBatch.Default);
            Check(defaultIds == settings.Pipeline is null, "Default order is not passed as fixed options");
            string written = ConverterRules.Family.Encode(profile).GetRawText();
            // A stored profile is written back byte for byte, also after a round trip through the engine model; the stored
            // anchor of Pad keeps its value and still has no effect (the placement of Pad is the separate padAnchor).
            Check(written == Compact(json), $"Written differently:\n{written}\n{Compact(json)}");
            var rebuilt = ConverterProfile.From(settings);
            Check(rebuilt == profile && ConverterRules.Family.Encode(rebuilt).GetRawText() == Compact(json), "Round trip changed the profile");
            compared++;
        }
        // A Pad of fixed options with any stored anchor stays the (centred) default order: Synapse and legacy workspaces.
        var fixedPad = ConverterProfile.From(new ImageBatchSettings
        {
            Conversion = new() { Resize = new() { Mode = ImageResizeMode.Pad, Width = 50, Height = 50, Anchor = CropAnchor.BottomRight } }
        });
        Check(fixedPad.ToSettings(ConverterBatch.Default) is { Pipeline: null, Conversion.Resize.Anchor: CropAnchor.BottomRight }, "Fixed Pad left the fixed options");
        Evidence.Add(new { test = "icc-profile-legacy", compared });
    }

    private static void NewValues()
    {
        var plain = Profile(Resize(new() { Mode = ImageResizeMode.Fit, Width = 10, Height = 10 }));
        string plainText = ConverterRules.Family.Encode(plain).GetRawText();
        foreach (string field in new[] { "\"filter\"", "\"padAnchor\"", "\"ratio\"", "\"fit\"" })
            Check(!plainText.Contains(field), "Default value written: " + field);

        var steps = new ImageEditOperation[]
        {
            Resize(new() { Mode = ImageResizeMode.Pad, Width = 10, Height = 20, PaddingColor = new(1, 2, 3, 4) }) with { Filter = ResampleFilter.NearestNeighbor, PadAnchor = CropAnchor.Bottom },
            Resize(new() { Mode = ImageResizeMode.Cover, Width = 300, Height = 300 }),
            Resize(new() { Mode = ImageResizeMode.Stretch, Width = 30, Height = 40, AllowUpscale = true }) with { Filter = ResampleFilter.Bilinear },
            Resize(new() { Mode = ImageResizeMode.AspectRatio, Width = 1600, Anchor = CropAnchor.TopRight }) with { Ratio = new(16, 9), Fit = AspectFit.Pad },
            Resize(new() { Mode = ImageResizeMode.AspectRatio }) with { Ratio = new(1.91, 1) },
            Resize(new() { Mode = ImageResizeMode.FillCrop, Width = 5, Height = 5, Anchor = CropAnchor.Left }),
        };
        var profile = Profile(steps);
        ConverterRules.ValidateProfile(profile);
        var element = ConverterRules.Family.Encode(profile);
        string text = element.GetRawText();
        Check(text.Contains("\"padAnchor\":\"Bottom\"") && text.Contains("\"filter\":\"NearestNeighbor\"") && text.Contains("\"ratio\":{\"width\":16,\"height\":9}") &&
            text.Contains("\"fit\":\"Pad\"") && text.Contains("\"mode\":\"Cover\"") && text.Contains("\"anchor\":\"Left\""), text);
        var back = ConverterRules.Family.Read(element);
        Check(back == profile && back.Pipeline().Equals(new ImageEditPipeline(steps)), "Steps do not round-trip");
        var settings = back.ToSettings(ConverterBatch.Default);
        Check(settings.Pipeline is not null && new ImageProcessor().ValidateOptions(settings.Conversion, settings.Pipeline) is null);
        // The default order with an IC-C value stays a pipeline: fixed options cannot carry it.
        foreach (var resize in new ResizeOperation[]
        {
            Resize(new() { Mode = ImageResizeMode.Pad, Width = 9, Height = 9 }, ConverterRules.DefaultResizeId) with { PadAnchor = CropAnchor.Top },
            Resize(new() { Mode = ImageResizeMode.Fit, Width = 9, Height = 9 }, ConverterRules.DefaultResizeId) with { Filter = ResampleFilter.Mitchell },
            Resize(new() { Mode = ImageResizeMode.Cover, Width = 9, Height = 9 }, ConverterRules.DefaultResizeId),
            Resize(new() { Mode = ImageResizeMode.FillCrop, Width = 9, Height = 9, Anchor = CropAnchor.Right }, ConverterRules.DefaultResizeId),
        })
        {
            var p = Profile(new WhiteBorderTrimOperation(ConverterRules.DefaultTrimId, false), resize);
            Check(p.ToSettings(ConverterBatch.Default).Pipeline is not null, "Collapsed to fixed options: " + resize);
        }
        Evidence.Add(new { test = "icc-profile-new-values", length = text.Length });
    }

    private static void Inconsistent()
    {
        var fit = ConverterOperation.Of(Resize(new() { Mode = ImageResizeMode.Fit, Width = 10, Height = 10 }));
        var aspect = ConverterOperation.Of(Resize(new() { Mode = ImageResizeMode.AspectRatio }) with { Ratio = new(1, 1) });
        var cases = new (string Name, ConverterOperation Step)[]
        {
            ("pad anchor on Fit", fit with { Resize = fit.Resize! with { PadAnchor = CropAnchor.Top } }),
            ("explicit centre pad anchor", fit with { Resize = fit.Resize! with { Mode = ImageResizeMode.Pad, PadAnchor = CropAnchor.Center } }),
            ("explicit default filter", fit with { Resize = fit.Resize! with { Filter = ResampleFilter.Lanczos } }),
            ("ratio on Fit", fit with { Resize = fit.Resize! with { Ratio = new(1, 1) } }),
            ("strategy on Fit", fit with { Resize = fit.Resize! with { Fit = AspectFit.Pad } }),
            ("aspect without ratio", aspect with { Resize = aspect.Resize! with { Ratio = null } }),
            ("explicit default strategy", aspect with { Resize = aspect.Resize! with { Fit = AspectFit.Crop } }),
            ("unknown filter", fit with { Resize = fit.Resize! with { Filter = (ResampleFilter)9 } }),
            ("zero ratio", aspect with { Resize = aspect.Resize! with { Ratio = new(0, 1) } }),
            ("contain without size", aspect with { Resize = aspect.Resize! with { Fit = AspectFit.Contain } }),
        };
        foreach (var (name, step) in cases)
            Check(Throws<InvalidDataException>(() => ConverterRules.ValidateProfile(ConverterRules.Factory with { Operations = [step] })).Message.Contains("Prism"), "Accepted: " + name);
        // Stored text with an unknown filter name is refused when read.
        string text = ConverterRules.Family.Encode(Profile(Resize(new() { Mode = ImageResizeMode.Fit, Width = 1, Height = 1 }) with { Filter = ResampleFilter.Mitchell })).GetRawText();
        Throws<InvalidDataException>(() => ConverterRules.Family.Read(JsonDocument.Parse(text.Replace("Mitchell", "Sinc")).RootElement));
    }

    // The resize record exactly as IC-B declared it (commit 2862e7d), read with the same strict options.
    private sealed record IcbResize(
        [property: JsonConverter(typeof(JsonStringEnumConverter<IcbMode>))] IcbMode Mode,
        int? Width, int? Height, double? Percent, bool AllowUpscale,
        [property: JsonConverter(typeof(JsonStringEnumConverter<IcbAnchor>))] IcbAnchor Anchor,
        JsonElement PaddingColor);
    private enum IcbMode { None, Fit, Width, Height, Percentage, Pad, FillCrop }
    private enum IcbAnchor { Center, TopLeft, BottomRight }

    /// <summary>Payloads for the check against the real IC-B build (artifacts/icc/oldbuild, outside the test run).</summary>
    private static void Save(string name, ConverterProfile profile)
    {
        Directory.CreateDirectory("TestResults/prism-icc/payloads");
        File.WriteAllText($"TestResults/prism-icc/payloads/{name}.json", ConverterRules.Family.Encode(profile).GetRawText());
    }

    private static void OlderShape()
    {
        Save("plain", Profile(Resize(new() { Mode = ImageResizeMode.Pad, Width = 9, Height = 9, Anchor = CropAnchor.TopLeft }), new WhiteBorderTrimOperation(Guid.NewGuid())));
        int index = 0;
        foreach (var step in AllSteps()) Save($"step-{index++}-{step.Type}", Profile(step));
        var refused = new List<string>();
        foreach (var step in new ResizeOperation[]
        {
            Resize(new() { Mode = ImageResizeMode.Fit, Width = 9, Height = 9 }) with { Filter = ResampleFilter.Bicubic },
            Resize(new() { Mode = ImageResizeMode.Pad, Width = 9, Height = 9 }) with { PadAnchor = CropAnchor.BottomRight },
            Resize(new() { Mode = ImageResizeMode.Cover, Width = 9, Height = 9 }),
            Resize(new() { Mode = ImageResizeMode.Stretch, Width = 9, Height = 9 }),
            Resize(new() { Mode = ImageResizeMode.AspectRatio }) with { Ratio = new(4, 3) },
            Resize(new() { Mode = ImageResizeMode.FillCrop, Width = 9, Height = 9, Anchor = CropAnchor.Top }),
        })
        {
            Save($"resize-{refused.Count}", Profile(step));
            string json = ConverterRules.Family.Encode(Profile(step)).GetProperty("operations")[0].GetProperty("resize").GetRawText();
            try { JsonSerializer.Deserialize<IcbResize>(json, Payload); }
            catch (JsonException) { refused.Add(json); continue; }
            throw new InvalidOperationException("The IC-B shape accepted " + json);
        }
        // A step without IC-C values is still read by the IC-B shape.
        string plain = ConverterRules.Family.Encode(Profile(Resize(new() { Mode = ImageResizeMode.Pad, Width = 9, Height = 9 }) with { })).GetProperty("operations")[0].GetProperty("resize").GetRawText();
        Check(JsonSerializer.Deserialize<IcbResize>(plain, Payload) is { Mode: IcbMode.Pad }, "IC-B shape refused a plain step");
        Evidence.Add(new { test = "icc-profile-older-shape", refused = refused.Count });
    }

    private static void Texts()
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
        var cases = new (ResizeOperation Step, string Text)[]
        {
            (Resize(new() { Mode = ImageResizeMode.Fit, Width = 300, Height = 200 }), "vměstnat do 300 × 200 px"),
            (Resize(new() { Mode = ImageResizeMode.Pad, Width = 400, Height = 400 }), "doplnit do 400 × 400 px"),
            (Resize(new() { Mode = ImageResizeMode.Pad, Width = 400, Height = 400, Anchor = CropAnchor.TopLeft }) with { PadAnchor = CropAnchor.Bottom }, "doplnit do 400 × 400 px, dole"),
            (Resize(new() { Mode = ImageResizeMode.Pad, Width = 400, Height = 400, Anchor = CropAnchor.TopLeft }), "doplnit do 400 × 400 px"),
            (Resize(new() { Mode = ImageResizeMode.Cover, Width = 500, Height = 500 }), "nejkratší strana 500 px"),
            (Resize(new() { Mode = ImageResizeMode.Stretch, Width = 50, Height = 60 }) with { Filter = ResampleFilter.NearestNeighbor }, "přesně 50 × 60 px s deformací, filtr nejbližší soused"),
            (Resize(new() { Mode = ImageResizeMode.AspectRatio, Height = 900 }) with { Ratio = new(1.91, 1), Fit = AspectFit.Contain }, "poměr stran 1,91 : 1, zachovat celý obsah, výška 900 px"),
        };
        foreach (var (step, text) in cases)
            Check(GeometryText.Resize(step, culture) == text, GeometryText.Resize(step, culture));
    }

    internal static ImageEditOperation[] AllSteps() =>
    [
        new CropOperation(Guid.Parse("00000000-0000-0000-0000-00000000c001")) { Mode = CropMode.Rectangle, Unit = GeometryUnit.Percent, X = 10, Y = 5, Width = 80, Height = 90 },
        new AutoCropOperation(Guid.Parse("00000000-0000-0000-0000-00000000c002")) { Mode = AutoCropMode.ReferenceColor, Color = RgbaColor.White, Tolerance = 6, Padding = 2 },
        new CanvasOperation(Guid.Parse("00000000-0000-0000-0000-00000000c003")) { Mode = CanvasMode.AspectRatio, Ratio = new(4, 3), Anchor = CropAnchor.Bottom, Fill = new(1, 2, 3, 40) },
        new BorderOperation(Guid.Parse("00000000-0000-0000-0000-00000000c004")) { Unit = GeometryUnit.Pixels, Edges = new(4, 4, 4, 4), Fill = new(0, 0, 0) },
        new ResizeOperation(Guid.Parse("00000000-0000-0000-0000-00000000c005"), new() { Mode = ImageResizeMode.Pad, Width = 400, Height = 400, PaddingColor = RgbaColor.Transparent })
            { PadAnchor = CropAnchor.TopRight, Filter = ResampleFilter.Bicubic },
        new CropOperation(Guid.Parse("00000000-0000-0000-0000-00000000c006"), enabled: false) { Margins = new(1, 2, 3, 4) },
    ];

    private static void Operations()
    {
        var steps = AllSteps();
        var profile = Profile(steps);
        ConverterRules.ValidateProfile(profile);
        var element = ConverterRules.Family.Encode(profile);
        string text = element.GetRawText();
        foreach (string type in new[] { "\"type\":\"crop\"", "\"type\":\"autoCrop\"", "\"type\":\"canvas\"", "\"type\":\"border\"" })
            Check(text.Contains(type), "Missing " + type);
        Check(!text.Contains("\"crop\":null") && text.Contains("\"resize\":null"), "Parameters of other types written: " + text);
        var back = ConverterRules.Family.Read(element);
        Check(back == profile && back.Pipeline().Equals(new ImageEditPipeline(steps)), "IC-C steps do not round-trip");
        var crop = profile.Operations[0];
        var cases = new (string Name, ConverterOperation Step)[]
        {
            ("crop without parameters", crop with { Crop = null }),
            ("crop with resize parameters", crop with { Resize = ConverterOperation.Of(new ResizeOperation(Guid.NewGuid(), new())).Resize }),
            ("crop parameters on a canvas", crop with { Type = ConverterOperation.CanvasType }),
            ("missing margins", crop with { Crop = crop.Crop! with { Margins = null! } }),
            ("rectangle outside 100 %", crop with { Crop = crop.Crop! with { X = 50 } }),
            ("auto crop colour outside its mode", ConverterOperation.Of(new AutoCropOperation(Guid.NewGuid()) { Color = RgbaColor.White })),
            ("canvas without fill", ConverterOperation.Of(new CanvasOperation(Guid.NewGuid()) { Width = 5, Height = 5 }) is var c ? c with { Canvas = c.Canvas! with { Fill = null! } } : crop),
            ("disabled canvas over the limit", ConverterOperation.Of(new CanvasOperation(Guid.NewGuid(), enabled: false) { Width = 99_999, Height = 5 })),
            ("border percent over 100", ConverterOperation.Of(new BorderOperation(Guid.NewGuid()) { Unit = GeometryUnit.Percent, Edges = new(0, 0, 0, 150) })),
            ("unknown type", crop with { Type = "rotate" }),
        };
        foreach (var (name, step) in cases)
            Check(Throws<InvalidDataException>(() => ConverterRules.ValidateProfile(ConverterRules.Factory with { Operations = [step] })).Message.Contains("Prism"), "Accepted: " + name);
        // Unknown enum names in stored IC-C parameters are refused when read.
        Throws<InvalidDataException>(() => ConverterRules.Family.Read(JsonDocument.Parse(text.Replace("\"AspectRatio\"", "\"Golden\"")).RootElement));
        Evidence.Add(new { test = "icc-profile-operations", length = text.Length });
    }

    private static byte[] Document(string component)
    {
        string body = $$"""{"backupId":"9e1735b9-7ea5-40c0-9ec2-c862bdd06e1a","createdUtc":"2026-12-08T08:00:00Z","kind":"manual","components":[{{component}}]}""";
        return Encoding.UTF8.GetBytes($$$"""{"format":"radimhub-backup","formatVersion":1,"body":{{{body}}},"integrity":{"algorithm":"SHA-256","bodySha256":"{{{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)))}}}"}}""");
    }

    private static void Backup()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-ICC-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var profile = Profile(AllSteps());
            var created = new ProfileStore<ConverterProfile>(root, ConverterRules.Family).Create("Geometrie", profile);
            var store = new ConverterSettingsStore(root);
            store.Load();
            var state = ConverterState.Factory with { Draft = profile, ProfileId = created.Id };
            Check(store.Save(state, out string? error), error ?? "");
            string payload = JsonSerializer.Serialize(ImageConverterTransfer.Capture(root), ImageConverterTransfer.PayloadJson);
            var engine = new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(root)]), null, null);
            // IC-D: the current capture is payload version 3.
            var component = engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":3,"payload":{{payload}}}""")).Components.Single();
            Check(component.Status == BackupComponentStatus.Supported, component.Status.ToString());
            var incoming = ImageConverterTransfer.Incoming(component, new PathRemapper([]));
            Check(incoming.Draft == profile && incoming.Library.Profiles.Single(p => p.Id == created.Id).Value == profile, "Backup changed IC-C steps");
            // A backup whose IC-C step was damaged is refused, not partly restored.
            Throws<InvalidDataException>(() => engine.Validate(Document($$"""{"id":"ImageConverter","payloadVersion":3,"payload":{{payload.Replace("\"autoCrop\":{", "\"autoCrop\":{\"blur\":1,")}}}""")));
            Evidence.Add(new { test = "icc-backup", payload = payload.Length });
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Batch()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-ICC-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var tasks = new TaskService();
            using var lifetime = new CancellationTokenSource();
            var batches = new ImageBatchTaskService(tasks, lifetime.Token);
            var services = new ImageConverterServices(Path.Combine(root, "data"));
            var conversions = new PrismConversionService(batches, services);
            string source = Path.Combine(root, "photo.png");
            using (var bitmap = new Bitmap(300, 200))
            {
                using (var g = Graphics.FromImage(bitmap)) { g.Clear(Color.White); using var brush = new SolidBrush(Color.SteelBlue); g.FillRectangle(brush, 50, 40, 100, 60); }
                bitmap.Save(source, ImageFormat.Png);
            }
            var steps = new ImageEditOperation[]
            {
                new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.ReferenceColor, Color = RgbaColor.White },
                new CanvasOperation(Guid.NewGuid()) { Mode = CanvasMode.AspectRatio, Ratio = new(1, 1), Anchor = CropAnchor.Top, Fill = RgbaColor.Transparent },
                new BorderOperation(Guid.NewGuid()) { Edges = new(5, 5, 5, 5), Fill = new(255, 0, 0) },
            };
            var created = services.Profiles!.Create("Geometrie", Profile(steps) with
            {
                Conversion = ConverterRules.Factory.Conversion with { Format = ImageFileFormat.Png },
                Output = ConverterRules.Factory.Output with { Collision = BatchCollisionPolicy.Number }
            });
            var settings = conversions.SettingsFromProfile(created.Id);
            Check(settings.Pipeline is { Operations.Length: 3 }, "Profile steps lost");
            var session = conversions.Start(new PrismConversionRequest([new(source)], settings));
            var result = session.Completion.WaitAsync(TimeSpan.FromSeconds(120)).GetAwaiter().GetResult();
            Check(SpinWait.SpinUntil(() => batches.IsQuiescent, 10_000));
            var item = result.Items.Single();
            // 100 × 60 content → 100 × 100 canvas (content at the top) → 110 × 110 with a red border.
            Check(item.State == BatchItemState.Completed && item.Image is { Width: 110, Height: 110 }, JsonSerializer.Serialize(result));
            using (var output = new Bitmap(item.Image!.OutputPath!))
            {
                Check(output.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb() && output.GetPixel(55, 10).B > 150 && output.GetPixel(55, 100).A == 0,
                    $"Placement: {output.GetPixel(0, 0)} {output.GetPixel(55, 10)} {output.GetPixel(55, 100)}");
            }
            batches.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            batches.Dispose();
            Evidence.Add(new { test = "icc-batch", item.Image.Width, item.Image.Height });
        }
        finally { Directory.Delete(root, true); }
    }
}
