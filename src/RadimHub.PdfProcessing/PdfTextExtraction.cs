using System.Text;

namespace RadimHub.PdfProcessing;

public sealed record PdfTextOptions
{
    /// <summary>Selected pages; null extracts all pages.</summary>
    public PageRange? Pages { get; init; }
    /// <summary>True writes a separator header ("--- Stránka N ---") before each page when more than one page is extracted.</summary>
    public bool IncludePageHeaders { get; init; } = true;
    /// <summary>Optional in-memory passwords keyed by file path; never persisted.</summary>
    public IReadOnlyDictionary<string, string>? Passwords { get; init; }
}

/// <summary>
/// Scribe 0.4.0: extracts embedded Unicode text (including Czech diacritics) from PDF files to UTF-8 .txt files.
/// Does not perform OCR on scanned images; when no text layer is present, reports it clearly.
/// </summary>
public static class PdfTextExtraction
{
    public static Task<PdfBatchResult> RunAsync(IReadOnlyList<string> sources, string folder, PdfTextOptions options,
        IProgress<PdfBatchProgress>? progress = null, CancellationToken cancellation = default)
    {
        return Task.Run(async () =>
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var results = new List<PdfFileResult>(sources.Count);
            for (int i = 0; i < sources.Count; i++)
                results.Add(await ExtractFileAsync(i, sources[i], folder, options, taken, progress, cancellation));
            return new PdfBatchResult(folder, results.Any(f => f.State == PdfFileState.Canceled), results);
        }, CancellationToken.None);
    }

    private static async Task<PdfFileResult> ExtractFileAsync(int index, string source, string folder, PdfTextOptions options,
        HashSet<string> taken, IProgress<PdfBatchProgress>? progress, CancellationToken cancellation)
    {
        int totalPages = 0, done = 0;
        var state = PdfFileState.Completed;
        PdfException? failure = null;
        string? note = null;
        var outputs = new List<string>();

        try
        {
            if (cancellation.IsCancellationRequested)
            {
                state = PdfFileState.Canceled;
            }
            else
            {
                string? pwd = null;
                options.Passwords?.TryGetValue(source, out pwd);
                using var pdf = new PdfDocument(source, pwd);
                int[] selected = options.Pages?.Select(pdf.PageCount) ?? [.. Enumerable.Range(1, pdf.PageCount)];
                if (selected.Length == 0)
                    throw new PdfException(PdfErrorCode.Page, $"PDF nemá žádnou z vybraných stránek ({options.Pages}).");

                totalPages = selected.Length;
                progress?.Report(new(index, PdfFileState.Running, 0, totalPages));
                var sb = new StringBuilder();
                int nonWhiteChars = 0;
                for (int i = 0; i < selected.Length; i++)
                {
                    if (cancellation.IsCancellationRequested) { state = PdfFileState.Canceled; break; }
                    int pageNumber = selected[i];
                    string text = NormalizeText(pdf.ExtractPageText(pageNumber - 1));
                    if (options.IncludePageHeaders && selected.Length > 1)
                    {
                        if (sb.Length > 0) sb.AppendLine().AppendLine();
                        sb.Append("--- Stránka ").Append(pageNumber).AppendLine(" ---");
                    }
                    else if (sb.Length > 0 && text.Length > 0)
                    {
                        sb.AppendLine().AppendLine();
                    }
                    sb.Append(text);
                    foreach (char c in text) if (!char.IsWhiteSpace(c)) nonWhiteChars++;
                    done = i + 1;
                    progress?.Report(new(index, PdfFileState.Running, done, totalPages));
                }

                if (state == PdfFileState.Completed)
                {
                    string target = Path.Combine(folder, OutputFile.Unique(Path.GetFileNameWithoutExtension(source), ".txt", taken));
                    byte[] utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString());
                    await OutputFile.WriteAsync(target, "Text", output =>
                    {
                        output.Write(utf8);
                        return Task.CompletedTask;
                    });
                    outputs.Add(target);
                    note = nonWhiteChars == 0
                        ? "PDF neobsahuje textovou vrstvu (pravděpodobně sken)"
                        : $"{nonWhiteChars:N0} znaků";
                }
            }
        }
        catch (OperationCanceledException) { state = PdfFileState.Canceled; }
        catch (Exception e) { failure = PdfException.From(e); state = PdfFileState.Failed; }

        progress?.Report(new(index, state, done, totalPages, failure?.Message, outputs.Count, note));
        return new(source, state, totalPages, outputs, failure?.Code, failure?.Message, note);
    }

    private static string NormalizeText(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return raw.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine).TrimEnd();
    }
}
