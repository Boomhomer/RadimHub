using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

internal static class PrismCapacityTests
{
    private sealed class FixedProbe(ResourceSnapshot snapshot) : IResourceProbe
    {
        public ResourceSnapshot Sample(string cachePath) => snapshot;
    }

    /// <summary>Virtual seekable stream reporting an arbitrary 64-bit length without allocating physical bytes.</summary>
    private sealed class VirtualSizedStream(long length, bool writable = false) : Stream
    {
        private long _position;
        private long _length = length;
        public override bool CanRead => !writable;
        public override bool CanSeek => true;
        public override bool CanWrite => writable;
        public override long Length => _length;
        public override long Position { get => _position; set => _position = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin)
        {
            long next = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            if (next < 0) throw new IOException("Negative seek.");
            _position = next;
            return _position;
        }
        public override void SetLength(long value) => _length = value;
        public override void Write(byte[] buffer, int offset, int count)
        {
            _position = checked(_position + count);
            if (_position > _length) _length = _position;
        }
    }

    internal static async Task Run(Suite suite, bool includeHeavyRealConversions = true)
    {
        // ---- PC-02 / PC-04: Synthetic 64-bit boundary, limits, codec limits & diagnostics ----
        await suite.Run("PC-02/04: 64-bit 2 GiB output and 1 GiB input boundary checks without physical 2 GiB files", async () =>
        {
            var limits = new ImageProcessingLimits();
            Require(limits.MaxInputBytes == 1L * 1024 * 1024 * 1024);
            Require(limits.MaxOutputBytes == 2L * 1024 * 1024 * 1024);
            Require(limits.MaxPixels == 250_000_000);
            Require(limits.MaxDimension == 32_768);

            // Exact 2 GiB allowed by LimitedOutput, 2 GiB + 1 refused with Czech diagnostic naming "2 GiB"
            using var vOut = new VirtualSizedStream(0, writable: true);
            using var limited = new LimitedOutput(vOut, ImageProcessingLimits.DefaultMaxOutputBytes, CancellationToken.None);
            limited.Seek(ImageProcessingLimits.DefaultMaxOutputBytes - 4, SeekOrigin.Begin);
            limited.Write(new byte[4]);
            Require(limited.Position == ImageProcessingLimits.DefaultMaxOutputBytes, "Exact 2 GiB write must succeed");
            bool overflowCaught = false;
            try { limited.Write(new byte[1]); }
            catch (ProcessingFailure pf)
            {
                overflowCaught = pf.Error.Code == ImageErrorCode.ResourceLimit && pf.Error.Message.Contains("2 GiB");
            }
            Require(overflowCaught, "2 GiB + 1 must fail with ResourceLimit naming 2 GiB");

            // Seekable 1 GiB + 1 input refused with Czech diagnostic naming "1 GiB"
            using var vIn = new VirtualSizedStream(ImageProcessingLimits.DefaultMaxInputBytes + 1, writable: false);
            bool inputTooLarge = false;
            try { using var _ = await InputLease.OpenAsync(vIn, limits, CancellationToken.None); }
            catch (ProcessingFailure pf)
            {
                inputTooLarge = pf.Error.Code == ImageErrorCode.ResourceLimit && pf.Error.Message.Contains("1 GiB");
            }
            Require(inputTooLarge, "1 GiB + 1 input must fail with ResourceLimit naming 1 GiB");

            // Widening beyond process ceilings is rejected
            bool widenedRejected = false;
            try { _ = new ImageProcessor(new() { MaxInputBytes = ImageProcessingLimits.DefaultMaxInputBytes + 1 }); }
            catch (ArgumentOutOfRangeException) { widenedRejected = true; }
            Require(widenedRejected, "Widening MaxInputBytes beyond 1 GiB must throw");

            widenedRejected = false;
            try { _ = new ImageProcessor(new() { MaxOutputBytes = ImageProcessingLimits.DefaultMaxOutputBytes + 1 }); }
            catch (ArgumentOutOfRangeException) { widenedRejected = true; }
            Require(widenedRejected, "Widening MaxOutputBytes beyond 2 GiB must throw");

            widenedRejected = false;
            try { _ = new ImageProcessor(new() { MaxPixels = ImageProcessingLimits.DefaultMaxPixels + 1 }); }
            catch (ArgumentOutOfRangeException) { widenedRejected = true; }
            Require(widenedRejected, "Widening MaxPixels beyond 250 Mpx must throw");

            widenedRejected = false;
            try { _ = new ImageProcessor(new() { MaxDimension = ImageProcessingLimits.DefaultMaxDimension + 1 }); }
            catch (ArgumentOutOfRangeException) { widenedRejected = true; }
            Require(widenedRejected, "Widening MaxDimension beyond 32 768 must throw");
        });

        await suite.Run("PC-02/04: dimension, pixel, 64-bit overflow, WebP 16383 codec limit, and BMP int.MinValue checks", () =>
        {
            var limits = new ImageProcessingLimits();
            // Valid boundary near 250 Mpx and 32 768 px
            Validation.Dimensions(32_768, 7_629, limits); // 249,987,072 px <= 250,000,000
            Validation.CodecDimensions(32_768, 7_629, ImageFileFormat.Png);
            Validation.CodecDimensions(32_768, 7_629, ImageFileFormat.Jpeg);
            Validation.CodecDimensions(32_768, 7_629, ImageFileFormat.Tiff);

            // Side limit diagnostic
            bool sideCaught = false;
            try { Validation.Dimensions(32_769, 100, limits); }
            catch (ProcessingFailure pf) { sideCaught = pf.Error.Code == ImageErrorCode.ResourceLimit && pf.Error.Message.Contains("32") && pf.Error.Message.Contains("768"); }
            Require(sideCaught, "Side > 32768 must fail with explicit side limit");

            // Pixel limit diagnostic (each side <= 32768, product = 300 Mpx > 250 Mpx)
            bool pxCaught = false;
            try { Validation.Dimensions(20_000, 15_000, limits); }
            catch (ProcessingFailure pf) { pxCaught = pf.Error.Code == ImageErrorCode.ResourceLimit && pf.Error.Message.Contains("250") && pf.Error.Message.Contains("Mpx"); }
            Require(pxCaught, "300 Mpx must fail with explicit 250 Mpx limit");

            // Overflow-safe check on huge 64-bit dimensions
            bool ovCaught = false;
            try { Validation.Dimensions(long.MaxValue, long.MaxValue, limits); }
            catch (ProcessingFailure pf) { ovCaught = pf.Error.Code == ImageErrorCode.ResourceLimit; }
            Require(ovCaught, "Extreme dimensions must fail safely as ResourceLimit");

            // WebP codec 16 383 px ceiling
            bool webpCaught = false;
            try { Validation.CodecDimensions(20_000, 1000, ImageFileFormat.WebP); }
            catch (ProcessingFailure pf) { webpCaught = pf.Error.Code == ImageErrorCode.ResourceLimit && pf.Error.Message.Contains("16") && pf.Error.Message.Contains("383"); }
            Require(webpCaught, "WebP > 16383 must fail with explicit codec diagnostic");

            // BMP int.MinValue height must fail cleanly as InvalidImage without OverflowException
            byte[] badBmp = new byte[54];
            badBmp[0] = (byte)'B'; badBmp[1] = (byte)'M';
            BinaryPrimitives.WriteUInt32LittleEndian(badBmp.AsSpan(2), (uint)badBmp.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(badBmp.AsSpan(10), 54);
            BinaryPrimitives.WriteUInt32LittleEndian(badBmp.AsSpan(14), 40);
            BinaryPrimitives.WriteInt32LittleEndian(badBmp.AsSpan(18), 10);
            BinaryPrimitives.WriteInt32LittleEndian(badBmp.AsSpan(22), int.MinValue);
            using var ms = new MemoryStream(badBmp);
            bool bmpRefused = false;
            try { Preflight.Inspect(ms, limits, CancellationToken.None); }
            catch (ProcessingFailure pf) { bmpRefused = pf.Error.Code == ImageErrorCode.InvalidImage; }
            Require(bmpRefused, "BMP with int.MinValue height must be refused as InvalidImage");

            // Separated preview limits stay stricter than full conversion limits
            var preview = ImageProcessingLimits.PreviewDefault;
            Require(preview.MaxInputBytes < limits.MaxInputBytes && preview.MaxOutputBytes < limits.MaxOutputBytes && preview.MaxPixels < limits.MaxPixels,
                "PreviewDefault must stay strictly tighter than full conversion defaults");
            return Task.CompletedTask;
        });

        // ---- PC-03: Adaptive ResourceBudget concurrency, serialization, cancellation, simulated low RAM/disk, orphan cleanup ----
        await suite.Run("PC-03: adaptive ResourceBudget runs small ops concurrently and serializes large ops exclusively", async () =>
        {
            var probe = new FixedProbe(new ResourceSnapshot(16L << 30, 8L << 30, 40L << 30));
            var budget = new ResourceBudget(() => Root, probe, maxSmallConcurrency: 3);
            var small = OperationCost.ForImage(2_000_000, 1_000_000, budget.NativeMemoryCeiling, true, false, "malá");
            var large = OperationCost.ForImage(45_441_024, 15_000_000, budget.NativeMemoryCeiling, true, false, "velká");
            Require(!small.IsLarge && large.IsLarge, "Classification mismatch");

            // 1. Small operations run concurrently (>= 2 simultaneously)
            using var gate = new ManualResetEventSlim(false);
            int running = 0, peakSmall = 0;
            Task[] smalls = Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
            {
                using var lease = await budget.AcquireAsync(small, CancellationToken.None);
                int now = Interlocked.Increment(ref running);
                int prev;
                do { prev = Volatile.Read(ref peakSmall); } while (now > prev && Interlocked.CompareExchange(ref peakSmall, now, prev) != prev);
                if (now >= 2) gate.Set();
                gate.Wait(TimeSpan.FromSeconds(3));
                await Task.Delay(30);
                Interlocked.Decrement(ref running);
            })).ToArray();
            await Task.WhenAll(smalls);
            Require(peakSmall >= 2, $"Expected concurrent small operations, peak={peakSmall}");
            Require(budget.ActiveCount == 0 && budget.ReservedRam == 0 && budget.ReservedDisk == 0, "Budget leaked after small ops");

            // 2. Large operation waits until running small finishes, then runs exclusively (active == 1) and blocks newcomers
            var smallLease = await budget.AcquireAsync(small, CancellationToken.None);
            var largeTask = budget.AcquireAsync(large, CancellationToken.None).AsTask();
            await Task.Delay(40);
            Require(!largeTask.IsCompleted, "Large op must wait for active small op");
            var queuedSmallTask = budget.AcquireAsync(small, CancellationToken.None).AsTask();
            await Task.Delay(30);
            Require(!queuedSmallTask.IsCompleted, "Queued small op must not starve waiting large op");

            smallLease.Dispose();
            var largeLease = await largeTask;
            Require(budget.ActiveCount == 1 && !queuedSmallTask.IsCompleted, "Large op must run exclusively");
            largeLease.Dispose();
            var queuedSmallLease = await queuedSmallTask;
            queuedSmallLease.Dispose();
            Require(budget.ActiveCount == 0 && budget.ReservedRam == 0 && budget.ReservedDisk == 0, "Budget leaked after serialization test");

            // 3. Cancellation while queued releases waiter cleanly without deadlock
            var holdLarge = await budget.AcquireAsync(large, CancellationToken.None);
            using var cts = new CancellationTokenSource(40);
            bool canceled = false;
            try { using var _ = await budget.AcquireAsync(small, cts.Token); }
            catch (OperationCanceledException) { canceled = true; }
            Require(canceled, "Queued waiter must cancel cleanly");
            holdLarge.Dispose();
            Require(budget.ActiveCount == 0, "Budget must be idle after cancel");
        });

