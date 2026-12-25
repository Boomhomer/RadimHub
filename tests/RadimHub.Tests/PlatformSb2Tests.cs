using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using ImageMagick;
using RadimHub.Archivist;
using RadimHub.ImageProcessing;

internal static class PlatformSb2Tests
{
    internal static void RegisterSb2(Action<string, Action> run)
    {
        string fixtureDir = Path.Combine(Path.GetTempPath(), $"RadimHub-SB2-{Guid.NewGuid():N}");
        Directory.CreateDirectory(fixtureDir);
        try
        {
            // Generate pure-managed synthetic PNG fixtures (no Magick.NET used in parent before child tests).
            WriteSolidPng(Path.Combine(fixtureDir, "small_64x64.png"), 64, 64, 40, 120, 210);
            WriteSolidPng(Path.Combine(fixtureDir, "tile_256x256.png"), 256, 256, 90, 170, 110);
            WriteSolidPng(Path.Combine(fixtureDir, "prism_max_32768x4.png"), 32_768, 4, 200, 100, 50);
            WriteSolidPng(Path.Combine(fixtureDir, "prism_over_32769x4.png"), 32_769, 4, 200, 100, 50);
            WriteSolidPng(Path.Combine(fixtureDir, "wide_34000x10.png"), 34_000, 10, 30, 180, 90);
            WriteSolidPng(Path.Combine(fixtureDir, "heritage_max_40000x4.png"), 40_000, 4, 150, 80, 200);
            WriteSolidPng(Path.Combine(fixtureDir, "heritage_over_40001x4.png"), 40_001, 4, 150, 80, 200);
            WriteSolidPng(Path.Combine(fixtureDir, "synapse_over_20000x4.png"), 20_000, 4, 120, 120, 120);
            File.WriteAllBytes(Path.Combine(fixtureDir, "corrupt.png"), [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, 0, 0, 0, 10]);
            File.WriteAllText(Path.Combine(fixtureDir, "fake_text.png"), "not an image at all");

            run("SB2-F02.1: Heritage first (separate process, 34 000x10 decode + Bmp3 print + Prism 32 768 limit)", () =>
                RunChild("heritage-first", fixtureDir));
            run("SB2-F02.2: Prism first (separate process, Prism 32 768 limit + Heritage 34 000x10 decode)", () =>
                RunChild("prism-first", fixtureDir));
            run("SB2-F02.3: Synapse first (separate process, stricter limit + Heritage 34 000x10 decode)", () =>
                RunChild("synapse-first", fixtureDir));
            run("SB2-F02.4: Heritage MapTileService first (separate process, policy active + corrupt tile rejected)", () =>
                RunChild("maptile-first", fixtureDir));
            run("SB2-F02.5: Boundary dimensions (40 000 vs 40 001, 32 768 vs 32 769), corrupt inputs & policymap", () =>
                RunChild("boundaries", fixtureDir));
            run("SB2-F02.6: Concurrent Heritage + Prism operations and SHA-256 integrity of Heritage originals", () =>
                RunChild("concurrency", fixtureDir));
        }
        finally
        {
            try { Directory.Delete(fixtureDir, recursive: true); } catch { }
        }
    }

