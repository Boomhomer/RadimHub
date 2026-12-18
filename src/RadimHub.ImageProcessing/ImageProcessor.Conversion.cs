using System.Collections.Immutable;
using System.Diagnostics;
using ImageMagick;

namespace RadimHub.ImageProcessing;

public sealed partial class ImageProcessor
{
    internal Action? EncodingProgressForTest { get; init; }
    /// <summary>Caller streams must not alias or be mutated concurrently. A failed
    /// caller-output copy may leave partial data; only the file API is atomic.</summary>
    public Task<ImageConversionResult> ConvertAsync(Stream input, Stream output, ImageConversionOptions options,
        CancellationToken cancellationToken = default) => ConvertPageAsync(input, output, options, null, cancellationToken);

    /// <summary>
    /// Converts with an explicit editing pipeline (IC-B B3) instead of the fixed trim → resize order. The options then
    /// carry only the fixed parts (format, encoding, metadata); their resize must be None and their trim disabled.
    /// </summary>
    public Task<ImageConversionResult> ConvertAsync(Stream input, Stream output, ImageConversionOptions options, ImageEditPipeline pipeline,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        return ConvertPageAsync(input, output, options, pipeline, null, cancellationToken);
    }

    /// <summary>
    /// Converts with an optional editing pipeline and an optional compression to a target size (IC-D, RH-024). The target
    /// size is part of the fixed final phase: the edits run once and every encoding attempt starts from the finished image.
    /// </summary>
    public Task<ImageConversionResult> ConvertAsync(Stream input, Stream output, ImageConversionOptions options, ImageEditPipeline? pipeline,
        ImageTargetSize? targetSize, CancellationToken cancellationToken = default) =>
        ConvertPageAsync(input, output, options, pipeline, null, cancellationToken, targetSize);

    internal Task<ImageConversionResult> ConvertPageAsync(Stream input, Stream output, ImageConversionOptions options, int? page, CancellationToken cancellationToken)
        => ConvertPageAsync(input, output, options, null, page, cancellationToken);

