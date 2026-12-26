namespace RadimHub.PdfProcessing;

public enum PdfErrorCode { NotPdf, Password, UnsupportedSecurity, TooLarge, Page, Read, Write, Unexpected }

/// <summary>An expected failure of one PDF. The message is Czech and can be shown to the user.</summary>
public sealed class PdfException(PdfErrorCode code, string message, Exception? inner = null) : Exception(message, inner)
{
    public PdfErrorCode Code { get; } = code;
}

/// <summary>Limits of one source PDF. ImageProcessing also limits the dimensions of a page.</summary>
public static class PdfLimits
{
    public const long MaxFileBytes = 1L << 30;
    public const int MaxPages = 5000;
    /// <summary>Uncompressed 24-bit bitmap of one page: about 178 million pixels, enough for A0 at 300 DPI.</summary>
    public const long MaxPageBytes = 512L << 20;
    public const int MinDpi = 36, MaxDpi = 1200;
}

public sealed record PdfConversionOptions
{
    public int Dpi { get; init; } = 200;
    /// <summary>JPEG quality 1 to 100.</summary>
    public int Quality { get; init; } = 90;

    internal void Validate()
    {
        if (Dpi is < PdfLimits.MinDpi or > PdfLimits.MaxDpi)
            throw new ArgumentOutOfRangeException(nameof(Dpi), Dpi, $"Rozlišení musí být {PdfLimits.MinDpi} až {PdfLimits.MaxDpi} DPI.");
        if (Quality is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(Quality), Quality, "Kvalita JPEG musí být 1 až 100.");
    }
}

public enum PdfFileState { Running, Completed, Failed, Canceled }

/// <summary>State of the source at <paramref name="Index"/> after a change. <paramref name="PageCount"/> is 0 until the PDF is open.</summary>
public sealed record PdfBatchProgress(int Index, PdfFileState State, int PagesDone, int PageCount, string? Error = null);

/// <summary>Outputs are complete images in page order; a failed or canceled file keeps those already written.</summary>
public sealed record PdfFileResult(string Source, PdfFileState State, int PageCount, IReadOnlyList<string> Outputs, PdfErrorCode? Code = null, string? Error = null);

/// <summary>One result per source, in the order of the sources.</summary>
public sealed record PdfBatchResult(string Folder, bool Canceled, IReadOnlyList<PdfFileResult> Files);
