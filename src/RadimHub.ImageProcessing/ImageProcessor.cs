using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>UI-independent 8-bit SDR processing. Caller streams remain open.
/// Tasks complete only after native work and owned resources have finished.</summary>
public sealed partial class ImageProcessor
{
    private readonly ImageProcessingLimits _limits;
    internal ImageProcessingLimits Limits => _limits;
    public ImageProcessor(ImageProcessingLimits? limits = null)
    {
        _limits = limits ?? new(); Validation.Limits(_limits);
    }

    /// <summary>Predicts oriented output dimensions. Returns null for invalid geometry or content-dependent trimming.</summary>
    public (int Width, int Height)? PredictSize(ImageInformation source, ImageConversionOptions options)
    {
        if (ValidateOptions(options) is not null || options.WhiteBorderTrim.Enabled) return null;
        try
        {
            var size = ImageTransforms.ScaledSize(source.OrientedWidth, source.OrientedHeight, options.Resize, _limits);
            return options.Resize.Mode is ImageResizeMode.FillCrop or ImageResizeMode.Pad
                ? (options.Resize.Width!.Value, options.Resize.Height!.Value) : size;
        }
        catch (ProcessingFailure) { return null; }
    }

    /// <summary>Predicted oriented output size through an editing pipeline; null for invalid steps or an enabled trim.</summary>
    public (int Width, int Height)? PredictSize(ImageInformation source, ImageConversionOptions options, ImageEditPipeline pipeline)
    {
        if (ValidateOptions(options, pipeline) is not null) return null;
        try { return pipeline.PredictSize(source.OrientedWidth, source.OrientedHeight, _limits); }
        catch (ProcessingFailure) { return null; }
    }

    /// <summary>Validation of fixed options together with an editing pipeline.</summary>
    public ImageProcessingError? ValidateOptions(ImageConversionOptions options, ImageEditPipeline pipeline)
    {
        try { Validation.Options(options, _limits); Validation.Pipeline(options, pipeline, _limits); return null; }
        catch (ProcessingFailure e) { return e.Error; }
    }

    /// <summary>Validation of a compression to a target size (IC-D) for the given conversion options.</summary>
    public ImageProcessingError? ValidateTargetSize(ImageConversionOptions options, ImageTargetSize target)
    {
        try { target.Validate(options, _limits); return null; }
        catch (ProcessingFailure e) { return e.Error; }
    }

    /// <summary>Pure validation shared with hosts preparing an options snapshot.</summary>
    public ImageProcessingError? ValidateOptions(ImageConversionOptions options)
    {
        try { Validation.Options(options, _limits); return null; }
        catch (ProcessingFailure e) { return e.Error; }
    }

    public async Task<ImageInspectionResult> InspectAsync(Stream input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            Validation.Require(input is not null, ImageErrorCode.InvalidStream, "Chybí vstupní stream.");
            EngineRuntime.EnsureInitialized();
            using var lease = await InputLease.OpenAsync(input!, _limits, cancellationToken).ConfigureAwait(false);
            using var budget = await EngineRuntime.Budget.AcquireAsync(OperationCost.Lightweight("inspekce"), cancellationToken).ConfigureAwait(false);
            return new(await Task.Run(() => InspectCore(lease.Stream, cancellationToken), CancellationToken.None).ConfigureAwait(false), null);
        }
        catch (Exception exception) when (Handleable(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(null, Map(exception));
        }
    }

