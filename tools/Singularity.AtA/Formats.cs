using SharpCompress.Archives;
using SharpCompress.Compressors.LZMA;

internal static partial class Probe
{
    record Item(string Name, byte[]? Data);
    static readonly Item[] Sample = [new("empty/", null), new("zero", []),
        new("nested/žluť.txt", "Příliš žluťoučký"u8.ToArray()), new("text", new byte[65536])];
    static void Pack(string format, int level, Item[] items, Stream dest)
    {
        if (format == "zip")
        {
            using var z = new ZipArchive(dest, ZipArchiveMode.Create, true);
            foreach (var i in items)
            {
                var e = z.CreateEntry(i.Name, level switch { 0 => CompressionLevel.NoCompression,
                    1 => CompressionLevel.Fastest, 2 => CompressionLevel.Optimal, _ => CompressionLevel.SmallestSize });
                if (i.Data != null) { using var s = e.Open(); s.Write(i.Data); }
            }
        }
        else if (format == "7z")
        {
            using var w = new SevenZipWriter(dest, new SevenZipWriterOptions
            {
                LzmaProperties = new LzmaEncoderProperties(false, 1 << (17 + level), 16 << level)
            });
            foreach (var i in items)
                if (i.Data == null) w.WriteDirectory(i.Name, null);
                else { using var s = new MemoryStream(i.Data); w.Write(i.Name, s, null); }
        }
        else if (format == "gz")
        {
            using var g = new GZipStream(dest, CompressionLevel.Optimal, true);
            g.Write(items.Single().Data!);
        }
        else
        {
            using Stream? wrapper = format switch
            {
                "tgz" => new GZipStream(dest, CompressionLevel.Optimal, true),
                "tbz" => new BZip2CompressionProvider().CreateCompressStream(dest, 5),
                "tzst" => new ZStandardCompressionProvider().CreateCompressStream(dest, new[] { 0, 1, 3, 7 }[level]),
                "tar" => null,
                _ => throw new NotSupportedException()
            };
            using var writer = new TarWriter(wrapper ?? dest, leaveOpen: true);
            foreach (var i in items)
            {
                var entry = new PaxTarEntry(i.Data == null ? TarEntryType.Directory : TarEntryType.RegularFile, i.Name, new Dictionary<string,string> { ["path"] = i.Name });
                using var s = i.Data == null ? null : new MemoryStream(i.Data);
                if (s != null) entry.DataStream = s;
                writer.WriteEntry(entry);
            }
        }
    }

    static string Detect(ReadOnlySpan<byte> b)
    {
        if (b.StartsWith("PK\x03\x04"u8)) return "zip";
        if (b.StartsWith("7z"u8)) return "7z";
        if (b.StartsWith("Rar!"u8)) return b[6] == 1 ? "rar5" : "rar4";
        if (b.StartsWith("BZh"u8)) return "tbz";
        if (b.StartsWith(new byte[]{253,55,122,88,90,0})) return "txz";
        if (b.StartsWith(new byte[]{40,181,47,253})) return "tzst";
        if (b.StartsWith(new byte[]{31,139}))
        {
            using var g = new GZipStream(new MemoryStream(b.ToArray()), CompressionMode.Decompress);
            Span<byte> h = stackalloc byte[512];
            return g.ReadAtLeast(h, 512, false) == 512 && h[257..].StartsWith("ustar"u8) ? "tgz" : "gz";
        }
        if (b.Length >= 512 && b[257..].StartsWith("ustar"u8)) return "tar";
        throw new NotSupportedException();
    }

    static void Read(string format, Stream src, Action<string, Stream?> visit)
    {
        if (format == "zip")
        {
            using var zip = new ZipArchive(src);
            foreach (var e in zip.Entries)
            {
                using var s = e.Name.Length == 0 ? null : e.Open();
                visit(e.FullName, s);
            }
        }
        else if (format is "7z" or "rar4" or "rar5")
        {
            using var a = ArchiveFactory.OpenArchive(src);
            if (format != "7z" && !a.IsSolid)
            {
                foreach (var e in a.Entries)
                {
                    Check(!e.IsEncrypted && !e.IsSplitAfter && e.LinkTarget == null, "encrypted/split/link");
                    Console.WriteLine($"{e.Key} attr={e.Attrib:X} link={e.LinkTarget}");
                    using var data = e.IsDirectory ? null : e.OpenEntryStream();
                    visit(e.Key!, data);
                }
                return;
            }
            using var r = a.ExtractAllEntries();
            while (r.MoveToNextEntry())
            {
                var e = r.Entry;
                Check(!e.IsEncrypted && !e.IsSplitAfter && e.LinkTarget == null, "encrypted/split/link");
                using var s = e.IsDirectory ? null : r.OpenEntryStream();
                visit(e.Key!.Replace('\\','/').TrimEnd('/') + (e.IsDirectory ? "/" : ""), s);
            }
        }
        else
        {
            using Stream s = format switch
            {
                "gz" or "tgz" => new GZipStream(src, CompressionMode.Decompress),
                "tbz" => new BZip2CompressionProvider().CreateDecompressStream(src),
                "txz" => new XzCompressionProvider().CreateDecompressStream(src),
                "tzst" => new ZStandardCompressionProvider().CreateDecompressStream(src),
                "tar" => src,
                _ => throw new NotSupportedException()
            };
            if (format == "gz") { visit("text", s); return; }
            using var tar = new TarReader(s, leaveOpen: true);
            while (tar.GetNextEntry() is { } e)
            {
                Check(e.EntryType is TarEntryType.Directory or TarEntryType.RegularFile or TarEntryType.V7RegularFile, "type");
                visit(e.Name, e.EntryType == TarEntryType.Directory ? null : e.DataStream ?? Stream.Null);
            }
            s.CopyTo(Stream.Null);
        }
    }

    static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b));
    static void Verify(string fmt, Stream input, Item[] expected)
    {
        var remaining = expected.ToDictionary(i => i.Name);
        Read(fmt, input, (name, s) =>
        {
            if (name == "nested/" && s == null) return;
            Check(remaining.Remove(name, out var item), name);
            Check((s == null) == (item!.Data == null), name);
            if (s != null) Check(SHA256.HashData(s).SequenceEqual(SHA256.HashData(item.Data!)), name);
        });
        Check(remaining.Count == 0, string.Join(",", remaining.Keys));
    }
}
