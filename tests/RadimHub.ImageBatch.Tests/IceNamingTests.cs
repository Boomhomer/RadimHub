using System.Text;
using RadimHub.FileNaming;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// IC-E3 (RH-045, RH-025): name templates of FileNaming and their use in batch planning. The default naming is unchanged;
/// a template forms only a file name (never a path), its values are cleaned, the sequence number follows the prepared order
/// (and a retry keeps it), the extension follows the format, the collision policy still decides about taken names, and
/// {Width}/{Height} are allowed only where the size is known before the conversion.
/// </summary>
internal static class IceNamingTests
{
    private static string Refused(string template)
    {
        Check(!FileNameTemplate.TryParse(template, out _, out var problem) && problem is { Length: > 10 }, "accepted: " + template);
        return problem!;
    }

    private static async Task<ImageBatchResult> Run(TestDirectory t, IEnumerable<ImageBatchInput> inputs, ImageBatchSettings settings)
    {
        var result = await new ImageBatchEngine().RunAsync(new ImageBatchRequest(inputs, settings with { OutputDirectory = t.PathOf("out") }));
        return result;
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-E3 template syntax: variables, case, literals, refusals of paths, invalid characters and unknown variables", () =>
        {
            var values = new FileNameValues { Name = "Foto", Extension = "png", Format = "webp", Counter = 7, Date = new(2026, 12, 8), Width = 800, Height = 600 };
            Check(FileNameTemplate.Parse("{name}_{COUNTER}-{Width}x{height}.{format}").Expand(values, 3) == "Foto_007-800x600.webp", "expansion");
            Check(FileNameTemplate.Parse("{Date} {Extension}").Expand(values) == "2026-12-08 png", "date and extension");
            Check(FileNameTemplate.Parse("{Name}").IsDefault && !FileNameTemplate.Parse("x{Name}").IsDefault, "default");
            Check(!FileNameTemplate.Parse("logo").Distinguishes && FileNameTemplate.Parse("a{Counter}").Distinguishes, "distinguishes");
            Check(Refused("{Size}").Contains("{Name}"), "unknown variable lists the available ones");
            Check(Refused("..\\{Name}").Contains("cesta"), "path separator");
            Check(Refused("sub/{Name}").Contains("cesta") && Refused("C:{Name}").Contains("cesta"), "slash and drive");
            foreach (string bad in new[] { "a*b", "a?b", "a<b", "a|b", "a\"b", "a\u0001b", "a‎b" }) Refused(bad);
            Refused(""); Refused("{Name"); Refused("Name}"); Refused(new string('a', 257)); Refused("{1}");
            // Values are cleaned like every component of FileNaming; a template cannot leave the output folder.
            var name = FileNameTemplate.Parse("{Name}");
            Check(name.Expand(values with { Name = "a:b*c" }) == "a_b_c", "invalid value characters");
            Check(name.Expand(values with { Name = "CON" }) == "_CON" && name.Expand(values with { Name = "com1" }) == "_com1", "reserved device names");
            Check(name.Expand(values with { Name = " tečka. " }) == "tečka", "trailing dots and spaces");
            Check(name.Expand(values with { Name = "é" }) == "é", "Unicode normalized to NFC");
            Check(name.Expand(values with { Name = new string('ž', 400) }).Length == FileNameTemplate.MaxName, "length limit");
            bool empty = false;
            try { FileNameTemplate.Parse("..").Expand(values); } catch (FileNameTemplateException) { empty = true; }
            Check(empty, "a name of dots only is refused");
            bool unknown = false;
            try { FileNameTemplate.Parse("{Width}").Expand(values with { Width = null }); } catch (FileNameTemplateException e) { unknown = e.Message.Contains("Šířku"); }
            Check(unknown, "an unknown width is never invented");
            // Synapse: the product naming of FileNaming keeps its behaviour.
            var planned = new ImageNamePlanner(new()).Plan(new(Ean: "8590000000001"), null, ImageRole.Main, 1, false);
            Check(planned.Stem == "8590000000001" && planned.RelativePath(".jpg") == "8590000000001.jpg", "ImageNamePlanner changed");
            return Task.CompletedTask;
        });

