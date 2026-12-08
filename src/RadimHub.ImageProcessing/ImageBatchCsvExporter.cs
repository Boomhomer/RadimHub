using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace RadimHub.ImageProcessing;

public sealed record ImageBatchCsvRow(ImageSourceItem Source, ImageBatchItemResult Result, ImageBatchSettings Settings)
{
    public ImageBatchRootMap? RootMap { get; init; }
    /// <summary>The position of the source in its batch for {Counter} (IC-E3); a retry keeps it, so a name never shifts.</summary>
    public int? Ordinal { get; init; }
}
public sealed record ImageBatchCsvResult(string? OutputPath, ImageProcessingError? Error)
{
    public bool Succeeded => OutputPath is not null && Error is null;
}

/// <summary>UTF-8 BOM, semicolon, quoted fields and CRLF. Creates a NEW complete
/// report using the existing guarded no-replace publisher; never overwrites.
/// Rejects known formula-like prefixes; preserves accepted values verbatim.</summary>
public sealed class ImageBatchCsvExporter
{
    public async Task<ImageBatchCsvResult> SaveAsync(string path, IEnumerable<ImageBatchCsvRow> rows,
        IEnumerable<string>? additionalProtectedPaths = null, CancellationToken cancellationToken = default)
    {
        var snapshot = rows.Take(20_001).ToImmutableArray();
        var protectedPaths = (additionalProtectedPaths ?? []).Take(100_001).ToImmutableArray();
        return await Task.Run<ImageBatchCsvResult>(async () =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Validation.Require(OperatingSystem.IsWindows() && Environment.Is64BitProcess, ImageErrorCode.UnsupportedPlatform, "Bezpečná publikace CSV vyžaduje Windows x64.");
                Validation.Require(snapshot.Length <= 20_000 && protectedPaths.Length <= 100_000,
                    ImageErrorCode.ResourceLimit, "CSV překračuje limit položek.");
                string output = SafeFiles.FullPath(path);
                Validation.Require(string.Equals(Path.GetExtension(output), ".csv", StringComparison.OrdinalIgnoreCase),
                    ImageErrorCode.InvalidOptions, "Report musí mít příponu .csv.");
                // Validate the complete immutable snapshot before creating any temp
                // or publishing anything. Formatting below reads the same records.
                ValidateCells(snapshot, cancellationToken);
                using var plan = BatchPlan.NewReport(protectedPaths.Concat(snapshot.Select(r => r.Source.Path))
                    .Concat(snapshot.Where(r => r.Result.Image?.OutputPath is not null).Select(r => r.Result.Image!.OutputPath!)));
                var directory = plan.Directories.Pin(Path.GetDirectoryName(output)!, use: StorageUse.PublishNew);
                Validation.Require(!plan.Paths.Contains(output) && !plan.Paths.Contains(Path.Combine(directory.Canonical, Path.GetFileName(output))),
                    ImageErrorCode.SourceDestinationConflict, "CSV nemůže nahradit zdroj nebo výsledek dávky.");
                using var temporary = new BatchTemporary(directory.Canonical, transactional: false);
                var actual = plan.Directories.Pin(Path.GetDirectoryName(WindowsFileSafety.FinalPath(temporary.Stream.SafeFileHandle))!, use: StorageUse.PublishNew);
                Validation.Require(directory.Facts.Identity(directory.Handle) == actual.Facts.Identity(actual.Handle),
                    ImageErrorCode.Io, "Adresář CSV byl při vytváření dočasného souboru zaměněn.");
                using (var limited = new LimitedOutput(temporary.Stream, 64L * 1024 * 1024, cancellationToken))
                using (var writer = new StreamWriter(limited, new UTF8Encoding(true, true), 65536, leaveOpen: true) { NewLine = "\r\n" })
                {
                    await writer.WriteLineAsync(Line(Headers).AsMemory(), cancellationToken).ConfigureAwait(false);
                    foreach (var row in snapshot)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await writer.WriteLineAsync(Line(Values(row)).AsMemory(), cancellationToken).ConfigureAwait(false);
                    }
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
                await temporary.Stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                temporary.Stream.Flush(flushToDisk: true);
                string published = await BatchPublication.PublishAsync(temporary, plan, output, BatchCollisionPolicy.Skip, cancellationToken).ConfigureAwait(false);
                return new(published, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception e) when (ImageProcessor.Handleable(e)) { return new(null, ImageProcessor.Map(e)); }
        }, CancellationToken.None).ConfigureAwait(false);
    }
    private static void ValidateCells(ImmutableArray<ImageBatchCsvRow> rows, CancellationToken token)
    {
        for (int row = 0; row < rows.Length; row++)
        {
            int column = 0;
            foreach (string? value in Values(rows[row]))
            {
                token.ThrowIfCancellationRequested();
                string analysis;
                try { analysis = (value ?? "").Normalize(NormalizationForm.FormKC); }
                catch (ArgumentException)
                { throw RejectedCell(row, column, "hodnota obsahuje neplatný Unicode text"); }
                token.ThrowIfCancellationRequested();
                foreach (Rune rune in analysis.EnumerateRunes())
                {
                    if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format)
                        throw RejectedCell(row, column, "úvodní řídicí nebo formátovací znak může skrývat vzorec");
                    if (Rune.IsWhiteSpace(rune)) continue;
                    if (rune.Value is '=' or '+' or '-' or '@')
                        throw RejectedCell(row, column, "rizikový prefix může být v tabulkové aplikaci vyhodnocen jako vzorec");
                    break;
                }
                column++;
            }
        }
    }
    private static ProcessingFailure RejectedCell(int row, int column, string reason) => new(ImageErrorCode.InvalidOptions,
        $"CSV odmítnuto: řádek {row + 2}, sloupec „{Headers[column]}“: {reason}. Hodnoty nebyly změněny a report nebyl publikován.");
    private static string Line(IEnumerable<string?> fields) => string.Join(';', fields.Select(f => "\"" + (f ?? "").Replace("\"", "\"\"", StringComparison.Ordinal) + "\""));
    private static string N(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    private static readonly string[] Headers = ["Název", "Zdrojová cesta", "Kořen importu", "Formát při importu", "Šířka při importu", "Výška při importu", "Bajty při importu",
        "Výstupní formát", "Výstupní šířka", "Výstupní výška", "Výstupní bajty", "Požadovaný cíl", "Skutečný výstup", "Stav", "Kód chyby", "Chyba", "Detail", "Doba ms", "Varování",
        "Kvalita", "Komprese PNG", "WebP bezztrátově", "Resize", "Cílová šířka", "Cílová výška", "Procenta", "Zvětšování", "Bílý ořez", "Práh bílé", "Padding", "Metadata", "GPS", "Struktura", "Kolize", "Úpravy",
        // IC-D (RH-024): appended so that existing column positions stay unchanged.
        "Cílová velikost B", "Cíl splněn", "Kvalita výsledku", "Pokusy komprese", "Měřítko komprese"];
    private static IEnumerable<string?> Values(ImageBatchCsvRow row)
    {
        var s = row.Source; var r = row.Result; var o = row.Settings.Conversion; var i = r.Image;
        // With an editing pipeline (IC-B B3) the fixed resize and trim columns do not apply; the steps are in "Úpravy".
        var p = row.Settings.Pipeline; bool fixedEdit = p is null; var t = i?.TargetSize;
        return [Path.GetFileName(s.Path), s.Path, s.Root, s.Image?.Format.ToString(), N(s.Image?.OrientedWidth), N(s.Image?.OrientedHeight), N(s.Bytes),
            o.Format.ToString(), N(i?.Width), N(i?.Height), N(i?.BytesWritten), r.RequestedOutputPath, i?.OutputPath, r.State.ToString(), r.Error?.Code.ToString(), r.Error?.Message, r.Error?.Detail,
            N(i?.Elapsed.TotalMilliseconds), i is null ? "" : string.Join("\n", i.Warnings), N(o.Quality), N(o.PngCompression), N(o.WebPLossless),
            fixedEdit ? o.Resize.Mode.ToString() : "", fixedEdit ? N(o.Resize.Width) : "", fixedEdit ? N(o.Resize.Height) : "", fixedEdit ? N(o.Resize.Percent) : "",
            fixedEdit ? N(o.Resize.AllowUpscale) : "", fixedEdit ? N(o.WhiteBorderTrim.Enabled) : "", fixedEdit ? N(o.WhiteBorderTrim.Threshold) : "",
            fixedEdit ? N(o.WhiteBorderTrim.Padding) : "", o.Metadata.ToString(), N(o.PreserveGps), row.Settings.OutputMode.ToString(), row.Settings.CollisionPolicy.ToString(),
            p?.Describe() ?? "", N(row.Settings.TargetSize?.MaxBytes), N(t?.Met), N(t?.Quality), N(t?.Attempts), N(t?.Scale)];
    }
}
