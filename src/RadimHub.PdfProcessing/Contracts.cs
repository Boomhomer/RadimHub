namespace RadimHub.PdfProcessing;

public enum PdfErrorCode { NotPdf, Password, UnsupportedSecurity, TooLarge, Page, Read, Write }

/// <summary>An expected failure of one PDF. The message is Czech and can be shown to the user.</summary>
public sealed class PdfException(PdfErrorCode code, string message, Exception? inner = null) : Exception(message, inner)
{
    public PdfErrorCode Code { get; } = code;
}

/// <summary>Limits of one source PDF. The size of a page is limited by ImageProcessing.</summary>
public static class PdfLimits
{
    public const long MaxFileBytes = 1L << 30;
    public const int MaxPages = 5000;
    public const int MinDpi = 36, MaxDpi = 1200;
}

public sealed record PdfConversionOptions
{
    public int Dpi { get; init; } = 200;
    /// <summary>JPEG quality 1 to 100.</summary>
    public int Quality { get; init; } = 90;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Dpi, PdfLimits.MinDpi, nameof(Dpi));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Dpi, PdfLimits.MaxDpi, nameof(Dpi));
        ArgumentOutOfRangeException.ThrowIfLessThan(Quality, 1, nameof(Quality));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Quality, 100, nameof(Quality));
    }
}

public enum PdfFileState { Running, Completed, Failed, Canceled }

/// <summary>State of the source at <paramref name="Index"/> after a change. <paramref name="PageCount"/> is 0 until the PDF is open.</summary>
public sealed record PdfBatchProgress(int Index, PdfFileState State, int PagesDone, int PageCount, string? Error = null);

/// <summary>Outputs are complete images in page order; a failed or canceled file keeps those already written.</summary>
public sealed record PdfFileResult(string Source, PdfFileState State, int PageCount, IReadOnlyList<string> Outputs, PdfErrorCode? Code = null, string? Error = null);

/// <summary>One result per source, in the order of the sources.</summary>
public sealed record PdfBatchResult(string Folder, bool Canceled, IReadOnlyList<PdfFileResult> Files);