        await test("IC-E3 rename rule: template, replacement, prefix, suffix, case, sequence and the kept extension", () =>
        {
            var date = new DateOnly(2026, 12, 8);
            var rule = new FileRenameRule { Template = "{Name}-{Counter}", Find = "IMG", Replace = "foto", Prefix = "e-", Suffix = "_v2", Case = FileNameCase.Lower, CounterStart = 10, CounterDigits = 2 };
            Check(rule.Problem() is null && rule.NewName("IMG 001.JPG", 3, date) == "e-foto 001-13_v2.JPG", rule.NewName("IMG 001.JPG", 3, date));
            Check(new FileRenameRule { Case = FileNameCase.Upper }.NewName("žluť.png", 0, date) == "ŽLUŤ.png", "upper case with diacritics, extension kept");
            Check(new FileRenameRule { Template = "{Date}_{Name}" }.NewName("a.b.tiff", 0, date) == "2026-12-08_a.b.tiff", "date, inner dots");
            Check(new FileRenameRule { Find = "x", Replace = "Y", MatchCase = true }.NewName("xX.png", 0, date) == "YX.png", "match case");
            Check(new FileRenameRule { Template = "{Width}" }.Problem()!.Contains("{Width}"), "dimensions in rename");
            Check(new FileRenameRule { Template = "{Format}" }.Problem()!.Contains("{Format}"), "format in rename");
            Check(new FileRenameRule { Prefix = "a/" }.Problem() is not null && new FileRenameRule { Replace = "*" }.Problem() is not null, "invalid characters");
            Check(new FileRenameRule { CounterDigits = 0 }.Problem() is not null && new FileRenameRule { CounterStart = -1 }.Problem() is not null, "counter");
            bool empty = false;
            try { new FileRenameRule { Find = "abc", Replace = "" }.NewName("abc.png", 0, date); } catch (FileNameTemplateException) { empty = true; }
            Check(empty, "an empty name is refused");
            return Task.CompletedTask;
        });

        await test("IC-E3 batch names: default unchanged, template with sequence by prepared order, date, format, retry ordinal", async () =>
        {
            using var t = new TestDirectory();
            string a = t.Image("src/beta.png"), b = t.Image("src/alfa.png"), c = t.Image("src/gama.png");
            var settings = new ImageBatchSettings { Conversion = new() { Format = ImageFileFormat.WebP, WebPLossless = true } };
            var plain = await Run(t, [new(a), new(b)], settings);
            Check(plain.Items.Select(i => Path.GetFileName(i.Image!.OutputPath)).SequenceEqual(["beta.webp", "alfa.webp"]), "default names changed");
            var named = settings with { Naming = new() { Template = "{Counter}_{Name}.{Format}_{Date}", CounterStart = 5, CounterDigits = 2, Date = new(2026, 1, 2) } };
            var result = await Run(t, [new(a) { Ordinal = 0 }, new(b) { Ordinal = 1 }, new(c) { Ordinal = 2 }], named);
            Check(result.Error is null && result.Items.Select(i => Path.GetFileName(i.Image!.OutputPath)).SequenceEqual(
                ["05_beta.webp_2026-01-02.webp", "06_alfa.webp_2026-01-02.webp", "07_gama.webp_2026-01-02.webp"]), string.Join(", ", result.Items.Select(i => i.RequestedOutputPath)));
            // A retry of the third item alone keeps its number from the prepared list.
            File.Delete(result.Items[2].Image!.OutputPath!);
            var retry = await Run(t, [new(c) { Ordinal = 2 }], named);
            Check(Path.GetFileName(retry.Items.Single().Image!.OutputPath) == "07_gama.webp_2026-01-02.webp", "retry ordinal");
            // Without ordinals the position in the batch counts; the date defaults to the planning day.
            var auto = await Run(t, [new(c), new(a)], settings with { Naming = new() { Template = "x{Counter}-{Date}", CounterDigits = 1 } });
            string today = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
            Check(auto.Items.Select(i => Path.GetFileName(i.Image!.OutputPath)).SequenceEqual([$"x1-{today}.webp", $"x2-{today}.webp"]), "positions");
            // A folder input cannot carry one ordinal for many files.
            var folder = await Run(t, [new(t.PathOf("src")) { Ordinal = 1 }], named);
            Check(folder.Error is { Code: ImageErrorCode.InvalidOptions }, "ordinal on a folder accepted");
        });

