using System.Text.RegularExpressions;

internal static partial class Probe
{
    static byte[] Make(string fmt, params Item[] items)
    {
        using var s = new MemoryStream();
        Pack(fmt, 0, items, s);
        return s.ToArray();
    }

    // Observability probe only. No path from an entry is ever opened.
    static void Preflight(byte[] bytes, int entries = 16, int metadata = 256)
    {
        using var z = new ZipArchive(new MemoryStream(bytes));
        var seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        Check(z.Entries.Count <= entries, "count");
        foreach (var e in z.Entries)
        {
            metadata -= Encoding.UTF8.GetByteCount(e.FullName);
            Check(metadata >= 0, "metadata");
            Check(!e.IsEncrypted && (e.ExternalAttributes & 0x400) == 0 &&
                ((e.ExternalAttributes >> 16) & 0xf000) is 0 or 0x4000 or 0x8000, "type");
            bool dir = e.FullName.EndsWith('/');
            string path = (dir ? e.FullName[..^1] : e.FullName).Normalize();
            foreach (var part in path.Split('/'))
            {
                Check(part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' ') &&
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                    !Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "name");
            }
            Check(!seen.Any(p => (!p.Value && path.StartsWith(p.Key + "/", StringComparison.OrdinalIgnoreCase))
                || (!dir && p.Key.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase))) &&
                seen.TryAdd(path, dir), "collision");
        }
    }

    static void Reject(string name, Action operation)
    {
        try { operation(); }
        catch (IndexOutOfRangeException) { Console.WriteLine($"{name} FAIL unstructured IndexOutOfRangeException"); return; }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or IOException
            or SharpCompress.Common.SharpCompressException or FormatException or ArgumentException)
        {
            Console.WriteLine($"{name} rejected {e.GetType().Name} {e.Message[..Math.Min(70, e.Message.Length)]}");
            return;
        }
        Console.WriteLine($"{name} ACCEPTED");
    }

    static void Drain(byte[] bytes, int budget = 16 << 20, bool cancel = false)
    {
        int total = 0;
        using var cts = new CancellationTokenSource();
        var timer = new Stopwatch();
        var fmt = Detect(bytes);
        string temp = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".stage");
        bool owned = false;
        try
        {
            try
            {
                using var sink = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                owned = true;
                Read(fmt, new MemoryStream(bytes), (_, s) =>
                {
                    if (s == null) return;
                    Span<byte> block = stackalloc byte[4096];
                    while (true)
                    {
                        cts.Token.ThrowIfCancellationRequested();
                        int n = s.Read(block[..Math.Min(block.Length, budget - total + 1)]);
                        if (n == 0) break;
                        Check(n <= budget - total, $"budget at {total}");
                        total += n;
                        sink.Write(block[..n]);
                        if (cancel && total >= 65536) { timer.Start(); cts.Cancel(); }
                    }
                });
            }
            finally { if (owned) File.Delete(temp); }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            Check(!File.Exists(temp));
            Console.WriteLine($"{fmt} cancelled after {total}, clean in {timer.Elapsed.TotalMilliseconds:F3} ms");
            return;
        }
        Check(!cancel, "cancel missed");
        Console.WriteLine($"{fmt} bytes={total}");
    }

    static void Security()
    {
        Directory.SetCurrentDirectory(Directory.CreateTempSubdirectory("security-").FullName);
        var data = new byte[2 << 20];
        new Random(48).NextBytes(data);
        var item = new Item("a", data);
        byte[] zip = Make("zip", item);
        Preflight(zip);
        foreach (string bad in new[] { "../x", "..\\x", "/x", @"\\host\share", "C:/x", "NUL.txt",
                     "a:b", "a?", "a.", "a ", "COM1", "x|y" })
            Reject(bad, () => Preflight(Make("zip", new Item(bad, []))));
        foreach (string second in new[] { "A", "a/b", "a/", "e\u0301" })
            Reject(second, () => Preflight(Make("zip", new(second.StartsWith('e') ? "é" : "a", []), new(second, []))));
        Reject("count", () => Preflight(Make("zip", Sample), entries: 2));
        Reject("metadata", () => Preflight(Make("zip", Sample), metadata: 8));
        Reject("actual", () => Drain(zip, 5000));
        Reject("unknown", () => Drain("unknown"u8.ToArray()));
        Reject("truncated zip", () => Drain(zip[..^10]));
        int cd = zip.Length - 22 - 47;
        Check(BitConverter.ToUInt32(zip, cd) == 0x02014b50);
        foreach (var (label, at) in new[]{("payload", 32), ("local name", 30), ("CD CRC", cd+16),
                     ("method", cd+10), ("length", cd+24), ("split", zip.Length-18)})
        {
            var b = zip.ToArray();
            b[at] ^= 1;
            Reject("zip " + label, () => Drain(b));
        }
        foreach (var attr in new[]{0x400, unchecked((int)0xa1ff0000)})
        {
            byte[] b = zip.ToArray();
            BitConverter.TryWriteBytes(b.AsSpan(cd+38), attr);
            Reject("reparse/link", () => Preflight(b));
        }
        foreach (var kind in new[] { TarEntryType.SymbolicLink, TarEntryType.HardLink, TarEntryType.Fifo })
        {
            using var m = new MemoryStream();
            using (var w = new TarWriter(m, leaveOpen:true))
            {
                var e = new UstarTarEntry(kind, "link");
                if (kind != TarEntryType.Fifo) e.LinkName = "a";
                w.WriteEntry(e);
            }
            Reject(kind.ToString(), () => Drain(m.ToArray()));
        }
        byte[] tar = Make("tar", item);
        int start = tar.AsSpan().IndexOf(data.AsSpan(0,32));
        tar[start] ^= 1;
        Reject("tar data", () => Drain(tar));
        tar[0] ^= 1;
        Reject("tar header", () => Drain(tar));
        byte[] gz = Make("gz", item);
        Reject("gzip truncated", () => Drain(gz[..^6]));
        Reject("gzip multi", () => Drain([..gz, ..gz]));
        gz[^8] ^= 1;
        Reject("gzip CRC", () => Drain(gz));
        foreach (string fmt in new[] { "tgz", "tbz", "tzst", "txz", "7z" })
        {
            Case("ran mutations " + fmt, () =>
            {
                byte[] sample;
                if (fmt == "txz")
                {
                    File.WriteAllBytes("test.tar", Make("tar", item));
                    Reference(Seven, false, "a", "-txz", "test.xz", "test.tar");
                    sample = File.ReadAllBytes("test.xz");
                }
                else
                {
                    using var m = new MemoryStream();
                    Pack(fmt, 2, [item], m);
                    sample = m.ToArray();
                }
                Drain(sample);
                Reject(fmt + " truncated", () => Drain(sample[..^6]));
                sample[sample.Length / 2] ^= 1;
                Reject(fmt + " payload", () => Drain(sample));
            });
        }
        foreach (var f in new[]{"rar","rar5_stored","rar5_multiple_files_solid"})
        {
            byte[] b = Decode(Path.Combine(Root, $"test_read_format_{f}.rar.uu"));
            Reject(f + " truncated", () => Drain(b[..^6]));
        }
        // Repeat 16 KiB patterns so that the first solid stream really is compressed.
        for (int i = 16384; i < data.Length; i++) data[i] = data[i % 16384];
        File.WriteAllBytes("a", data);
        File.WriteAllBytes("b", data);
        Reference(Seven, false, "a", "-tzip", "-psynthetic", "encrypted.zip", "a");
        Reject("encrypted zip", () => Preflight(File.ReadAllBytes("encrypted.zip")));
        Reference(Seven, false, "a", "-t7z", "-ms=on", "-md=1m", "solid.7z", "a", "b");
        Check(Reference(Seven, false, "l", "-slt", "solid.7z").Contains("Solid = +"));
        var solid = File.ReadAllBytes("solid.7z");
        Check(solid.Length < data.Length / 2);
        Console.WriteLine($"solid bytes {solid.Length}");
        Reject("intermediate", () => Drain(solid, 8192));
        long before = GC.GetAllocatedBytesForCurrentThread();
        Drain(solid);
        Console.WriteLine($"solid thread allocated {GC.GetAllocatedBytesForCurrentThread()-before}, dictionary requested 1MiB vs policy 64KiB");
        Drain(zip, cancel: true);
        Drain(solid, cancel: true);
        solid[solid.Length/2] ^= 1;
        Reject("solid data", () => Drain(solid));
    }
}