    public async Task<ImageInspectionResult> InspectFileAsync(string inputPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            string path = SafeFiles.FullPath(inputPath);
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
            return await InspectAsync(input, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (Handleable(exception))
        {
            cancellationToken.ThrowIfCancellationRequested(); return new(null, Map(exception));
        }
    }

    private ImageInformation InspectCore(Stream stream, CancellationToken token)
    {
        ContainerInfo header = Preflight.Inspect(stream, _limits, token);
        using var image = new MagickImage();
        int warnings = 0;
        image.Warning += (_, warning) => { if (NativeWarnings.Counts(warning)) Interlocked.Increment(ref warnings); };
        image.Progress += (_, progress) => progress.Cancel = token.IsCancellationRequested;
        var settings = new MagickReadSettings { Format = NativeFormat(header.Format) };
        settings.SetDefine(MagickFormat.Png, "preserve-iCCP", true);
        try { image.Ping(stream, settings); }
        catch (MagickException) when (stream is WindowStream { Failure: not null } window)
        { throw new ProcessingFailure(window.Failure.Code, window.Failure.Message, window.Failure.Detail); }
        token.ThrowIfCancellationRequested();
        Validation.Require(warnings == 0, ImageErrorCode.InvalidImage, "Obrazový engine ohlásil poškozený nebo neplatný vstup.");
        Validation.Dimensions(image.Width, image.Height, _limits);
        Validation.Require(image.Depth <= 8, ImageErrorCode.UnsupportedBitDepth, "Vstup má vyšší než 8bitovou hloubku.");
        return new(header.Format, (int)image.Width, (int)image.Height, header.Depth, image.HasAlpha || header.HasAlpha,
            (int)image.Orientation, image.ColorSpace.ToString(), image.GetColorProfile() is not null) { FrameCount = header.Pages };
    }
    internal static MagickFormat NativeFormat(ImageFileFormat format) => ImageFormats.NativeFormat(format);
    internal static bool Handleable(Exception e) => e is ProcessingFailure or MagickException or IOException or
        UnauthorizedAccessException or ArgumentException or NotSupportedException or OverflowException or ObjectDisposedException or
        System.Xml.XmlException or OperationCanceledException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TypeInitializationException;
    internal static ImageProcessingError Map(Exception e) => e switch
    {
        ProcessingFailure p => p.Error,
        MagickCacheErrorException => new(ImageErrorCode.ResourceLimit,
            "Obrazový engine vyčerpal povolenou dočasnou diskovou cache. Zkuste zmenšit rozměry obrázku nebo uvolnit místo na disku dočasných souborů.", e.Message),
        MagickResourceLimitErrorException => new(ImageErrorCode.ResourceLimit,
            "Obrazový engine narazil na limit paměti, rozměrů nebo počtu pixelů pro toto zpracování. Zkuste zmenšit rozměry obrázku nebo uvolnit paměť RAM.", e.Message),
        MagickCorruptImageErrorException => new(ImageErrorCode.InvalidImage,
            "Obrázek je poškozený nebo neúplný a nelze ho bezpečně načíst.", e.Message),
        MagickCoderErrorException => new(ImageErrorCode.InvalidImage,
            "Kodek formátu nedokázal obrázek bezpečně přečíst nebo zapsat (může jít o poškozená data nebo omezení formátu).", e.Message),
        MagickException => new(ImageErrorCode.InvalidImage, "Obrázek nelze bezpečně zpracovat.", e.Message),
        InvalidDataException or EndOfStreamException => new(ImageErrorCode.InvalidImage, "Obrazová data jsou neplatná nebo zkrácená.", e.Message),
        System.Xml.XmlException => new(ImageErrorCode.InvalidImage, "XMP metadata obsahují neplatné nebo zakázané XML.", e.Message),
        DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TypeInitializationException => new(ImageErrorCode.UnsupportedPlatform, "Nativní obrazový engine není dostupný nebo nemá správnou architekturu.", e.Message),
        IOException io when IsDiskFull(io) => new(ImageErrorCode.ResourceLimit, "Na cílovém nebo dočasném disku došlo volné místo.", io.Message),
        IOException or UnauthorizedAccessException => new(ImageErrorCode.Io, "Chyba při čtení nebo zápisu obrazových dat.", e.Message),
        _ => new(ImageErrorCode.InvalidStream, "Neplatný stream, cesta nebo argument.", e.Message),
    };

    private static bool IsDiskFull(IOException io)
    {
        const int ErrorDiskFull = unchecked((int)0x80070070);
        const int ErrorHandleDiskFull = unchecked((int)0x80070027);
        return io.HResult is ErrorDiskFull or ErrorHandleDiskFull;
    }
}