    internal async Task<ImageConversionResult> ConvertPageAsync(Stream input, Stream output, ImageConversionOptions options, ImageEditPipeline? pipeline,
        int? page, CancellationToken cancellationToken, ImageTargetSize? targetSize = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var watch = Stopwatch.StartNew();
        try
        {
            Validation.Options(options, _limits);
            if (pipeline is not null) Validation.Pipeline(options, pipeline, _limits, conversion: true);
            targetSize?.Validate(options, _limits);
            Validation.Require(input is not null && output is not null && !ReferenceEquals(input, output) && output.CanWrite,
                ImageErrorCode.InvalidStream, "Vstup a výstup musí být různé platné streamy; výstup musí umožnit zápis.");
            EngineRuntime.EnsureInitialized();
            using var lease = await InputLease.OpenAsync(input, _limits, cancellationToken).ConfigureAwait(false);
            // Stream-only preflight before native decode: estimates exact pixel/memory/disk budget without allocating pixels.
            ContainerInfo header = await Task.Run(() => Preflight.Inspect(lease.Stream, _limits, cancellationToken), CancellationToken.None).ConfigureAwait(false);
            Validation.Require(header.Pages == 1 || page.HasValue || options.Format == ImageFileFormat.Tiff,
                ImageErrorCode.UnsupportedFeature, "Vícestránkový TIFF vyžaduje pro jednotlivé soubory dávkový export.");
            int count = page.HasValue ? 1 : header.Pages;
            long estimatedPixels = checked((long)header.Width * header.Height * count);
            OperationCost cost = OperationCost.ForImage(estimatedPixels, lease.Stream.Length, EngineRuntime.Budget.NativeMemoryCeiling,
                hasOutputSpool: true, hasTargetSearch: targetSize is not null, label: "konverze");
            using var budget = await EngineRuntime.Budget.AcquireAsync(cost, cancellationToken).ConfigureAwait(false);
            using var encoded = new TemporaryFile();
            ConvertedImage converted = await Task.Run(() => ConvertCore(lease.Stream, encoded.Stream, header, options, pipeline, page, cancellationToken, targetSize),
                CancellationToken.None).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            encoded.Stream.Position = 0;
            await encoded.Stream.CopyToAsync(output, 65536, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new(converted with { Elapsed = watch.Elapsed }, null);
        }
        catch (Exception exception) when (Handleable(exception))
        {
            cancellationToken.ThrowIfCancellationRequested(); return new(null, Map(exception));
        }
    }

    /// <summary>Create a new destination atomically. Existing destinations and
    /// source aliases are refused. Numbering/overwrite/batch policy belong to C.</summary>
    public async Task<ImageConversionResult> ConvertFileAsync(string inputPath, string outputPath,
        ImageConversionOptions options, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var watch = Stopwatch.StartNew();
        try
        {
            Validation.Options(options, _limits);
            string input = SafeFiles.FullPath(inputPath), output = SafeFiles.FullPath(outputPath);
            using var source = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
            SafeFiles.RejectExistingDestination(input, source, output);
            string directory = Path.GetDirectoryName(output)!;
            Validation.Require(Directory.Exists(directory), ImageErrorCode.Io, "Cílový adresář neexistuje.");
            // Shared path validation now accepts UNC names. Do not accidentally
            // enable the older path-based file saver on unqualified remote stores.
            using var outputPins = new DirectoryPins();
            _ = outputPins.Pin(directory, use: StorageUse.PublishNew);
            using var temporary = new DestinationTemporary(directory);
            ImageConversionResult result;
            using (var target = new FileStream(temporary.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            {
                temporary.Created = true;
                result = await ConvertAsync(source, target, options, cancellationToken).ConfigureAwait(false);
                if (!result.Succeeded) return result;
                await target.FlushAsync(cancellationToken).ConfigureAwait(false);
                target.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            try { File.Move(temporary.Path, output, overwrite: false); }
            catch (IOException) when (File.Exists(output))
            {
                throw new ProcessingFailure(ImageErrorCode.Collision, "Cíl vznikl během zpracování; nebyl přepsán.");
            }
            temporary.Published = true; // Publication is the commit point; late cancellation cannot roll it back.
            return result with { Image = result.Image! with { OutputPath = output, Elapsed = watch.Elapsed } };
        }
        catch (Exception exception) when (Handleable(exception))
        {
            cancellationToken.ThrowIfCancellationRequested(); return new(null, Map(exception));
        }
    }

    private ConvertedImage ConvertCore(Stream input, Stream output, ContainerInfo header, ImageConversionOptions options, ImageEditPipeline? pipeline, int? page, CancellationToken token,
        ImageTargetSize? targetSize = null)
    {
        var warnings = new List<string>();
        using var pages = new MagickImageCollection();
        using var limited = new LimitedOutput(output, _limits.MaxOutputBytes, token);
        int count = page.HasValue ? 1 : header.Pages;
        long totalPixels = 0;
        int nativeWarnings = 0;

        bool encoding = false;
        EventHandler<ProgressEventArgs> onProgress = (_, progress) =>
        {
            if (encoding) EncodingProgressForTest?.Invoke();
            progress.Cancel = token.IsCancellationRequested;
        };
        for (int index = 0; index < count; index++)
        {
            input.Position = 0;
            var image = new MagickImage();
            pages.Add(image);
            image.Warning += (_, warning) => { if (NativeWarnings.Counts(warning)) Interlocked.Increment(ref nativeWarnings); };
            image.Progress += onProgress;
            var settings = new MagickReadSettings { Format = NativeFormat(header.Format) };
            if (header.Pages > 1) { settings.FrameIndex = (uint)(page ?? index); settings.FrameCount = 1; }
            settings.SetDefine(MagickFormat.Png, "preserve-iCCP", true);
            try { image.Read(input, settings); }
            catch (MagickException) when (input is WindowStream { Failure: not null } window)
            { throw new ProcessingFailure(window.Failure.Code, window.Failure.Message, window.Failure.Detail); }
            token.ThrowIfCancellationRequested();
            Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Obrazová data byla načtena s upozorněním na chybu.");
            Validation.Dimensions(image.Width, image.Height, _limits);
            Validation.Require(image.Depth <= 8, ImageErrorCode.UnsupportedBitDepth, "Dekódovaná data mají vyšší bitovou hloubku.");
            image.AutoOrient(); image.ResetPage(); token.ThrowIfCancellationRequested();
            ImageTransforms.NormalizeColors(image, _limits); token.ThrowIfCancellationRequested();
            // Fixed preparation above; the orderable editing part; the fixed final part below.
            if (pipeline is null)
            {
                ImageTransforms.Trim(image, options.WhiteBorderTrim, token);
                ImageTransforms.Resize(image, options.Resize, _limits, token);
            }
            else pipeline.Apply(image, _limits, token, warnings);
            Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Obrazová transformace skončila s upozorněním na chybu.");
            ImageTransforms.Metadata(image, options, warnings);
            Validation.Dimensions(image.Width, image.Height, _limits);
            Validation.CodecDimensions(image.Width, image.Height, options.Format);
            totalPixels = checked(totalPixels + (long)image.Width * image.Height);
            Validation.Require(totalPixels <= _limits.MaxPixels, ImageErrorCode.ResourceLimit,
                $"Součet pixelů výstupu ({Validation.FormatMpx(totalPixels)}) překračuje limit {Validation.FormatMpx(_limits.MaxPixels)}. Zmenšete rozměry obrázku.");
            ImageTransforms.ConfigureEncoding(image, options);
            image.Progress -= onProgress;
            image.Progress += onProgress;
        }
        encoding = true;
        if (targetSize is not null)
        {
            Validation.Require(pages.Count == 1, ImageErrorCode.UnsupportedFeature, "Cílová velikost platí jen pro jednostránkový výstup.");
            var report = EncodeToTarget(pages[0], options, targetSize, limited, warnings, () => Interlocked.Increment(ref nativeWarnings), onProgress, token);
            if (limited.Failure is { } overflow) throw new ProcessingFailure(overflow.Code, overflow.Message, overflow.Detail);
            Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Obrazový engine ohlásil chybu při zápisu.");
            return new(options.Format, report.Width, report.Height, output.Length, TimeSpan.Zero, warnings.ToImmutableArray()) { TargetSize = report };
        }
        try
        {
            if (pages.Count == 1) pages[0].Write(limited, NativeFormat(options.Format));
            else pages.Write(limited, NativeFormat(options.Format));
        }
        catch (MagickException) when (limited.Failure is not null)
        { throw new ProcessingFailure(limited.Failure.Code, limited.Failure.Message, limited.Failure.Detail); }
        token.ThrowIfCancellationRequested();
        if (limited.Failure is { } failed) throw new ProcessingFailure(failed.Code, failed.Message, failed.Detail);
        Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Obrazový engine ohlásil chybu při zápisu.");
        Validation.Dimensions(pages[0].Width, pages[0].Height, _limits);
        return new(options.Format, (int)pages[0].Width, (int)pages[0].Height, output.Length, TimeSpan.Zero, warnings.ToImmutableArray());
    }
}
