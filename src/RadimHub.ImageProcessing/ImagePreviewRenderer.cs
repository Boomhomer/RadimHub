using System.Collections.Immutable;
using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>What a preview shows (IC-E, RH-023).</summary>
public enum ImagePreviewKind
{
    /// <summary>The source after the fixed preparation (orientation, sRGB), without editing steps.</summary>
    Original,
    /// <summary>The result of a conversion with the given settings, encoded in the output format and decoded again.</summary>
    Result,
    /// <summary>The input of one editing step: the enabled steps before it, losslessly (for the crop editor).</summary>
    StepInput,
}

/// <summary>A snapshot of the settings of one preview. It holds no streams or native objects.</summary>
public sealed record ImagePreviewRequest(ImagePreviewKind Kind)
{
    public ImageConversionOptions Conversion { get; init; } = new();
    public ImageEditPipeline? Pipeline { get; init; }
    public ImageTargetSize? TargetSize { get; init; }
    /// <summary>
    /// With a target size: true runs the whole quality search of the conversion; false encodes once at the highest allowed
    /// quality and marks the result an estimate (fast automatic preview).
    /// </summary>
    public bool ExactTargetSize { get; init; }
    /// <summary>The step whose input <see cref="ImagePreviewKind.StepInput"/> shows, by its stable ID.</summary>
    public Guid StepId { get; init; }
    /// <summary>Upper bound of the pixels of the displayed image; a larger image is reduced for display only.</summary>
    public long MaxDisplayPixels { get; init; } = DefaultDisplayPixels;
    public const long DefaultDisplayPixels = 4_000_000;
}

/// <summary>
/// A rendered preview. <see cref="Png"/> is a bounded PNG of <see cref="DisplayWidth"/> × <see cref="DisplayHeight"/> px of
/// the image of <see cref="Width"/> × <see cref="Height"/> px; when they differ the display is reduced and 1:1 is not pixel
/// exact. <see cref="EncodedBytes"/> is the exact size of the full-resolution encoding of this snapshot (result only); with
/// <see cref="Estimated"/> the compression to the target size was not evaluated.
/// </summary>
public sealed record ImageRenderedPreview(ImagePreviewKind Kind, byte[]? Png, int DisplayWidth, int DisplayHeight, int Width, int Height,
    long SourceBytes, ImmutableArray<string> Warnings, ImageProcessingError? Error)
{
    public ImageFileFormat? Format { get; init; }
    public long? EncodedBytes { get; init; }
    /// <summary>Encoding quality of the result for formats that use one; null otherwise.</summary>
    public int? Quality { get; init; }
    public ImageTargetSizeReport? TargetSize { get; init; }
    public bool Estimated { get; init; }
    /// <summary>Pages of the source; the preview shows the first.</summary>
    public int Pages { get; init; } = 1;
    public bool Reduced => Png is not null && (DisplayWidth != Width || DisplayHeight != Height);
    public bool Succeeded => Png is not null && Error is null;
}

/// <summary>
/// Previews through the same conversion as a batch (IC-E, RH-023): the source is opened and qualified like a batch input,
/// converted in memory by <see cref="ImageProcessor"/> with the same options, editing steps and target size, and the encoded
/// result is decoded again for display. Nothing is published, no batch exists and no file outside the engine's temporary
/// folder is written. Cancellation waits for the native work to end.
/// </summary>
public sealed class ImagePreviewRenderer
{
    private readonly ImageProcessingLimits _limits;
    /// <summary>Uses separated preview limits (<see cref="ImageProcessingLimits.PreviewDefault"/>) unless custom limits are supplied.</summary>
    public ImagePreviewRenderer(ImageProcessingLimits? limits = null) => _limits = limits ?? ImageProcessingLimits.PreviewDefault;

    public Task<ImageRenderedPreview> RenderAsync(string path, ImagePreviewRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(request);
        return Task.Run(() => RenderCoreAsync(path, request, cancellationToken), CancellationToken.None);
    }

