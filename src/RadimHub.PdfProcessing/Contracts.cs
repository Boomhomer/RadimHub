namespace RadimHub.PdfProcessing;

public enum PdfErrorCode { NotPdf, Password, UnsupportedSecurity, TooLarge, Page, Read, Write, Unexpected }

/// <summary>An expected failure of one PDF. The message is Czech and can be shown to the user.</summary>
public sealed class PdfException(PdfErrorCode code, string message, Exception? inner = null) : Exception(message, inner)
{
    public PdfErrorCode Code { get; } = code;

    internal static PdfException From(Exception error) => error switch
    {
        PdfException e => e,
        OutOfMemoryException => new(PdfErrorCode.TooLarge, "Na převod nestačí paměť. Snižte DPI nebo zavřete jiné programy.", error),
        _ => new(PdfErrorCode.Unexpected, $"Neočekávaná chyba: {error.Message}", error)
    };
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

public enum PdfImageFormat { Jpeg, Png }

public sealed record PdfConversionOptions
{
    public PdfImageFormat Format { get; init; }
    /// <summary>The pages to convert; null converts all.</summary>
    public PageRange? Pages { get; init; }
    public int Dpi { get; init; } = 200;
    /// <summary>JPEG quality 1 to 100.</summary>
    public int Quality { get; init; } = 90;
    /// <summary>Optional in-memory passwords keyed by file path; never persisted.</summary>
    public IReadOnlyDictionary<string, string>? Passwords { get; init; }

    internal void Validate()
    {
        if (Dpi is < PdfLimits.MinDpi or > PdfLimits.MaxDpi)
            throw new ArgumentOutOfRangeException(nameof(Dpi), Dpi, $"Rozlišení musí být {PdfLimits.MinDpi} až {PdfLimits.MaxDpi} DPI.");
        if (Quality is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(Quality), Quality, "Kvalita JPEG musí být 1 až 100.");
    }
}

/// <summary>Skipped: the file itself is usable, but the common PDF was not created because of another file.</summary>
public enum PdfFileState { Running, Completed, Failed, Canceled, Skipped }

/// <summary>State of the source at <paramref name="Index"/> after a change. <paramref name="PageCount"/> is 0 until the PDF is open
/// and then the number of pages to process. <paramref name="Note"/> tells what the result does not keep.</summary>
public sealed record PdfBatchProgress(int Index, PdfFileState State, int PagesDone, int PageCount, string? Error = null, int Images = 0, string? Note = null);

/// <summary>Outputs are complete images in page order; a failed or canceled file keeps those already written.</summary>
public sealed record PdfFileResult(string Source, PdfFileState State, int PageCount, IReadOnlyList<string> Outputs, PdfErrorCode? Code = null, string? Error = null, string? Note = null);

/// <summary>One result per source, in the order of the sources.</summary>
public sealed record PdfBatchResult(string Folder, bool Canceled, IReadOnlyList<PdfFileResult> Files);
