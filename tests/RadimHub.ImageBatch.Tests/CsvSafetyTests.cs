using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using RadimHub.ImageProcessing;
using static Program;

internal static class CsvSafetyTests
{
    private static readonly (string Column, Func<ImageBatchCsvRow, string, ImageBatchCsvRow> Set)[] Fields =
    [
        ("Název", (r, v) => r with { Source = r.Source with { Path = v + ".png" } }),
        ("Zdrojová cesta", (r, v) => r with { Source = r.Source with { Path = v + "\\safe.png" } }),
        ("Kořen importu", (r, v) => r with { Source = r.Source with { Root = v } }),
        ("Požadovaný cíl", (r, v) => r with { Result = r.Result with { RequestedOutputPath = v } }),
        ("Skutečný výstup", (r, v) => r with { Result = r.Result with { Image = r.Result.Image! with { OutputPath = v } } }),
        ("Chyba", (r, v) => r with { Result = r.Result with { Error = new(ImageErrorCode.Io, v, "detail") } }),
        ("Detail", (r, v) => r with { Result = r.Result with { Error = new(ImageErrorCode.Io, "chyba", v) } }),
        ("Varování", (r, v) => r with { Result = r.Result with { Image = r.Result.Image! with { Warnings = [v] } } }),
    ];
    private static readonly string[] Prefixes = ["=1+1", "+1", "-1", "@SUM(1)", "   =1+1", "\u00a0\u2003-1",
        "\t=1+1", " \r\n+1", "\u0001@SUM(1)", "\0=1+1", "\ufeff=1+1", " \u200b+1", "\u2060-1",
        "\u202e@SUM(1)", "\U000e0001=1+1", "＝1+1", "＋1", "－1", "＠SUM(1)", "\u3000＝1+1",
        "\u207a1", "\u2028=1+1", "\u2029+1", "\tnevinný text", "\ufeffbez vzorce", "\ud800", "\udfff"];
    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        foreach (var field in Fields)
            await test("E1a CSV rejects known and concealed prefixes in " + field.Column, async () =>
            {
                using var t = new TestDirectory(); var row = Row(t); int rejected = 0; var rejections = new List<object>();
                foreach (string prefix in Prefixes)
                {
                    string path = t.PathOf("report.csv");
                    var result = await new ImageBatchCsvExporter().SaveAsync(path, [field.Set(row, prefix)]);
                    Check(result.Error?.Code == ImageErrorCode.InvalidOptions && result.Error.Message.Contains("řádek 2,") &&
                        result.Error.Message.Contains("„" + field.Column + "“"), "Prefix index " + Array.IndexOf(Prefixes, prefix) + ": " + (result.Error?.ToString() ?? "Unsafe CSV accepted"));
                    Check(!File.Exists(path)); t.CleanTemps(); rejected++;
                    rejections.Add(new { prefixIndex = Array.IndexOf(Prefixes, prefix), utf16 = prefix.Select(c => ((int)c).ToString("X4")).ToArray(), result.Error });
                }
                Evidence.Add(new { test = "CSV text column matrix", field.Column, rejected, rejections, noFinalFile = true, noTemp = true });
            });
        await test("E1a CSV validates last record before temp and snapshots caller collection", async () =>
        {
            using var t = new TestDirectory(); var row = Row(t);
            var rows = new List<ImageBatchCsvRow> { row, row, row with { Result = row.Result with { Error = new(ImageErrorCode.Io, "chyba", " =1+1") } } };
            string output = t.PathOf("not-created/report.csv");
            Task<ImageBatchCsvResult> export = new ImageBatchCsvExporter().SaveAsync(output, rows); rows.Clear();
            var result = await export;
            Check(result.Error?.Code == ImageErrorCode.InvalidOptions && result.Error.Message.Contains("řádek 4, sloupec „Detail“"));
            Check(!Directory.Exists(t.PathOf("not-created"))); t.CleanTemps();
            Evidence.Add(new { test = "complete immutable snapshot", error = result.Error, noOutputDirectory = true });
        });
        await test("E1a CSV preserves 40 fields BOM quoting diacritics CRLF and safe Unicode verbatim", async () =>
        {
            using var t = new TestDirectory(); var row = Row(t);
            // Superscript minus normalizes to U+2212, not the ASCII formula '-'.
            Check("\u207b".Normalize(NormalizationForm.FormKC) == "\u2212");
            string message = "  Český; \"text\"\r\n=1+1 uvnitř pole", detail = "⁻1; ＡＢＣ e\u0301 žluťoučký", warning = "Varování\r\n＋1 uvnitř pole";
            row = row with { Result = row.Result with { Error = new(ImageErrorCode.Io, message, detail), Image = row.Result.Image! with { Warnings = [warning] } } };
            string output = t.PathOf("report.csv"); var result = await new ImageBatchCsvExporter().SaveAsync(output, [row]);
            Check(result.Succeeded, result.Error?.ToString() ?? "");
            byte[] bytes = File.ReadAllBytes(output); Check(bytes.AsSpan(0, 3).SequenceEqual(new byte[] { 239, 187, 191 }));
            using var parser = new Microsoft.VisualBasic.FileIO.TextFieldParser(output, Encoding.UTF8) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
            parser.SetDelimiters(";"); var header = parser.ReadFields()!; var values = parser.ReadFields()!;
            Check(header.Length == 40 && values.Length == 40 && header[0] == "Název" && header[33] == "Kolize" && header[34] == "Úpravy" && values[34] == "" &&
                header[39] == "Měřítko komprese" && values[35..].All(v => v == ""));
            Check(values[15] == message && values[16] == detail && values[18] == warning && parser.EndOfData);
            string text = Encoding.UTF8.GetString(bytes); Check(text.EndsWith("\r\n", StringComparison.Ordinal) && text.Contains("\"\"text\"\"", StringComparison.Ordinal));
            t.CleanTemps(); Evidence.Add(new { test = "safe values unchanged", columns = 40, csvSha256 = Hash(output), message, detail, warning });
        });
        await test("E1a CSV rejection preserves existing CSV sources image results and aliases", async () =>
        {
            using var t = new TestDirectory(); var row = Row(t); string output = t.PathOf("report.csv"); File.WriteAllText(output, "previous CSV");
            string source = row.Source.Path, image = row.Result.Image!.OutputPath!, alias = t.PathOf("alias.csv");
            Check(C4Alternatives.Link(alias, image));
            var hashes = new[] { source, image, output, alias }.ToDictionary(p => p, Hash);
            var bad = row with { Result = row.Result with { Error = new(ImageErrorCode.Io, "=1+1") } };
            foreach (string path in hashes.Keys)
            { var result = await new ImageBatchCsvExporter().SaveAsync(path, [bad]); Check(!result.Succeeded); }
            foreach (var p in hashes) Check(Hash(p.Key) == p.Value); t.CleanTemps();
            Evidence.Add(new { test = "existing bytes after rejection", hashes, allUnchanged = true });
        });
        await test("E1a CSV canceled prevalidation creates no output and preserves prior results", async () =>
        {
            using var t = new TestDirectory(); var row = Row(t); string before = Hash(row.Result.Image!.OutputPath!);
            using var stop = new CancellationTokenSource(); stop.Cancel(); bool canceled = false;
            try { await new ImageBatchCsvExporter().SaveAsync(t.PathOf("report.csv"), [row], cancellationToken: stop.Token); }
            catch (OperationCanceledException) { canceled = true; }
            Check(canceled && !File.Exists(t.PathOf("report.csv")) && before == Hash(row.Result.Image.OutputPath!)); t.CleanTemps();
        });
    }
    private static ImageBatchCsvRow Row(TestDirectory t)
    {
        string source = t.Image("Český; obrázek.png"), output = t.Image("previous.png");
        return new(new(source, t.Root, 10, new(ImageFileFormat.Png, 32, 24, 8, false, 1, "sRGB", false), null),
            new(0, source, output, BatchItemState.Completed, new(ImageFileFormat.Png, 32, 24, 10, TimeSpan.Zero, [], output), null), new());
    }
    private static string Hash(string p) { using var file = File.OpenRead(p); return Convert.ToHexString(SHA256.HashData(file)); }
}