    private async Task<ImageRenderedPreview> RenderCoreAsync(string path, ImagePreviewRequest request, CancellationToken token)
    {
        long sourceBytes = 0;
        ImageRenderedPreview Failed(ImageProcessingError error) => new(request.Kind, null, 0, 0, 0, 0, sourceBytes, [], error);
        try
        {
            token.ThrowIfCancellationRequested();
            Validation.Require(Enum.IsDefined(request.Kind) && request.MaxDisplayPixels is >= 1 and <= 64_000_000, ImageErrorCode.InvalidOptions,
                "Neplatný požadavek náhledu.");
            string input = SafeFiles.FullPath(path);
            Validation.Require(!Directory.Exists(input), ImageErrorCode.InvalidStream, "Náhled vyžaduje soubor, nikoli složku.");
            using var plan = BatchPlan.Create(new([new(input)], new() { OutputMode = BatchOutputMode.ConvertedBesideSource }), token);
            var source = plan.Sources.Single().Stream;
            sourceBytes = source.Length;
            var processor = new ImageProcessor(_limits);
            var inspection = await processor.InspectAsync(source, token).ConfigureAwait(false);
            if (inspection.Error is { } invalid) return Failed(invalid);
            source.Position = 0;
            var info = inspection.Image!;
            return request.Kind switch
            {
                ImagePreviewKind.Original => await OriginalAsync(processor, source, info, request, sourceBytes, token).ConfigureAwait(false),
                ImagePreviewKind.StepInput => await StepInputAsync(processor, source, info, request, sourceBytes, token).ConfigureAwait(false),
                _ => await ResultAsync(processor, source, info, request, sourceBytes, token).ConfigureAwait(false),
            };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception e) when (ImageProcessor.Handleable(e)) { return Failed(ImageProcessor.Map(e)); }
    }

    private static ImageResizeOptions Fit(int width, int height, long maxPixels)
    {
        if ((long)width * height <= maxPixels) return new();
        double scale = Math.Sqrt(maxPixels / ((double)width * height));
        int w = (int)Math.Max(1, Math.Floor(width * scale)), h = (int)Math.Max(1, Math.Floor(height * scale));
        return new() { Mode = ImageResizeMode.Fit, Width = w, Height = h };
    }

    /// <summary>The source after orientation and sRGB as a lossless PNG, reduced only when over the display bound.</summary>
    private static async Task<ImageRenderedPreview> OriginalAsync(ImageProcessor processor, FileStream source, ImageInformation info,
        ImagePreviewRequest request, long sourceBytes, CancellationToken token)
    {
        using var png = new MemoryStream();
        var options = new ImageConversionOptions { Format = ImageFileFormat.Png, PngCompression = 1, Resize = Fit(info.OrientedWidth, info.OrientedHeight, request.MaxDisplayPixels) };
        var result = await processor.ConvertPageAsync(source, png, options, null, 0, token).ConfigureAwait(false);
        if (!result.Succeeded) return new(request.Kind, null, 0, 0, info.OrientedWidth, info.OrientedHeight, sourceBytes, [], result.Error) { Pages = info.FrameCount };
        return new(request.Kind, png.ToArray(), result.Image!.Width, result.Image.Height, info.OrientedWidth, info.OrientedHeight, sourceBytes, [], null)
        { Format = info.Format, Pages = info.FrameCount };
    }

    /// <summary>The enabled steps before <see cref="ImagePreviewRequest.StepId"/>, losslessly; later steps are not applied.</summary>
    private async Task<ImageRenderedPreview> StepInputAsync(ImageProcessor processor, FileStream source, ImageInformation info,
        ImagePreviewRequest request, long sourceBytes, CancellationToken token)
    {
        var pipeline = request.Pipeline;
        Validation.Require(pipeline is not null && pipeline.Operations.Any(o => o?.Id == request.StepId), ImageErrorCode.InvalidOptions,
            "Upravovaný krok v nastavení úprav neexistuje.");
        var before = new ImageEditPipeline(pipeline!.Operations.TakeWhile(o => o.Id != request.StepId)).WithAssets(pipeline.Assets);
        EngineRuntime.EnsureInitialized();
        using var encoded = new TemporaryFile();
        var options = new ImageConversionOptions { Format = ImageFileFormat.Png, PngCompression = 1 };
        var result = await processor.ConvertPageAsync(source, encoded.Stream, options, before, 0, token).ConfigureAwait(false);
        if (!result.Succeeded) return new(request.Kind, null, 0, 0, 0, 0, sourceBytes, [], result.Error) { Pages = info.FrameCount };
        encoded.Stream.Position = 0;
        var display = await DecodeAsync(encoded.Stream, ImageFileFormat.Png, request.MaxDisplayPixels, token).ConfigureAwait(false);
        return new(request.Kind, display.Png, display.Width, display.Height, result.Image!.Width, result.Image.Height, sourceBytes, result.Image.Warnings, null)
        { Format = ImageFileFormat.Png, Pages = info.FrameCount };
    }