        await test("IC-E3 collisions stay the policy's: a template without distinction numbers or skips, never overwrites", async () =>
        {
            using var t = new TestDirectory();
            string a = t.Image("one/a.png", "#ff0000"), b = t.Image("two/b.png", "#00ff00");
            var same = new ImageBatchSettings { Conversion = new() { Format = ImageFileFormat.Png }, Naming = new() { Template = "logo" }, CollisionPolicy = BatchCollisionPolicy.Number };
            var numbered = await Run(t, [new(a), new(b)], same);
            Check(numbered.Items.Select(i => Path.GetFileName(i.Image!.OutputPath)).SequenceEqual(["logo.png", "logo (1).png"]), "collision numbering: " + string.Join(", ", numbered.Items.Select(i => $"{i.State} {i.Image?.OutputPath} {i.Error?.Message}")) + numbered.Error?.Message);
            var skipped = await Run(t, [new(a)], same with { CollisionPolicy = BatchCollisionPolicy.Skip });
            Check(skipped.Items.Single().State == BatchItemState.Skipped && File.Exists(t.PathOf("out/logo.png")), "skip");
            // An invalid template refuses the batch before anything is written.
            var invalid = await Run(t, [new(a)], same with { Naming = new() { Template = "..\\x" } });
            Check(invalid.Error is { Code: ImageErrorCode.InvalidOptions } && invalid.Error.Message.Contains("Šablona"), "invalid template: " + invalid.Error?.Message);
            Check(Directory.GetFiles(t.PathOf("out")).Length == 2, "files written by refused batches");
        });

        await test("IC-E3 {Width}/{Height}: predicted size equals the result; content-dependent sizes refuse the template", async () =>
        {
            using var t = new TestDirectory();
            string source = t.PathOf("photo.png");
            await File.WriteAllBytesAsync(source, IcdTargetMeasure.Photo(333, 211, 3));
            var naming = new ImageOutputNaming { Template = "{Name}_{Width}x{Height}" };
            var fit = new ImageBatchSettings { Conversion = new() { Format = ImageFileFormat.Jpeg, Resize = new() { Mode = ImageResizeMode.Fit, Width = 200, Height = 200 } }, Naming = naming };
            var result = await Run(t, [new(source)], fit);
            var image = result.Items.Single().Image!;
            Check(Path.GetFileName(image.OutputPath) == $"photo_{image.Width}x{image.Height}.jpg" && image.Width == 200, image.OutputPath ?? "");
            var crop = new ImageEditPipeline([new CropOperation(Guid.NewGuid()) { Mode = CropMode.Rectangle, X = 10, Y = 10, Width = 101, Height = 77 }]);
            var cropped = await Run(t, [new(source)], fit with { Conversion = new() { Format = ImageFileFormat.Png }, Pipeline = crop });
            Check(Path.GetFileName(cropped.Items.Single().Image!.OutputPath) == "photo_101x77.png", "pipeline prediction");
            var trim = await Run(t, [new(source)], fit with { Conversion = fit.Conversion with { WhiteBorderTrim = new() { Enabled = true } } });
            Check(trim.Error is { Code: ImageErrorCode.InvalidOptions } && trim.Error.Message.Contains("ořez okrajů"), "trim: " + trim.Error?.Message);
            var auto = await Run(t, [new(source)], fit with { Conversion = new() { Format = ImageFileFormat.Png }, Pipeline = new([new AutoCropOperation(Guid.NewGuid())]) });
            Check(auto.Error is { Code: ImageErrorCode.InvalidOptions }, "auto crop");
            var shrink = await Run(t, [new(source)], fit with { TargetSize = new() { MaxBytes = 5_000, AllowDownscale = true } });
            Check(shrink.Error is { Code: ImageErrorCode.InvalidOptions } && shrink.Error.Message.Contains("cílová velikost"), "downscaling target");
            // A target size without downscaling keeps the size: allowed.
            var target = await Run(t, [new(source)], fit with { TargetSize = new() { MaxBytes = 9_000 }, CollisionPolicy = BatchCollisionPolicy.Number });
            Check(target.Error is null && target.Items.Single().Image is { } kept && Path.GetFileName(kept.OutputPath) == $"photo_{kept.Width}x{kept.Height} (1).jpg", "target size: " + target.Error?.Message + " " + string.Join(", ", target.Items.Select(i => $"{i.State} {i.Image?.OutputPath} {i.Error?.Message}")));
            Check(new ImageOutputNaming { Template = "{Name}", CounterDigits = 0 }.Problem(new()) is not null, "counter digits");
            Check(Encoding.UTF8.GetByteCount(FileNameTemplate.Variables[0].Token) > 0, "variables listed");
        });
    }
}
