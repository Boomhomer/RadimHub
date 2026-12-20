using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Globalization;

internal static partial class Probe
{
    // Windows PROCESS_MEMORY_COUNTERS_EX2, x64, PrivateWorkingSetSize at offset 80.
    [DllImport("psapi.dll", SetLastError = true)]
    static extern bool GetProcessMemoryInfo(IntPtr process, [In, Out] long[] counters, int size);

    static byte[] Pdf(byte[] jpeg)
    {
        using var s = new MemoryStream();
        void Line(string text) => s.Write(Encoding.ASCII.GetBytes(text + "\n"));
        List<long> offsets = [];
        void Obj(string text)
        {
            offsets.Add(s.Position);
            Line($"{offsets.Count} 0 obj\n{text}");
        }
        Line("%PDF-1.4");
        Obj("<< /Type /Catalog /Pages 2 0 R >>\nendobj");
        Obj("<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj");
        Obj("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 512 512] /Resources << /XObject << /I 4 0 R >> >> /Contents 5 0 R >>\nendobj");
        Obj($"<< /Type /XObject /Subtype /Image /Width 1024 /Height 1024 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream");
        s.Write(jpeg);
        Line("\nendstream\nendobj");
        const string draw = "q 512 0 0 512 0 0 cm /I Do Q";
        Obj($"<< /Length {draw.Length} >>\nstream\n{draw}\nendstream\nendobj");
        var xref = s.Position;
        Line("xref\n0 6\n0000000000 65535 f ");
        foreach (var offset in offsets) Line($"{offset:D10} 00000 n ");
        Line($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF");
        return s.ToArray();
    }

    static Item[] Dataset(string group)
    {
        var random = new Random(48);
        var items = new List<Item>();
        if (group == "media")
        {
            using var image = new Bitmap(1024, 1024, PixelFormat.Format24bppRgb);
            var pixels = new byte[1024 * 1024 * 3];
            for (int i = 0, total = 0; total < 200 << 20; i++)
            {
                random.NextBytes(pixels);
                var bits = image.LockBits(new Rectangle(0,0,1024,1024), ImageLockMode.WriteOnly, image.PixelFormat);
                Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
                image.UnlockBits(bits);
                using var buf = new MemoryStream();
                image.Save(buf, ImageFormat.Jpeg);
                var jpg = buf.ToArray();
                var item = i % 2 == 0 ? new Item($"{i}.jpg", jpg) : new Item($"{i}.pdf", Pdf(jpg));
                items.Add(item);
                total += item.Data!.Length;
            }
        }
        else if (group == "text")
        {
            for (int i = 0; i < 100; i++)
            {
                bool xml = i % 2 == 0;
                var b = new StringBuilder(xml ? "<orders>\n" : "id,product,units,price\n");
                while (b.Length < 2 << 20)
                {
                    var q = random.Next(100);
                    var id = random.Next(10000);
                    b.Append(xml ? $"<order id=\"{id}\" product=\"cable\" units=\"{q}\" price=\"19.90\"/>\n"
                        : $"{id},cable,{q},19.90\n");
                }
                if (xml) b.Append("</orders>");
                items.Add(new(i + (xml ? ".xml" : ".csv"), Encoding.ASCII.GetBytes(b.ToString())));
            }
        }
        else
        {
            for (int i = 0; i < 4096; i++)
            {
                byte[] data = new byte[(20 + 20 * (i % 4)) * 1024];
                var row = Encoding.ASCII.GetBytes($"2026-01-01,project-{i},task,{random.Next(5000)},complete\r\n");
                for (int j = 0; j < data.Length; j++) data[j] = row[j % row.Length];
                items.Add(new($"{i}.log", data));
            }
        }
        return items.ToArray();
    }

    static void Benchmark()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        using var process = Process.GetCurrentProcess();
        foreach (var group in new[]{"text", "small", "media"})
        {
            var items = Dataset(group);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var item in items) sha.AppendData(item.Data!);
            long bytes = items.Sum(i => i.Data!.LongLength);
            Console.WriteLine($"{group} {items.Length} {bytes} {Convert.ToHexString(sha.GetHashAndReset())}");
            foreach (string fmt in new[]{"zip","tzst","7z"})
            foreach (int level in new[]{1,2,3})
            Case($"{group} {fmt} {level}", () =>
            {
                using var dest = new MemoryStream((int)bytes + (16 << 20));
                for (int run = 0; run < 3; run++)
                {
                    long peak = 0;
                    int threads = 0;
                    using var done = new ManualResetEventSlim();
                    var sampler = Task.Run(() =>
                    {
                        long[] counters = new long[12];
                        do
                        {
                            counters[0] = 96;
                            Check(GetProcessMemoryInfo(process.Handle, counters, 96) && counters[10] > 0, "private WS");
                            peak = Math.Max(peak, counters[10]);
                            process.Refresh();
                            threads = Math.Max(threads, process.Threads.Count);
                        } while (!done.Wait(20));
                    });
                    dest.SetLength(0);
                    var t = Stopwatch.StartNew();
                    double c, d;
                    try
                    {
                        Pack(fmt, level, items, dest);
                        c = t.Elapsed.TotalSeconds;
                        using var input = new MemoryStream(dest.GetBuffer(), 0, (int)dest.Length, false);
                        t.Restart();
                        Verify(fmt, input, items);
                        d = t.Elapsed.TotalSeconds;
                    }
                    finally { done.Set(); sampler.GetAwaiter().GetResult(); }
                    Console.WriteLine($"|{group}|{fmt}{level}|{run}|{c:F3}|{d:F3}|{dest.Length}|{100.0*dest.Length/bytes:F3}|{bytes/1048576d/c:F2}|{bytes/1048576d/d:F2}|{peak/1048576d:F1}|{threads}|");
                }
            });
        }
    }
}
