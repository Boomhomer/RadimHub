global using System.Diagnostics;
global using System.Formats.Tar;
global using System.IO.Compression;
global using System.Security.Cryptography;
global using System.Text;
global using SharpCompress.Providers.Default;
global using SharpCompress.Writers.SevenZip;

internal static partial class Probe
{
    static readonly string Root = Environment.CurrentDirectory;
    static readonly string Tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
    static readonly string Seven = Path.Combine(Root, "full", "7z.exe");
    static void Check(bool ok, string detail = "mismatch")
    {
        if (!ok) throw new InvalidDataException(detail);
    }

    static void Main(string[] args)
    {
        Check(Root.EndsWith(@"\artifacts\archive-tool\at-a", StringComparison.OrdinalIgnoreCase));
        Check(Environment.Is64BitProcess && Environment.Version == new Version(10, 0, 16));
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine($"{Environment.Version} {typeof(SevenZipWriter).Assembly.FullName}");
        switch (args.Single())
        {
            case "zip64": Large(); break;
            case "matrix": Matrix(); break;
            case "bench": Benchmark(); break;
            case "security": Security(); break;
            case "portable":
                Environment.SetEnvironmentVariable("PATH", "");
                foreach (string fmt in new[] { "tar", "zip", "7z", "tgz", "tbz", "tzst" })
                {
                    using var m = new MemoryStream();
                    Pack(fmt, 2, Sample, m);
                    Verify(fmt, new MemoryStream(m.ToArray()), Sample);
                    Console.WriteLine(fmt + " offline PASS");
                }
                break;
            default: throw new ArgumentException();
        }
    }

    // Only fixed invocations with generated inputs. Drain both pipes concurrently.
    static string Reference(string exe, bool hash, params string[] args)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var p = Process.Start(info)!;
        static async Task<string> Log(StreamReader r)
        {
            var b = new char[2048];
            int n = await r.ReadBlockAsync(b);
            var discard = new char[4096];
            while (await r.ReadAsync(discard) > 0) { }
            return new string(b, 0, n);
        }
        var error = Log(p.StandardError);
        var output = hash ? Task.Run(() => Convert.ToHexString(SHA256.HashData(p.StandardOutput.BaseStream))) : Log(p.StandardOutput);
        try
        {
            if (!p.WaitForExit(240000)) throw new TimeoutException();
            Task.WaitAll(error, output);
            Check(p.ExitCode == 0, $"{p.ExitCode} {error.Result} {output.Result}");
            return output.Result;
        }
        finally
        {
            if (!p.HasExited) { p.Kill(true); p.WaitForExit(); }
        }
    }

    static void Large()
    {
        const long GiB = 1L << 30;
        var drive = new DriveInfo(Path.GetPathRoot(Root)!);
        Console.WriteLine($"{drive.DriveFormat} free={drive.AvailableFreeSpace}");
        Check(drive.DriveType == DriveType.Fixed && drive.AvailableFreeSpace > 10 * GiB);
        string file = Path.Combine(Root, $"store-{Guid.NewGuid():N}.zip");
        using var fs = new FileStream(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 65536);
        try
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] b = new byte[1 << 20];
            new Random(48).NextBytes(b);
            long offset;
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create, true))
            {
                using (var s = z.CreateEntry("large", CompressionLevel.NoCompression).Open())
                for (int i = 0; i < 4097; i++)
                {
                    if (i % 64 == 0) Check(drive.AvailableFreeSpace > 5 * GiB + (4098L - i) * b.Length);
                    BitConverter.TryWriteBytes(b.AsSpan(), i);
                    s.Write(b);
                    sha.AppendData(b);
                }
                offset = fs.Position;
                using var tail = z.CreateEntry("tail", CompressionLevel.NoCompression).Open();
                tail.Write("end"u8);
            }
            fs.Flush(true);
            var expected = Convert.ToHexString(sha.GetHashAndReset());
            Console.WriteLine($"bytes={fs.Length} second={offset} SHA256={expected}");
            Check(offset > 4 * GiB);
            fs.Position = offset;
            fs.ReadExactly(b.AsSpan(0, 4));
            Check(BitConverter.ToUInt32(b) == 0x04034b50);
            fs.Position = 0;
            using var read = new ZipArchive(fs, ZipArchiveMode.Read, true);
            Check(read.Entries.Count == 2 && read.Entries[0].Length == 4097L * b.Length);
            Check(read.Entries[0].CompressedLength == read.Entries[0].Length);
            using (var s = read.Entries[0].Open()) Check(Convert.ToHexString(SHA256.HashData(s)) == expected);
            using (var s = read.Entries[1].Open()) Check(SHA256.HashData(s).SequenceEqual(SHA256.HashData("end"u8)));
            Console.WriteLine("managed PASS");
            Check(Reference(Tar, true, "-xOf", file, "large") == expected);
            Check(Reference(Tar, true, "-xOf", file, "tail") == Convert.ToHexString(SHA256.HashData("end"u8)));
            Console.WriteLine("reference PASS");
        }
        finally
        {
            fs.Dispose();
            Check(Path.GetDirectoryName(file) == Root && !File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint));
            File.Delete(file);
            Console.WriteLine($"removed={!File.Exists(file)}");
        }
    }
}
