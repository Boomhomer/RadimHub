using System.Runtime.InteropServices;

namespace RadimHub.PdfProcessing;

/// <summary>One page in an edited PDF: its 0-based index in the source PDF and clockwise 90-degree turns added on top of its original rotation.</summary>
public readonly record struct PdfPageSpec(int SourcePageIndex, int AddedQuarterTurns = 0)
{
    public int NormalizedTurns => ((AddedQuarterTurns % 4) + 4) % 4;
}

/// <summary>How an edited PDF is split into output files.</summary>
public enum PdfSplitMode { None, EveryPage, EveryNPages, ByRanges }

/// <summary>Groups of 1-based page positions inside the edited page sequence, each group producing one PDF.</summary>
public static class PdfSplitRanges
{
    /// <summary>
    /// Parses split ranges such as "1-3; 4-6; 7" or "1-3, 4-6, 7". When semicolons are used, each semicolon-separated group
    /// may contain comma-separated parts (e.g. "1-2, 5; 3-4").
    /// </summary>
    public static bool TryParse(string? text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PageRange[]? groups)
    {
        groups = null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 400) return false;
        char sep = text.Contains(';') ? ';' : ',';
        string[] rawGroups = text.Split(sep, StringSplitOptions.TrimEntries);
        if (rawGroups.Length == 0 || rawGroups.Any(string.IsNullOrWhiteSpace)) return false;
        var parsed = new List<PageRange>(rawGroups.Length);
        foreach (string g in rawGroups)
        {
            if (!PageRange.TryParse(g, out PageRange? range)) return false;
            parsed.Add(range);
        }
        groups = [.. parsed];
        return true;
    }
}

public sealed record PdfPageEditOptions
{
    public IReadOnlyList<PdfPageSpec> Pages { get; init; } = [];
    public PdfSplitMode SplitMode { get; init; } = PdfSplitMode.None;
    public int PagesPerFile { get; init; } = 1;
    public string Ranges { get; init; } = "";
    /// <summary>Optional base output name without extension; null uses the source PDF name.</summary>
    public string? OutputName { get; init; }
    /// <summary>Optional in-memory password for a protected source PDF; never persisted.</summary>
    public string? Password { get; init; }

    internal void Validate()
    {
        if (Pages is null || Pages.Count == 0)
            throw new ArgumentException("Ve výsledném PDF musí zůstat alespoň jedna stránka.", nameof(Pages));
        if (Pages.Count > PdfLimits.MaxPages)
            throw new ArgumentOutOfRangeException(nameof(Pages), Pages.Count, $"Výsledné PDF může mít nejvýše {PdfLimits.MaxPages} stran.");
        if (!Enum.IsDefined(SplitMode))
            throw new ArgumentOutOfRangeException(nameof(SplitMode), SplitMode, "Neznámý režim rozdělení.");
        if (SplitMode == PdfSplitMode.EveryNPages && PagesPerFile is < 1 or > PdfLimits.MaxPages)
            throw new ArgumentOutOfRangeException(nameof(PagesPerFile), PagesPerFile, $"Počet stránek na soubor musí být 1 až {PdfLimits.MaxPages}.");
        if (SplitMode == PdfSplitMode.ByRanges && !PdfSplitRanges.TryParse(Ranges, out _))
            throw new ArgumentException("Rozsahy rozdělení nejsou platné (např. 1-3, 4-6 nebo 1-2, 5; 3-4).", nameof(Ranges));
        if (OutputName is not null && !PdfCompositionOptions.IsName(OutputName))
            throw new ArgumentException("Název PDF obsahuje nepovolené znaky.", nameof(OutputName));
    }
}

/// <summary>
/// Scribe 0.3.0: reorders, rotates, removes, extracts or splits pages of one PDF into new PDF file(s).
/// The original PDF is opened read-only and never overwritten.
/// </summary>
public static class PdfPageEditor
{
    public static Task<PdfBatchResult> RunAsync(string source, string folder, PdfPageEditOptions options,
        IProgress<PdfBatchProgress>? progress = null, CancellationToken cancellation = default)
    {
        options.Validate();
        return Task.Run(() => ExecuteAsync(source, folder, options, progress, cancellation), CancellationToken.None);
    }

    /// <summary>Saves the specified edited page sequence directly to <paramref name="targetPath"/> (must differ from <paramref name="source"/>).</summary>
    public static Task SaveDirectAsync(string source, string targetPath, IReadOnlyList<PdfPageSpec> pages,
        string? password = null, CancellationToken cancellation = default)
    {
        if (pages is null || pages.Count == 0)
            throw new ArgumentException("Ve výsledném PDF musí zůstat alespoň jedna stránka.", nameof(pages));
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
            throw new PdfException(PdfErrorCode.Write, "Původní PDF se nikdy nepřepisuje. Zvolte jiný název souboru.");
        return Task.Run(async () =>
        {
            cancellation.ThrowIfCancellationRequested();
            using var pdf = new PdfDocument(source, password);
            ValidateIndices(pdf, pages);
            await WriteSubsetAsync(pdf, pages, targetPath, cancellation);
        }, CancellationToken.None);
    }

