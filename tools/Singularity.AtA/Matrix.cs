internal static partial class Probe
{
    static void Case(string name, Action action)
    {
        try { action(); Console.WriteLine($"{name} PASS"); }
        catch (Exception ex) { Console.WriteLine($"{name} FAIL {ex.GetType().Name} {ex.Message[..Math.Min(180, ex.Message.Length)]}"); }
    }

    static byte[] Decode(string file)
    {
        using var output = new MemoryStream();
        foreach (var line in File.ReadLines(file).Skip(1))
        {
            if (line == "end") break;
            int n = (line[0] - 32) & 63;
            for (int i = 1; n > 0; i += 4)
            {
                int bits = 0;
                for (int j = 0; j < 4; j++) bits = (bits << 6) | ((line[i+j] - 32) & 63);
                for (int k = 16; k >= 0 && n > 0; k -= 8, n--) output.WriteByte((byte)(bits >> k));
            }
        }
        return output.ToArray();
    }

    static void Matrix()
    {
        string work = Directory.CreateTempSubdirectory("matrix-").FullName;
        Directory.SetCurrentDirectory(work);
        Directory.CreateDirectory("empty");
        Directory.CreateDirectory("nested");
        foreach (var item in Sample.Where(i => i.Data != null)) File.WriteAllBytes(item.Name, item.Data!);
        string[] names = ["empty", "zero", "nested", "text"];
        foreach (var fmt in new[] { "tar", "zip", "7z", "solid", "tgz", "tbz", "txz", "tzst", "gz" })
        {
            var items = fmt == "gz" ? [Sample.Last()] : Sample;
            Case("input " + fmt, () =>
            {
                var file = fmt + ".bin";
                _ = fmt switch
                {
                    "gz" => Reference(Seven, false, "a", "-tgzip", file, "text"),
                    "7z" or "solid" => Reference(Seven, false, ["a", "-t7z", fmt == "solid" ? "-ms=on" : "-ms=off", file, ..names]),
                    "txz" => Reference(Seven, false, "a", "-txz", file, "tar.bin"),
                    "zip" => Reference(Seven, false, ["a", "-tzip", "-mcu=on", file, ..names]),
                    _ => Reference(Tar, false, ["-c", "--format=pax", fmt switch { "tgz" => "-z", "tbz" => "-j",
                        "tzst" => "--zstd", _ => "--no-xattrs" }, "-f", file, ..names])
                };
                var b = File.ReadAllBytes(file);
                var detected = Detect(b);
                Check(detected == (fmt == "solid" ? "7z" : fmt), detected);
                if (detected == "7z")
                {
                    var listing = Reference(Seven, false, "l", "-slt", file);
                    Check(listing.Contains(fmt == "solid" ? "Solid = +" : "Solid = -"), "solid");
                }
                Verify(detected, new MemoryStream(b), items);
            });
            if (fmt is "solid" or "txz") continue;
            foreach (int level in fmt is "zip" or "7z" or "tzst" ? new[] { 1, 2, 3 } : new[] { 2 })
            Case($"write {fmt} {level}", () =>
            {
                var file = $"made-{fmt}-{level}.bin";
                using (var f = File.Create(file)) Pack(fmt, level, items, f);
                var b = File.ReadAllBytes(file);
                Check(Detect(b) == fmt);
                Verify(fmt, new MemoryStream(b), items);
                if (fmt == "gz") Check(Reference(Seven, true, "x", "-so", "-tgzip", file) == Hash(items[0].Data!));
                else
                {
                    var list = Reference(Tar, false, "-tf", file);
                    Check(list.Contains("empty") && list.Contains("zero"), list);
                    foreach (var i in items.Where(i => i.Data != null))
                        Check(Reference(Tar, true, "-xOf", file, i.Name) == Hash(i.Data!), i.Name);
                    if (fmt == "7z") Reference(Seven, false, "t", "-t7z", file);
                }
            });
        }
        foreach (var path in Directory.GetFiles(Root, "test_read_format_rar*.rar.uu"))
        Case(Path.GetFileName(path), () =>
        {
            var b = Decode(path);
            var file = Path.GetFileNameWithoutExtension(path);
            File.WriteAllBytes(file, b);
            using var all = new MemoryStream();
            int count = 0;
            bool reject = file.Contains("encrypted") || file.Contains("part01");
            try { Read(Detect(b), new MemoryStream(b), (name, s) =>
            {
                count++;
                if (s == null) return;
                byte[] buffer = new byte[4096];
                int n;
                while ((n = s.Read(buffer)) > 0) { Check(all.Length + n <= 1048576); all.Write(buffer, 0, n); }
            }); }
            catch (InvalidDataException ex) when (reject && ex.Message == "encrypted/split/link") { return; }
            Check(!reject);
            Console.WriteLine($"{Detect(b)} {count} {all.Length} {Hash(all.ToArray())}");
            Check(count > 0 && Reference(Seven, true, "x", "-so", file) == Hash(all.ToArray()));
        });
    }
}