        await suite.Run("PC-03/04: simulated low RAM and low disk reject safely with explicit Czech diagnostics", async () =>
        {
            // Simulated low RAM (600 MiB avail -> only ~88 MiB above 512 MiB headroom)
            var lowRamProbe = new FixedProbe(new ResourceSnapshot(4L << 30, 600L << 20, 40L << 30));
            var ramBudget = new ResourceBudget(() => Root, lowRamProbe);
            var huge = OperationCost.ForImage(100_000_000, 20_000_000, ramBudget.NativeMemoryCeiling, true, false, "konverze 100 Mpx");
            bool ramFailed = false;
            try { using var _ = await ramBudget.AcquireAsync(huge, CancellationToken.None); }
            catch (ProcessingFailure pf) { ramFailed = pf.Error.Code == ImageErrorCode.ResourceLimit && pf.Error.Message.Contains("RAM"); }
            Require(ramFailed, "Low RAM simulation must fail with RAM diagnostic");

            // Simulated low disk (1.5 GiB free < 2 GiB reserve -> 0 cache budget)
            var lowDiskProbe = new FixedProbe(new ResourceSnapshot(16L << 30, 8L << 30, 1536L << 20));
            var diskBudget = new ResourceBudget(() => Root, lowDiskProbe);
            var medium = OperationCost.ForImage(10_000_000, 10_000_000, diskBudget.NativeMemoryCeiling, true, false, "konverze");
            bool diskFailed = false;
            try { using var _ = await diskBudget.AcquireAsync(medium, CancellationToken.None); }
            catch (ProcessingFailure pf) { diskFailed = pf.Error.Code == ImageErrorCode.ResourceLimit && pf.Error.Message.Contains("diskovou cache"); }
            Require(diskFailed, "Low disk simulation must fail with disk cache diagnostic");

            // Also verify end-to-end through ImageProcessor with EngineRuntime.Budget.OverrideProbeForTest
            using (EngineRuntime.Budget.OverrideProbeForTest(lowDiskProbe))
            {
                using var input = File.OpenRead(FilePath("input.Png"));
                using var output = new MemoryStream();
                var res = await Processor.ConvertAsync(input, output, new ImageConversionOptions { Format = ImageFileFormat.Jpeg });
                Require(!res.Succeeded && res.Error!.Code == ImageErrorCode.ResourceLimit && res.Error.Message.Contains("diskovou cache"),
                    $"Expected disk cache refusal, got: {res.Error}");
            }
        });