    internal static int RunChildMode(string mode, string fixtureDir)
    {
        try
        {
            switch (mode)
            {
                case "heritage-first":
                    TestHeritageFirst(fixtureDir);
                    break;
                case "prism-first":
                    TestPrismFirst(fixtureDir);
                    break;
                case "synapse-first":
                    TestSynapseFirst(fixtureDir);
                    break;
                case "maptile-first":
                    TestMapTileFirst(fixtureDir);
                    break;
                case "boundaries":
                    TestBoundariesAndPolicy(fixtureDir);
                    break;
                case "concurrency":
                    TestConcurrencyAndSha256(fixtureDir);
                    break;
                default:
                    Console.Error.WriteLine($"Unknown SB2 child mode: {mode}");
                    return 2;
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }

    private static void RunChild(string mode, string fixtureDir)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("ProcessPath unavailable");
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("--plat-sb2-child");
        psi.ArgumentList.Add(mode);
        psi.ArgumentList.Add(fixtureDir);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start SB2 child");
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        if (!proc.WaitForExit(60_000))
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException($"SB2 child '{mode}' timed out.");
        }
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"SB2 child '{mode}' failed (exit {proc.ExitCode}).\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}");
    }

    private static void AssertNativePolicyActive()
    {
        Check(ImageRuntime.IsInitialized, "ImageRuntime.IsInitialized must be true after first consumer");
        Check(ResourceLimits.Width == (ulong)ImageRuntime.NativeMaxDimension,
            $"Expected ResourceLimits.Width={ImageRuntime.NativeMaxDimension}, got {ResourceLimits.Width}");
        Check(ResourceLimits.Height == (ulong)ImageRuntime.NativeMaxDimension,
            $"Expected ResourceLimits.Height={ImageRuntime.NativeMaxDimension}, got {ResourceLimits.Height}");
        Check(ResourceLimits.Thread == 1, $"Expected ResourceLimits.Thread=1, got {ResourceLimits.Thread}");
        Check(ResourceLimits.Memory >= 256UL * 1024 * 1024 && ResourceLimits.Memory <= 4UL * 1024 * 1024 * 1024,
            $"Unexpected ResourceLimits.Memory={ResourceLimits.Memory}");
        Check(ResourceLimits.Disk >= 256UL * 1024 * 1024 && ResourceLimits.Disk <= 8UL * 1024 * 1024 * 1024,
            $"Unexpected ResourceLimits.Disk={ResourceLimits.Disk}");
    }

    private static void TestHeritageFirst(string dir)
    {
        Check(!ImageRuntime.IsInitialized, "Fresh child must start uninitialized");
        using var heritage = new ArchivistImageService();

        var wide = heritage.DecodeFileAsync(dir, "wide_34000x10.png", maxEdge: 1200, preferPng: false).GetAwaiter().GetResult();
        Check(wide.Succeeded, $"Heritage-first 34000x10 decode failed: {wide.Status} {wide.ErrorMessage}");
        Check(wide.SourceWidth == 34_000 && wide.SourceHeight == 10, $"Unexpected source dims {wide.SourceWidth}x{wide.SourceHeight}");
        Check(wide.Bytes is { Length: > 100 } && wide.DisplayWidth <= 1200 && wide.DisplayHeight >= 1, "Invalid decoded display output");
        AssertNativePolicyActive();

        // Verify DecodeForPrintAsync (Bmp3) works under active policymap
        var print = heritage.DecodeForPrintAsync(dir, "small_64x64.png", null, maxEdge: 512).GetAwaiter().GetResult();
        Check(print.Succeeded && print.Bytes is { Length: > 64 } && print.Bytes[0] == (byte)'B' && print.Bytes[1] == (byte)'M',
            $"Heritage DecodeForPrintAsync (Bmp3) failed under policymap: {print.Status} {print.ErrorMessage}");

        // Now run Prism in the same process: 32 768 accepted, 34 000 rejected by Prism's 32 768 limit
        var prism = new ImageProcessor();
        var ok32k = prism.InspectFileAsync(Path.Combine(dir, "prism_max_32768x4.png")).GetAwaiter().GetResult();
        Check(ok32k.Succeeded && ok32k.Image!.Width == 32_768, $"Prism should accept 32768x4, got {ok32k.Error}");

        var reject34k = prism.InspectFileAsync(Path.Combine(dir, "wide_34000x10.png")).GetAwaiter().GetResult();
        Check(!reject34k.Succeeded && reject34k.Error?.Code == ImageErrorCode.ResourceLimit,
            $"Prism must reject 34000x10 with ResourceLimit, got {reject34k.Error}");
    }

    private static void TestPrismFirst(string dir)
    {
        Check(!ImageRuntime.IsInitialized, "Fresh child must start uninitialized");
        var prism = new ImageProcessor();

        var small = prism.InspectFileAsync(Path.Combine(dir, "small_64x64.png")).GetAwaiter().GetResult();
        Check(small.Succeeded && small.Image!.Width == 64 && small.Image.Height == 64, $"Prism small inspect failed: {small.Error}");
        AssertNativePolicyActive();

        // Prism still rejects 34 000x10
        var reject34k = prism.InspectFileAsync(Path.Combine(dir, "wide_34000x10.png")).GetAwaiter().GetResult();
        Check(!reject34k.Succeeded && reject34k.Error?.Code == ImageErrorCode.ResourceLimit,
            $"Prism must reject 34000x10 with ResourceLimit, got {reject34k.Error}");

        // Heritage opened AFTER Prism must STILL decode 34 000x10 cleanly!
        using var heritage = new ArchivistImageService();
        var wide = heritage.DecodeFileAsync(dir, "wide_34000x10.png", maxEdge: 1200, preferPng: false).GetAwaiter().GetResult();
        Check(wide.Succeeded, $"Heritage-after-Prism 34000x10 decode failed: {wide.Status} {wide.ErrorMessage}");
        Check(wide.SourceWidth == 34_000 && wide.SourceHeight == 10, $"Unexpected dims {wide.SourceWidth}x{wide.SourceHeight}");

        var print = heritage.DecodeForPrintAsync(dir, "small_64x64.png", null, maxEdge: 512).GetAwaiter().GetResult();
        Check(print.Succeeded, $"Heritage print after Prism failed: {print.Status} {print.ErrorMessage}");
    }

    private static void TestSynapseFirst(string dir)
    {
        Check(!ImageRuntime.IsInitialized, "Fresh child must start uninitialized");
        // Synapse/ImageDownloading uses stricter ImageProcessingLimits (e.g. MaxDimension = 16 384, MaxInputBytes = 8 MiB)
        var synapseLimits = new ImageProcessingLimits
        {
            MaxDimension = 16_384,
            MaxInputBytes = 8L * 1024 * 1024,
            MaxOutputBytes = 16L * 1024 * 1024,
            MaxPixels = 50_000_000,
        };
        var synapseProcessor = new ImageProcessor(synapseLimits);

        var ok = synapseProcessor.InspectFileAsync(Path.Combine(dir, "small_64x64.png")).GetAwaiter().GetResult();
        Check(ok.Succeeded, $"Synapse inspect small failed: {ok.Error}");
        AssertNativePolicyActive();

        // Synapse rejects 20 000x4 under its stricter limit
        var overSynapse = synapseProcessor.InspectFileAsync(Path.Combine(dir, "synapse_over_20000x4.png")).GetAwaiter().GetResult();
        Check(!overSynapse.Succeeded && overSynapse.Error?.Code == ImageErrorCode.ResourceLimit,
            $"Synapse must reject 20000x4 under 16384 limit, got {overSynapse.Error}");

        // Heritage after Synapse still decodes 34 000x10 cleanly
        using var heritage = new ArchivistImageService();
        var wide = heritage.DecodeFileAsync(dir, "wide_34000x10.png", maxEdge: 1200).GetAwaiter().GetResult();
        Check(wide.Succeeded && wide.SourceWidth == 34_000, $"Heritage-after-Synapse failed: {wide.Status} {wide.ErrorMessage}");
    }

    private static void TestMapTileFirst(string dir)
    {
        Check(!ImageRuntime.IsInitialized, "Fresh child must start uninitialized");
        byte[] validTile = File.ReadAllBytes(Path.Combine(dir, "tile_256x256.png"));
        byte[] corruptTile = File.ReadAllBytes(Path.Combine(dir, "corrupt.png"));
        string cacheDir = Path.Combine(dir, "tile-cache");
        Directory.CreateDirectory(cacheDir);

        using var handler = new StubTileHandler(validTile, corruptTile);
        using var tiles = new OsmMapTileService(cacheDir, handler: handler);

        byte[]? fetched = tiles.GetTileAsync(10, 500, 350).GetAwaiter().GetResult();
        Check(fetched is { Length: > 0 } && fetched.SequenceEqual(validTile), "Valid OSM tile must decode and return bytes");
        AssertNativePolicyActive();

        byte[]? bad = tiles.GetTileAsync(10, 501, 350).GetAwaiter().GetResult();
        Check(bad is null, "Corrupt OSM tile must be rejected");
    }

    private static void TestBoundariesAndPolicy(string dir)
    {
        using var heritage = new ArchivistImageService();
        var prism = new ImageProcessor();

        // Heritage 40 000 ok, 40 001 rejected as TooLarge
        var h40k = heritage.DecodeFileAsync(dir, "heritage_max_40000x4.png", maxEdge: 800).GetAwaiter().GetResult();
        Check(h40k.Succeeded && h40k.SourceWidth == 40_000, $"Heritage 40000x4 failed: {h40k.Status} {h40k.ErrorMessage}");
        AssertNativePolicyActive();

        var h40k1 = heritage.DecodeFileAsync(dir, "heritage_over_40001x4.png", maxEdge: 800).GetAwaiter().GetResult();
        Check(!h40k1.Succeeded && h40k1.Status == ImageLoadStatus.TooLarge,
            $"Heritage 40001x4 must be rejected as TooLarge, got {h40k1.Status} ({h40k1.ErrorMessage})");

        // Prism 32 768 ok, 32 769 rejected as ResourceLimit
        var p32k = prism.InspectFileAsync(Path.Combine(dir, "prism_max_32768x4.png")).GetAwaiter().GetResult();
        Check(p32k.Succeeded && p32k.Image!.Width == 32_768, $"Prism 32768x4 failed: {p32k.Error}");

        var p32k1 = prism.InspectFileAsync(Path.Combine(dir, "prism_over_32769x4.png")).GetAwaiter().GetResult();
        Check(!p32k1.Succeeded && p32k1.Error?.Code == ImageErrorCode.ResourceLimit,
            $"Prism 32769x4 must be rejected as ResourceLimit, got {p32k1.Error}");

        // Corrupt & disallowed inputs rejected cleanly
        var hCorrupt = heritage.DecodeFileAsync(dir, "corrupt.png", maxEdge: 400).GetAwaiter().GetResult();
        Check(!hCorrupt.Succeeded && hCorrupt.Status == ImageLoadStatus.UnsupportedOrCorrupt, $"Heritage corrupt status: {hCorrupt.Status}");
        var hFake = heritage.DecodeFileAsync(dir, "fake_text.png", maxEdge: 400).GetAwaiter().GetResult();
        Check(!hFake.Succeeded && hFake.Status == ImageLoadStatus.UnsupportedOrCorrupt, $"Heritage fake status: {hFake.Status}");
        var pCorrupt = prism.InspectFileAsync(Path.Combine(dir, "corrupt.png")).GetAwaiter().GetResult();
        Check(!pCorrupt.Succeeded, "Prism must reject corrupt PNG");
        var pFake = prism.InspectFileAsync(Path.Combine(dir, "fake_text.png")).GetAwaiter().GetResult();
        Check(!pFake.Succeeded, "Prism must reject fake text file");

        // Verify policymap actually blocks disallowed coders (e.g., SVG / TXT / path:@)
        bool policyBlocked = false;
        try
        {
            using var disallowed = new MagickImage();
            disallowed.Read(System.Text.Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'/>"),
                new MagickReadSettings { Format = MagickFormat.Svg });
        }
        catch (MagickPolicyErrorException) { policyBlocked = true; }
        catch (MagickMissingDelegateErrorException) { policyBlocked = true; }
        catch (MagickException) { policyBlocked = true; }
        Check(policyBlocked, "Active policymap must block disallowed SVG coder");
    }

    private static void TestConcurrencyAndSha256(string dir)
    {
        string[] originals = ["small_64x64.png", "wide_34000x10.png", "heritage_max_40000x4.png"];
        var beforeHash = originals.ToDictionary(f => f, f => Sha256File(Path.Combine(dir, f)));

        using var heritage = new ArchivistImageService();
        var prism = new ImageProcessor();
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);

        var t1 = heritage.DecodeFileAsync(dir, "wide_34000x10.png", maxEdge: 1000);
        var t2 = heritage.DecodeFileAsync(dir, "heritage_max_40000x4.png", maxEdge: 1000);
        var t3 = heritage.DecodeForPrintAsync(dir, "small_64x64.png", null, maxEdge: 256);
        var t4 = prism.ConvertFileAsync(Path.Combine(dir, "small_64x64.png"), Path.Combine(outDir, "p1.jpg"),
            new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = 88 });
        var t5 = prism.ConvertFileAsync(Path.Combine(dir, "small_64x64.png"), Path.Combine(outDir, "p2.webp"),
            new ImageConversionOptions { Format = ImageFileFormat.WebP, Quality = 85 });
        var t6 = prism.ConvertFileAsync(Path.Combine(dir, "prism_max_32768x4.png"), Path.Combine(outDir, "p3.png"),
            new ImageConversionOptions { Format = ImageFileFormat.Png });

        Task.WhenAll(t1, t2, t3, t4, t5, t6).GetAwaiter().GetResult();

        Check(t1.Result.Succeeded && t1.Result.SourceWidth == 34_000, $"Concurrent Heritage 34k failed: {t1.Result.Status}");
        Check(t2.Result.Succeeded && t2.Result.SourceWidth == 40_000, $"Concurrent Heritage 40k failed: {t2.Result.Status}");
        Check(t3.Result.Succeeded, $"Concurrent Heritage print failed: {t3.Result.Status}");
        Check(t4.Result.Succeeded && File.Exists(Path.Combine(outDir, "p1.jpg")), $"Concurrent Prism JPEG failed: {t4.Result.Error}");
        Check(t5.Result.Succeeded && File.Exists(Path.Combine(outDir, "p2.webp")), $"Concurrent Prism WebP failed: {t5.Result.Error}");
        Check(t6.Result.Succeeded && File.Exists(Path.Combine(outDir, "p3.png")), $"Concurrent Prism 32k PNG failed: {t6.Result.Error}");
        AssertNativePolicyActive();

        foreach (string f in originals)
        {
            string after = Sha256File(Path.Combine(dir, f));
            Check(string.Equals(beforeHash[f], after, StringComparison.Ordinal), $"Original file {f} SHA-256 changed!");
        }
    }

    private sealed class StubTileHandler(byte[] validTile, byte[] corruptTile) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            bool isCorrupt = request.RequestUri?.AbsolutePath.Contains("/501/", StringComparison.Ordinal) == true;
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(isCorrupt ? corruptTile : validTile)
            };
            resp.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            return Task.FromResult(resp);
        }
    }

    private static string Sha256File(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>Writes a valid 8-bit RGB PNG using pure .NET streams (zero Magick.NET usage).</summary>
    private static void WriteSolidPng(string path, int width, int height, byte r, byte g, byte b)
    {
        using var fs = File.Create(path);
        fs.Write([137, 80, 78, 71, 13, 10, 26, 10]);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr[0..4], width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..8], height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 2; // RGB
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = 0;
        WriteChunk(fs, "IHDR"u8, ihdr);

        byte[] row = new byte[1 + width * 3];
        row[0] = 0; // filter None
        for (int x = 0; x < width; x++)
        {
            int idx = 1 + x * 3;
            row[idx] = r;
            row[idx + 1] = g;
            row[idx + 2] = b;
        }
        using var idat = new MemoryStream();
        using (var zlib = new ZLibStream(idat, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
                zlib.Write(row, 0, row.Length);
        }
        WriteChunk(fs, "IDAT"u8, idat.ToArray());
        WriteChunk(fs, "IEND"u8, ReadOnlySpan<byte>.Empty);
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        stream.Write(len);
        stream.Write(type);
        if (!data.IsEmpty) stream.Write(data);

        uint crc = ComputeCrc32(type, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        stream.Write(crcBytes);
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFFu;
        crc = UpdateCrc32(crc, type);
        if (!data.IsEmpty) crc = UpdateCrc32(crc, data);
        return ~crc;
    }

    private static uint UpdateCrc32(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB8_8320u : crc >> 1;
        }
        return crc;
    }
}