    private static async Task<PdfBatchResult> ExecuteAsync(string source, string folder, PdfPageEditOptions options,
        IProgress<PdfBatchProgress>? progress, CancellationToken cancellation)
    {
        var outputs = new List<string>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int totalGroups = 0, doneGroups = 0;
        var state = PdfFileState.Completed;
        PdfException? failure = null;
        string? note = null;
        try
        {
            if (cancellation.IsCancellationRequested)
            {
                state = PdfFileState.Canceled;
            }
            else
            {
                using var pdf = new PdfDocument(source, options.Password);
                ValidateIndices(pdf, options.Pages);
                List<(string Suffix, List<PdfPageSpec> Pages)> groups = PlanGroups(options);
                if (groups.Count == 0)
                    throw new PdfException(PdfErrorCode.Page, "Rozsah rozdělení neodpovídá žádné ze zvolených stránek.");
                totalGroups = groups.Count;
                string stem = options.OutputName?.Trim() is { Length: > 0 } custom ? custom : Path.GetFileNameWithoutExtension(source);
                note = BuildNote(pdf);
                progress?.Report(new(0, PdfFileState.Running, 0, totalGroups, Note: note));

                foreach (var (suffix, groupPages) in groups)
                {
                    if (cancellation.IsCancellationRequested) { state = PdfFileState.Canceled; break; }
                    string target = Path.Combine(folder, OutputFile.Unique(stem + suffix, ".pdf", taken));
                    await WriteSubsetAsync(pdf, groupPages, target, cancellation);
                    outputs.Add(target);
                    doneGroups++;
                    progress?.Report(new(0, PdfFileState.Running, doneGroups, totalGroups, Images: outputs.Count, Note: note));
                }
            }
        }
        catch (OperationCanceledException) { state = PdfFileState.Canceled; }
        catch (Exception e) { failure = PdfException.From(e); state = PdfFileState.Failed; }

        progress?.Report(new(0, state, doneGroups, totalGroups, failure?.Message, outputs.Count, note));
        return new(folder, state == PdfFileState.Canceled, [new(source, state, options.Pages.Count, outputs, failure?.Code, failure?.Message, note)]);
    }

    private static void ValidateIndices(PdfDocument pdf, IReadOnlyList<PdfPageSpec> pages)
    {
        foreach (PdfPageSpec spec in pages)
        {
            if (spec.SourcePageIndex < 0 || spec.SourcePageIndex >= pdf.PageCount)
                throw new PdfException(PdfErrorCode.Page, $"Stránka {spec.SourcePageIndex + 1} v dokumentu neexistuje.");
        }
    }

    private static List<(string Suffix, List<PdfPageSpec> Pages)> PlanGroups(PdfPageEditOptions options)
    {
        var all = options.Pages;
        var groups = new List<(string, List<PdfPageSpec>)>();
        switch (options.SplitMode)
        {
            case PdfSplitMode.None:
                groups.Add(("", [.. all]));
                break;
            case PdfSplitMode.EveryPage:
                for (int i = 0; i < all.Count; i++)
                    groups.Add(($"_strana_{i + 1}", [all[i]]));
                break;
            case PdfSplitMode.EveryNPages:
                int step = options.PagesPerFile;
                int part = 1;
                for (int i = 0; i < all.Count; i += step, part++)
                {
                    int take = Math.Min(step, all.Count - i);
                    var slice = new List<PdfPageSpec>(take);
                    for (int j = 0; j < take; j++) slice.Add(all[i + j]);
                    groups.Add(($"_cast_{part}", slice));
                }
                break;
            case PdfSplitMode.ByRanges:
                if (PdfSplitRanges.TryParse(options.Ranges, out PageRange[]? ranges))
                {
                    int partIdx = 1;
                    foreach (PageRange r in ranges)
                    {
                        int[] selected = r.Select(all.Count);
                        if (selected.Length == 0) continue;
                        var slice = new List<PdfPageSpec>(selected.Length);
                        foreach (int oneBased in selected) slice.Add(all[oneBased - 1]);
                        groups.Add(($"_cast_{partIdx++}", slice));
                    }
                }
                break;
        }
        return groups;
    }

    private static Task WriteSubsetAsync(PdfDocument source, IReadOnlyList<PdfPageSpec> pages, string target, CancellationToken cancellation)
    {
        return OutputFile.WriteAsync(target, "PDF", output =>
        {
            cancellation.ThrowIfCancellationRequested();
            Pdfium.EnsureInitialized();
            nint newDoc;
            lock (Pdfium.Gate) newDoc = Pdfium.FPDF_CreateNewDocument();
            if (newDoc == 0) throw new PdfException(PdfErrorCode.Unexpected, "Nové PDF nelze vytvořit.");
            try
            {
                int[] indices = new int[pages.Count];
                for (int i = 0; i < pages.Count; i++) indices[i] = pages[i].SourcePageIndex;
                source.ImportPagesInto(newDoc, indices, 0);

                // Apply clockwise 90-degree rotations on top of each page's stored rotation.
                lock (Pdfium.Gate)
                {
                    for (int i = 0; i < pages.Count; i++)
                    {
                        int added = pages[i].NormalizedTurns;
                        if (added == 0) continue;
                        nint page = Pdfium.FPDF_LoadPage(newDoc, i);
                        if (page == 0) throw new PdfException(PdfErrorCode.Page, $"Stránku {i + 1} nelze otočit.");
                        try
                        {
                            int orig = Pdfium.FPDFPage_GetRotation(page) & 3;
                            Pdfium.FPDFPage_SetRotation(page, (orig + added) & 3);
                        }
                        finally { Pdfium.FPDF_ClosePage(page); }
                    }
                }

                cancellation.ThrowIfCancellationRequested();
                PdfDocument.SaveCopy(newDoc, output);
            }
            finally
            {
                lock (Pdfium.Gate) Pdfium.FPDF_CloseDocument(newDoc);
            }
            return Task.CompletedTask;
        });
    }

    private static string? BuildNote(PdfDocument pdf)
    {
        string text = string.Join(", ", new[]
        {
            pdf.WasPasswordProtected ? "uloženo bez hesla" : null,
            pdf.HasForm ? "pole formuláře už nepůjdou upravit" : null,
            pdf.HasBookmarks ? "bez záložek" : null
        }.OfType<string>());
        return text.Length > 0 ? text : null;
    }
}