        await suite.Run("PC-03: orphaned cache directory sweep cleans dead-PID dirs and preserves locked active dirs", () =>
        {
            string fakeTemp = Path.Combine(Root, "fake-temp");
            Directory.CreateDirectory(fakeTemp);
            string deadDir = Path.Combine(fakeTemp, "RadimHub.ImageProcessing-999999-" + Guid.NewGuid().ToString("N"));
            string liveDir = Path.Combine(fakeTemp, $"RadimHub.ImageProcessing-{Environment.ProcessId}-" + Guid.NewGuid().ToString("N"));
            string unrelatedDir = Path.Combine(fakeTemp, "OtherApp-Temp");
            Directory.CreateDirectory(deadDir);
            Directory.CreateDirectory(liveDir);
            Directory.CreateDirectory(unrelatedDir);
            File.WriteAllText(Path.Combine(deadDir, "stale.tmp"), "x");
            using var activeLock = new FileStream(Path.Combine(liveDir, ".owner.lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

            int swept = EngineRuntime.SweepOrphanedRoots(fakeTemp);
            Require(swept == 1 && !Directory.Exists(deadDir) && Directory.Exists(liveDir) && Directory.Exists(unrelatedDir),
                $"Sweep mismatch: swept={swept}, dead={Directory.Exists(deadDir)}, live={Directory.Exists(liveDir)}, other={Directory.Exists(unrelatedDir)}");
            return Task.CompletedTask;
        });

        if (!includeHeavyRealConversions) return;

        // ---- PC-05: Real conversions (normal alpha PNG, ~15 MB PNG, 45.4 Mpx alpha PNG + preview, ~100 Mpx PNG) ----
        await suite.Run("PC-05: real normal PNG (800x600 RGBA) -> PNG (alpha preserved) & JPEG, original intact", async () =>
        {
            string src = Path.Combine(Root, "real-normal-alpha.png");
            CreateSmoothAlphaPng(src, 800, 600);
            await VerifyConversionPair("Normal 800x600 RGBA", src, 800, 600, expectAlphaPng: true);
        });

        await suite.Run("PC-05: real ~15 MB PNG (2500x2100 noisy RGB) -> PNG & JPEG, original intact", async () =>
        {
            string src = Path.Combine(Root, "real-15mb.png");
            CreateNoisyRgbPng(src, 2500, 2100);
            long size = new FileInfo(src).Length;
            Require(size is >= 12L * 1024 * 1024 and <= 20L * 1024 * 1024, $"Expected ~15 MB PNG, got {size:N0} B");
            await VerifyConversionPair($"~15 MB PNG ({Validation.FormatBytes(size)})", src, 2500, 2100, expectAlphaPng: false);
        });

        await suite.Run("PC-05: real 45.4 Mpx PNG (8256x5504 RGBA) -> PNG (alpha), JPEG & reduced preview <= 4 Mpx", async () =>
        {
            string src = Path.Combine(Root, "real-45mpx-8256x5504.png");
            CreateSmoothAlphaPng(src, 8256, 5504);
            long size = new FileInfo(src).Length;
            await VerifyConversionPair($"45.4 Mpx PNG ({Validation.FormatBytes(size)})", src, 8256, 5504, expectAlphaPng: true);

            // Preview must succeed without requiring a giant 45 Mpx display bitmap (<= 4 Mpx display PNG)
            var swPrev = Stopwatch.StartNew();
            var renderer = new ImagePreviewRenderer();
            var preview = await renderer.RenderAsync(src, new ImagePreviewRequest(ImagePreviewKind.Original));
            swPrev.Stop();
            Require(preview.Succeeded && preview.Width == 8256 && preview.Height == 5504 && preview.Reduced &&
                (long)preview.DisplayWidth * preview.DisplayHeight <= ImagePreviewRequest.DefaultDisplayPixels,
                $"45.4 Mpx preview invalid: ok={preview.Succeeded}, err={preview.Error}, disp={preview.DisplayWidth}x{preview.DisplayHeight}");
            Console.WriteLine($"  45.4 Mpx preview: {preview.Width}x{preview.Height} -> display {preview.DisplayWidth}x{preview.DisplayHeight} ({preview.Png!.Length / 1024} KiB PNG) in {swPrev.ElapsedMilliseconds} ms");
        });

        await suite.Run("PC-05: real ~100 Mpx PNG (12000x8400 = 100.8 Mpx) -> JPEG & PNG, peak memory and clean cache", async () =>
        {
            string src = Path.Combine(Root, "real-100mpx-12000x8400.png");
            CreateSmoothRgbPng(src, 12000, 8400);
            long size = new FileInfo(src).Length;
            await VerifyConversionPair($"100.8 Mpx PNG ({Validation.FormatBytes(size)})", src, 12000, 8400, expectAlphaPng: false);
        });
    }

    private static async Task VerifyConversionPair(string label, string srcPath, int expectedW, int expectedH, bool expectAlphaPng)
    {
        byte[] origHash = SHA256.HashData(await File.ReadAllBytesAsync(srcPath));
        string jpgOut = Path.Combine(Root, Path.GetFileNameWithoutExtension(srcPath) + ".jpg");
        string pngOut = Path.Combine(Root, Path.GetFileNameWithoutExtension(srcPath) + "-conv.png");

        var swJpg = Stopwatch.StartNew();
        var jpg = await Processor.ConvertFileAsync(srcPath, jpgOut, new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = 85 });
        swJpg.Stop();
        Require(jpg.Succeeded && jpg.Image!.Width == expectedW && jpg.Image.Height == expectedH, $"{label} -> JPEG failed: {jpg.Error}");
        var jpgInfo = await Processor.InspectFileAsync(jpgOut);
        Require(jpgInfo.Succeeded && jpgInfo.Image!.Width == expectedW && jpgInfo.Image.Height == expectedH && !jpgInfo.Image.HasAlpha, $"{label} JPEG verify failed");

        var swPng = Stopwatch.StartNew();
        var png = await Processor.ConvertFileAsync(srcPath, pngOut, new ImageConversionOptions { Format = ImageFileFormat.Png, PngCompression = 1 });
        swPng.Stop();
        Require(png.Succeeded && png.Image!.Width == expectedW && png.Image.Height == expectedH, $"{label} -> PNG failed: {png.Error}");
        var pngInfo = await Processor.InspectFileAsync(pngOut);
        Require(pngInfo.Succeeded && pngInfo.Image!.Width == expectedW && pngInfo.Image.Height == expectedH && pngInfo.Image.HasAlpha == expectAlphaPng,
            $"{label} PNG verify failed: alpha={pngInfo.Image?.HasAlpha}, expected={expectAlphaPng}");

        byte[] afterHash = SHA256.HashData(await File.ReadAllBytesAsync(srcPath));
        Require(origHash.AsSpan().SequenceEqual(afterHash), $"{label}: original file modified!");
        Require(EngineRuntime.Budget.ActiveCount == 0 && !Directory.EnumerateFiles(EngineRuntime.Root, "work-*").Any() &&
            !Directory.EnumerateFiles(EngineRuntime.CacheDirectory).Any(), $"{label}: temporary or cache files leaked!");

        long workingSetMiB = Process.GetCurrentProcess().PeakWorkingSet64 / (1024 * 1024);
        Console.WriteLine($"  {label}: JPEG={swJpg.ElapsedMilliseconds} ms ({Validation.FormatBytes(jpg.Image.BytesWritten)}), PNG={swPng.ElapsedMilliseconds} ms ({Validation.FormatBytes(png.Image.BytesWritten)}), peakWS={workingSetMiB} MiB");
    }

