using System.Collections.Immutable;
using System.Diagnostics;
using ImageMagick;

namespace RadimHub.ImageProcessing;

public sealed partial class ImageProcessor
{
    internal Action? EncodingProgressForTest { get; init; }
    /// <summary>Caller streams must not alias or be mutated concurrently. A failed
    /// caller-output copy may leave partial data; only the file API is atomic.</summary>
    public async Task<ImageConversionResult> ConvertAsync(Stream input, Stream output, ImageConversionOptions options,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool admitted = false; var watch = Stopwatch.StartNew();
        try
        {
            Validation.Options(options, _limits);
            Validation.Require(input is not null && output is not null && !ReferenceEquals(input, output) && output.CanWrite,
                ImageErrorCode.InvalidStream, "Vstup a výstup musí být různé platné streamy; výstup musí umožnit zápis.");
            EngineRuntime.EnsureInitialized();
            await EngineRuntime.Admission.WaitAsync(cancellationToken).ConfigureAwait(false); admitted = true;
            using var lease = await InputLease.OpenAsync(input, _limits, cancellationToken).ConfigureAwait(false);
            using var encoded = new TemporaryFile();
            ConvertedImage converted = await Task.Run(() => ConvertCore(lease.Stream, encoded.Stream, options, cancellationToken),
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
        finally { if (admitted) EngineRuntime.Admission.Release(); }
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

    private ConvertedImage ConvertCore(Stream input, Stream output, ImageConversionOptions options, CancellationToken token)
    {
        ContainerInfo header = Preflight.Inspect(input, _limits, token);
        using var image = new MagickImage(); var warnings = new List<string>();
        int nativeWarnings = 0;
        image.Warning += (_, _) => Interlocked.Increment(ref nativeWarnings);
        bool encoding = false;
        EventHandler<ProgressEventArgs> onProgress = (_, progress) =>
        {
            if (encoding) EncodingProgressForTest?.Invoke();
            progress.Cancel = token.IsCancellationRequested;
        };
        image.Progress += onProgress;
        var settings = new MagickReadSettings { Format = NativeFormat(header.Format) };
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
        ImageTransforms.Trim(image, options.WhiteBorderTrim, token);
        ImageTransforms.Resize(image, options.Resize, _limits, token);
        Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Obrazová transformace skončila s upozorněním na chybu.");
        ImageTransforms.Metadata(image, options, warnings);
        using var limited = new LimitedOutput(output, _limits.MaxOutputBytes, token);
        encoding = true;
        // Native read/transforms can replace the image instance/monitor. Rebind
        // at the encode boundary so cancellation is also observed by its coder.
        image.Progress -= onProgress;
        image.Progress += onProgress;
        try { ImageTransforms.Encode(image, limited, options); }
        catch (MagickException) when (limited.Failure is not null)
        { throw new ProcessingFailure(limited.Failure.Code, limited.Failure.Message, limited.Failure.Detail); }
        token.ThrowIfCancellationRequested();
        if (limited.Failure is { } failed) throw new ProcessingFailure(failed.Code, failed.Message, failed.Detail);
        Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Obrazový engine ohlásil chybu při zápisu.");
        Validation.Dimensions(image.Width, image.Height, _limits);
        return new(options.Format, (int)image.Width, (int)image.Height, output.Length, TimeSpan.Zero, warnings.ToImmutableArray());
    }
}