    /// <summary>The conversion of the batch spooled to a temporary file (no full-size RAM copy), then decoded for display.</summary>
    private async Task<ImageRenderedPreview> ResultAsync(ImageProcessor processor, FileStream source, ImageInformation info,
        ImagePreviewRequest request, long sourceBytes, CancellationToken token)
    {
        var options = request.Conversion;
        var target = request.TargetSize;
        bool estimated = target is not null && !request.ExactTargetSize;
        // The estimate encodes once at the highest quality the target size may use; it never claims to meet the target.
        if (estimated) { options = options with { Quality = target!.MaxQuality ?? options.Quality }; target = null; }
        EngineRuntime.EnsureInitialized();
        using var encoded = new TemporaryFile();
        var result = await processor.ConvertPageAsync(source, encoded.Stream, options, request.Pipeline, 0, token, target).ConfigureAwait(false);
        if (!result.Succeeded) return new(request.Kind, null, 0, 0, 0, 0, sourceBytes, [], result.Error) { Pages = info.FrameCount, Format = options.Format };
        var image = result.Image!;
        encoded.Stream.Position = 0;
        var display = await DecodeAsync(encoded.Stream, options.Format, request.MaxDisplayPixels, token).ConfigureAwait(false);
        return new(request.Kind, display.Png, display.Width, display.Height, image.Width, image.Height, sourceBytes, image.Warnings, null)
        {
            Format = options.Format, EncodedBytes = image.BytesWritten, TargetSize = image.TargetSize, Estimated = estimated, Pages = info.FrameCount,
            Quality = image.TargetSize?.Quality ?? (ImageFormats.UsesQuality(options.Format) && !(options.Format == ImageFileFormat.WebP && options.WebPLossless) ? options.Quality : null),
        };
    }

    /// <summary>
    /// Decodes an encoding of this engine for display: preflight and limits as for every input, the native decoder of the
    /// format, no further colour transformation (the encoding is already sRGB) and no editing; reduced only over the bound.
    /// </summary>
    internal async Task<(byte[] Png, int Width, int Height)> DecodeAsync(Stream encoded, ImageFileFormat format, long maxPixels, CancellationToken token)
    {
        EngineRuntime.EnsureInitialized();
        var header = await Task.Run(() => Preflight.Inspect(encoded, _limits, token), CancellationToken.None).ConfigureAwait(false);
        OperationCost cost = OperationCost.ForImage(checked((long)header.Width * header.Height), encoded.Length,
            EngineRuntime.Budget.NativeMemoryCeiling, hasOutputSpool: false, hasTargetSearch: false, label: "náhled");
        using var budget = await EngineRuntime.Budget.AcquireAsync(cost, token).ConfigureAwait(false);
        return await Task.Run(() => DecodeCore(encoded, header, maxPixels, token), CancellationToken.None).ConfigureAwait(false);
    }

    private (byte[] Png, int Width, int Height) DecodeCore(Stream encoded, ContainerInfo header, long maxPixels, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int warnings = 0;
        using var image = new MagickImage();
        image.Warning += (_, warning) => { if (NativeWarnings.Counts(warning)) Interlocked.Increment(ref warnings); };
        image.Progress += (_, progress) => progress.Cancel = token.IsCancellationRequested;
        var settings = new MagickReadSettings { Format = ImageFormats.NativeFormat(header.Format) };
        if (header.Pages > 1) { settings.FrameIndex = 0; settings.FrameCount = 1; }
        encoded.Position = 0;
        image.Read(encoded, settings);
        token.ThrowIfCancellationRequested();
        Validation.Require(warnings == 0, ImageErrorCode.InvalidImage, "Náhled výsledku byl načten s upozorněním na chybu.");
        Validation.Dimensions(image.Width, image.Height, _limits);
        var fit = Fit((int)image.Width, (int)image.Height, maxPixels);
        if (fit.Mode == ImageResizeMode.Fit)
        {
            image.FilterType = FilterType.Lanczos;
            image.Resize(new MagickGeometry((uint)fit.Width!.Value, (uint)fit.Height!.Value) { IgnoreAspectRatio = true });
            token.ThrowIfCancellationRequested();
        }
        // The display copy carries neither metadata nor a profile; GDI+ must not apply its own colour management.
        image.Strip();
        image.Depth = 8;
        image.Settings.SetDefine(MagickFormat.Png, "compression-level", "1");
        using var png = new MemoryStream();
        // Only the coders of the engine's security policy are used (PNG, not PNG24/PNG32); the colour type is explicit.
        image.ColorType = image.HasAlpha ? ColorType.TrueColorAlpha : ColorType.TrueColor;
        image.Settings.SetDefine(MagickFormat.Png, "color-type", image.HasAlpha ? "6" : "2");
        image.Settings.SetDefine(MagickFormat.Png, "bit-depth", "8");
        image.Write(png, MagickFormat.Png);
        token.ThrowIfCancellationRequested();
        return (png.ToArray(), (int)image.Width, (int)image.Height);
    }
}
