using System.Diagnostics;
using ImageMagick;

namespace RadimHub.ImageEngine.Probe;

internal static class RobustnessTests
{
    internal static async Task Register(ProbeSuite tests, string root)
    {
        await tests.Run("depth: independent 16-bit PNG, header / ping / decoded Q8 precision", () =>
        {
            string path = Path.Combine(root, "rgb16.png");
            Fixtures.Png(path, 17, 11, sixteenBit: true);
            byte[] header = new byte[33];
            using (var file = File.OpenRead(path)) file.ReadExactly(header);
            Check.That(header[24] == 16, "Fixture not really 16-bit");
            using var ping = new MagickImage();
            ping.Ping(path);
            using var decoded = new MagickImage(path);
            Check.Dimensions(decoded, 17, 11);
            Check.That(ping.Depth == 16, "Ping cannot distinguish source depth: " + ping.Depth);
            uint firstState = unchecked(0x1234ABCDu * 1664525 + 1013904223);
            int originalSample = ((int)(firstState >> 28) << 8) | (int)((firstState >> 16) & 255);
            int quantizedSample = Check.Pixel(decoded, 0, 0).R * 257;
            Check.That(originalSample != quantizedSample, "Fixture did not exercise precision loss");
            return new { sourceHeaderDepth = header[24], pingDepth = ping.Depth, decodedDeclaredDepth = decoded.Depth,
                actualQuantumBits = Quantum.Depth, originalSample16 = originalSample, reconstructedSample16 = quantizedSample,
                sourceMustBeRejectedBeforeDecode = true,
                note = "Q8 samples cannot preserve the independently generated nonzero low 8 bits." };
        });

        await tests.Run("depth: high-depth AVIF container, ping exposes depth before Q8 decode", () =>
        {
            string path = Path.Combine(root, "high-depth.avif");
            using (var fixture = Fixtures.Patches(64, 48))
            {
                // Q8 cannot generate genuinely high-precision content. This fixture
                // verifies the encoded container depth and preflight, not 12-bit fidelity.
                fixture.Depth = 12;
                CodecTests.Encode(fixture, path, MagickFormat.Avif);
            }
            using var ping = new MagickImage();
            ping.Ping(path);
            using var decoded = new MagickImage(path);
            Check.That(ping.Depth == 12 && decoded.Depth == 12, "High-depth AVIF container was not produced/detected");
            Check.Dimensions(decoded, 64, 48);
            return new { pingDepth = ping.Depth, actualQuantumBits = Quantum.Depth,
                note = "Container-depth test, content generated at 8-bit precision. Independently generated precision test is the 16-bit PNG." };
        });

        await tests.Run("animation: animated WebP, collection preflight sees both frames", () =>
        {
            string path = Path.Combine(root, "animated.webp");
            using (var frames = new MagickImageCollection())
            {
                frames.Add(Fixtures.Patches(64, 48));
                frames.Add(new MagickImage(MagickColors.Blue, 64, 48));
                foreach (var frame in frames) frame.AnimationDelay = 10;
                frames.Write(path, MagickFormat.WebP);
            }
            var info = MagickImageInfo.ReadCollection(path).ToArray();
            using var decoded = new MagickImageCollection(path);
            Check.That(info.Length == 2 && decoded.Count == 2, "Animated WebP was silently reduced to first frame");
            Check.That(Check.Pixel(decoded[0], 10, 10).R > 150 && Check.Pixel(decoded[1], 10, 10).B > 230,
                "Animated WebP frame content not decoded");
            return new { preflightFrames = info.Length, decodedFrames = decoded.Count };
        });

        await tests.Run("animation: independent APNG acTL, characterize PNG reader first-frame behavior", () =>
        {
            string path = Path.Combine(root, "animated.png");
            Fixtures.Png(path, 32, 24, animated: true);
            var info = MagickImageInfo.ReadCollection(path).ToArray();
            using var decoded = new MagickImage(path);
            Check.Dimensions(decoded, 32, 24);
            // A valid two-frame acTL is generated independently; PNG's reader may
            // expose only the default image. B must inspect acTL rather than trust Count.
            Check.That(info.Length >= 1, "APNG default image could not be read");
            return new { declaredFrames = 2, magickPingFrames = info.Length,
                needsIndependentPngAnimationGuard = info.Length != 2 };
        });

        await tests.Run("multi-image: AVIF collection characterization and real decode", () =>
        {
            string path = Path.Combine(root, "multi.avif");
            using (var frames = new MagickImageCollection())
            {
                frames.Add(Fixtures.Patches(64, 48));
                frames.Add(new MagickImage(MagickColors.Blue, 64, 48));
                foreach (var frame in frames)
                {
                    frame.AnimationDelay = 10;
                    frame.Settings.SetDefine(MagickFormat.Heic, "speed", "8");
                }
                frames.Write(path, MagickFormat.Avif);
            }
            var info = MagickImageInfo.ReadCollection(path).ToArray();
            using var decoded = new MagickImageCollection(path);
            Check.That(info.Length == 2 && decoded.Count == 2, "AVIF collection is not fully detectable: " + info.Length + "/" + decoded.Count);
            byte[] prefix = new byte[32];
            using (var file = File.OpenRead(path)) file.ReadExactly(prefix);
            return new { preflightImages = info.Length, decodedImages = decoded.Count,
                brands = System.Text.Encoding.ASCII.GetString(prefix.AsSpan(8, 24)),
                delays = decoded.Select(frame => frame.AnimationDelay).ToArray(),
                note = "Self-generated sequence; external AVIF variants with both primary still and sequence need a separate container guard." };
        });

        await tests.Run("animation: AVIF primary-still major brand can hide an existing timed sequence", () =>
        {
            string source = Path.Combine(root, "multi.avif");
            string path = Path.Combine(root, "primary-with-sequence.avif");
            File.Copy(source, path, overwrite: false);
            // Same valid sequence and primary-image meta box, still-image major
            // brand. This exercises the reader's primary-image preference.
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Write))
            {
                file.Position = 8;
                file.Write("avif"u8);
            }
            var info = MagickImageInfo.ReadCollection(path).ToArray();
            using var decoded = new MagickImageCollection(path);
            Check.That(info.Length == 1 && decoded.Count == 1,
                "Pinned engine primary-still behavior changed; review the AVIF guard requirement");
            Check.Dimensions(decoded[0], 64, 48);
            return new { sourceSequenceFrames = 2, pingFrames = info.Length, decodedFrames = decoded.Count,
                needsIndependentAvifAnimationGuard = true };
        });

        foreach (MagickFormat format in CodecTests.Formats)
            await tests.Run($"corruption: reject truncated {format} header without success output", () =>
            {
                string source = Path.Combine(root, "input." + CodecTests.Extension(format));
                string path = Path.Combine(root, "broken." + CodecTests.Extension(format));
                using (var input = File.OpenRead(source))
                using (var output = new FileStream(path, FileMode.CreateNew))
                {
                    byte[] prefix = new byte[12];
                    input.ReadExactly(prefix);
                    output.Write(prefix);
                }
                try
                {
                    using var decoded = new MagickImage(path);
                    throw new InvalidOperationException("Corrupt input was accepted");
                }
                catch (MagickException exception)
                {
                    return new { exception = exception.GetType().Name, exception.Message };
                }
            });

        foreach (MagickFormat format in CodecTests.Formats)
            await tests.Run($"cancellation: already-canceled ReadAsync {format}", async () =>
            {
                using var image = new MagickImage();
                using var canceled = new CancellationTokenSource();
                canceled.Cancel();
                try
                {
                    await image.ReadAsync(Path.Combine(root, "input." + CodecTests.Extension(format)), canceled.Token);
                    throw new InvalidOperationException("ReadAsync ignored pre-cancellation");
                }
                catch (OperationCanceledException) { return (object)new { canceled = true }; }
            });

        foreach (MagickFormat format in CodecTests.Formats)
            await tests.Run($"corruption: truncated {format} payload rejected or warned, never silently accepted", () =>
            {
                string source = Path.Combine(root, "input." + CodecTests.Extension(format));
                string path = Path.Combine(root, "broken-body." + CodecTests.Extension(format));
                using (var input = File.OpenRead(source))
                using (var output = new FileStream(path, FileMode.CreateNew))
                {
                    byte[] prefix = new byte[checked((int)(input.Length / 2))];
                    input.ReadExactly(prefix);
                    output.Write(prefix);
                }
                using var image = new MagickImage();
                var warnings = new List<string>();
                image.Warning += (_, warning) => warnings.Add(warning.Message);
                string? error = null;
                try { image.Read(path); }
                catch (MagickException exception) { error = exception.Message; }
                Check.That(error is not null || warnings.Count > 0, "Truncated payload silently decoded without error/warning");
                return new { error, warnings, note = "B must handle decode warnings, not only exceptions; partial pixels are not successful conversion." };
            });

        await tests.Run("dimensions: valid unusually wide 32768x1 PNG rejected before pixel decode", () =>
        {
            string path = Path.Combine(root, "too-wide.png");
            Fixtures.Png(path, 32768, 1);
            try
            {
                using var image = new MagickImage(path);
                throw new InvalidOperationException("Engine accepted a width beyond the configured 16384 limit");
            }
            catch (MagickException exception)
            {
                return new { exception = exception.GetType().Name, exception.Message,
                    sourceWidth = 32768, sourceHeight = 1, configuredWidthLimit = ResourceLimits.Width };
            }
        });

        await tests.Run("cancellation: request from another thread inside native resize progress, await real return", async () =>
        {
            using var image = Fixtures.Patches(4000, 3000);
            using var canceled = new CancellationTokenSource();
            using var reached = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            int callbacks = 0;
            bool handshakeTimedOut = false;
            image.Progress += (_, progress) =>
            {
                if (Interlocked.Increment(ref callbacks) == 1)
                {
                    reached.Set();
                    handshakeTimedOut = !release.Wait(TimeSpan.FromSeconds(10));
                }
                progress.Cancel = canceled.IsCancellationRequested || handshakeTimedOut;
            };
            bool returnedFromNative = false;
            Task work = Task.Run(() =>
            {
                canceled.Token.ThrowIfCancellationRequested();
                try { image.Resize(1200, 900); }
                catch (MagickException) when (canceled.IsCancellationRequested) { }
                finally { returnedFromNative = true; }
                canceled.Token.ThrowIfCancellationRequested();
            });
            bool reachedNative = reached.Wait(TimeSpan.FromSeconds(10));
            var watch = Stopwatch.StartNew();
            canceled.Cancel();
            release.Set();
            bool observed = false;
            try { await work; }
            catch (OperationCanceledException) { observed = true; }
            Check.That(reachedNative && !handshakeTimedOut && callbacks > 0 && observed && returnedFromNative && work.IsCompleted,
                "Cancellation did not observe true completion of native work");
            return (object)new { callbacks, cancellationToReturnMs = watch.Elapsed.TotalMilliseconds,
                returnedFromNative, observed, publicationAttempted = false };
        });
    }
}