    private static void CreateNoisyRgbPng(string path, int width, int height)
    {
        byte[] raw = new byte[checked(width * height * 3)];
        new Random(42).NextBytes(raw);
        var settings = new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.RGB);
        using var img = new MagickImage();
        img.ReadPixels(raw, settings);
        img.ColorSpace = ColorSpace.sRGB;
        img.Settings.SetDefine(MagickFormat.Png, "compression-level", "1");
        img.Write(path, MagickFormat.Png);
    }

    private static void CreateSmoothRgbPng(string path, int width, int height)
    {
        using var img = new MagickImage(new MagickColor(40, 120, 210), (uint)width, (uint)height);
        img.ColorSpace = ColorSpace.sRGB;
        img.Settings.SetDefine(MagickFormat.Png, "compression-level", "1");
        img.Write(path, MagickFormat.Png);
    }

    private static void CreateSmoothAlphaPng(string path, int width, int height)
    {
        using var img = new MagickImage(new MagickColor(40, 120, 210, 180), (uint)width, (uint)height);
        img.ColorSpace = ColorSpace.sRGB;
        img.ColorType = ColorType.TrueColorAlpha;
        img.Settings.SetDefine(MagickFormat.Png, "color-type", "6");
        img.Settings.SetDefine(MagickFormat.Png, "compression-level", "1");
        img.Write(path, MagickFormat.Png);
    }
}
