global using RadimHub.ArchiveProcessing;
global using System.Security.Cryptography;
global using System.IO.Compression;
global using System.Diagnostics;
global using System.Text;

internal static partial class Suite
{
    static int failures;
    static string[] filter = [];
    static string root = "";
    static void Test(string name, Action body)
    {
        if (filter.Length > 0 && !filter.Contains(name)) return;
        try { body(); Console.WriteLine($"PASS {name}"); }
        catch (Exception ex) { failures++; Console.WriteLine($"FAIL {name} {ex}"); }
    }
    static void Check(bool ok, string detail = "Unexpected result")
    {
        if (!ok) throw new Exception(detail);
    }
    static void Reject(Action action, Problem reason = Problem.Corrupt)
    {
        try { action(); }
        catch (ArchiveError e) when (e.Reason == reason) { return; }
        throw new Exception("Expected " + reason);
    }
    static void Success(Result r) => Check(r.Status == Outcome.Completed, r.ToString());
    static byte[] Hash(string file) => SHA256.HashData(File.ReadAllBytes(file));
    static int Main(string[] args)
    {
        if (args is ["crash"]) return Crash();
        if (args is ["crash-before-rename", var f1]) return CrashRecoveryHook("beforeRename", f1);
        if (args is ["crash-after-rename", var f2]) return CrashRecoveryHook("afterRename", f2);
        if (args is ["crash-hook", var h1, var f3]) return CrashRecoveryHook(h1, f3);
        if (args is ["crash-recover", var h2, var f4]) return CrashDuringRecoveryHook(h2, f4);
        string baseRoot = Environment.GetEnvironmentVariable("RADIMHUB_TEST_WORKDIR")
            is { Length: > 0 } envDir
            ? Path.Combine(Path.GetFullPath(envDir), "archive-tool-at-b")
            : Path.GetFullPath("artifacts/archive-tool/at-b");
        root = baseRoot;
        Directory.CreateDirectory(root);
        EnsureSyntheticFixtures(root);
        filter = args;
        string run = Path.Combine(root,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(run);
        Directory.SetCurrentDirectory(run);
        try
        {
            ReaderTests();
            WriterTests();
            ExtractionTests();
            AtC00Tests();
        }
        finally
        {
            Directory.SetCurrentDirectory(root);
            try { Directory.Delete(run, true); } catch { }
        }
        return failures == 0 ? 0 : 1;
    }

    static void EnsureSyntheticFixtures(string fixtureRoot)
    {
        string outside = Path.Combine(fixtureRoot, "outside");
        Directory.CreateDirectory(outside);
        string sentinel = Path.Combine(outside, "sentinel");
        if (!File.Exists(sentinel)) File.WriteAllText(sentinel, "archive-tool-synthetic-sentinel-v1");

        string links = Path.Combine(fixtureRoot, "links");
        Directory.CreateDirectory(links);
        string regular = Path.Combine(links, "regular.txt");
        if (!File.Exists(regular)) File.WriteAllText(regular, "regular-entry");
        string junction = Path.Combine(links, "junction");
        if (!Directory.Exists(junction))
        {
            var mk = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{outside}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            })!;
            mk.WaitForExit(10000);
            Check(mk.ExitCode == 0 && Directory.Exists(junction), "Failed to create synthetic junction fixture");
        }

        string hard = Path.Combine(fixtureRoot, "hard");
        if (!File.Exists(hard))
            Check(CreateHardLinkW(hard, sentinel, 0), "Failed to create synthetic hardlink fixture");
    }

    static void ReaderTests()
    {
        Test("LargeOffsets",LargeOffsets);
        Test("CrcVector", () => Check(Checksum.Of("123456789"u8) == 0xcbf43926));
        Test("Empty", () => CheckZip([0x50,0x4b,5,6,..new byte[18]]));
        Test("Descriptors", () =>
        {
            foreach (bool wide in new[] { false,true })
            foreach (bool signature in new[] { false,true })
            foreach (ushort method in new ushort[] { 0,8 })
            {
                CheckZip(Fixture(method:method,flags:8,wide:wide,signature:signature));
                CheckZip(Fixture(method:method,wide:wide));
            }
            byte[] d = Fixture(flags:8);
            d[44] ^= 1;
            Reject(() => CheckZip(d));
            byte[] z = Fixture(wide:true);
            z[^34] ^= 1;
            Reject(() => CheckZip(z));
        });
        Test("Encoding", () =>
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            byte[] legacy = Encoding.GetEncoding(852).GetBytes("čaj");
            using var ascii = ZipSession.Open(Save(Fixture(flags:0)));
            Check(ascii.Entries[0].Name == "a");
            var b = Fixture(raw:legacy,flags:0);
            using var cp = ZipSession.Open(Save(b),codePage:852);
            using var other = ZipSession.Open(Save(b),codePage:437);
            Check(cp.Entries[0].Name == "čaj" && other.Entries[0].Name != "čaj");
            byte[] extra = Field(0x7075,[1,..BitConverter.GetBytes(Checksum.Of(legacy)),.."čaj"u8]);
            using var unicode = ZipSession.Open(Save(Fixture(raw:legacy,flags:0,extra:extra)));
            Check(unicode.Entries[0].Name == "čaj");
            extra[5] ^= 1;
            Reject(() => CheckZip(Fixture(raw:legacy,flags:0,extra:extra)),Problem.EncodingRequired);
            Reject(() => CheckZip(Fixture(raw:[0xff])));
        });
        Test("AmbiguousName", () => Reject(() => CheckZip(Fixture(raw:[0x80],flags:0)),Problem.EncodingRequired));
        Test("LocalIdentity", () =>
        {
            byte[] b = Fixture();
            b[30] = (byte)'b';
            bool wrote = false;
            Reject(() =>
            {
                using var session = ZipSession.Open(Save(b));
                session.ReadEntry(0,_ => wrote = true);
            });
            Check(!wrote);
        });
        Test("DataCrc", () => { var b = Fixture(); b[32] ^= 1; Reject(() => CheckZip(b)); });
        Test("EmptyCrc", () => Reject(() => CheckZip(Fixture(data:[],crc:42))));
        Test("ActualLength", () => Reject(() => CheckZip(Fixture(method:8,length:10))));
        Test("ActualBudget", () =>
        {
            using var session = ZipSession.Open(Save(Fixture(data:new byte[5000],method:8,length:20)),new(Entry:20,Total:20));
            int sent = 0;
            Reject(() => session.ReadEntry(0,m => sent += m.Length),Problem.Limit);
            Check(sent == 0);
        });
        Test("Metadata", () => Reject(() => CheckZip(Fixture(),new(Metadata:90)),Problem.Limit));
        Test("Budgets", () =>
        {
            foreach (var limits in new Limits[]{ new(PackedEntry:8),new(Entries:0),new(Input:30),new(Entry:8),new(Total:8) })
                Reject(() => CheckZip(Fixture(),limits),Problem.Limit);
        });
        Test("Structure", () =>
        {
            foreach (int i in new[]{ 0,6,8,14,18,22,26,28,40,56,60,64,82,87+8,87+12,87+16 })
            {
                byte[] b = Fixture(); b[i] ^= (byte)(i is 6 or 8 ? 8 : 1);
                try { CheckZip(b); throw new Exception($"Accepted {i}"); }
                catch (ArchiveError) { }
            }
            var two = Fixture();
            two[^2] = 22;
            Reject(() => CheckZip([..two,0x50,0x4b,5,6,..new byte[18]]));
            Reject(() => CheckZip(Fixture(prefix:2)));
            Reject(() => CheckZip(Fixture(gap:1)));
        });
        Test("Unsupported", () =>
        {
            Reject(() => CheckZip(Fixture(method:12)),Problem.Unsupported);
            Reject(() => CheckZip(Fixture(flags:1)),Problem.Encrypted);
            Reject(() => CheckZip(Fixture(method:99,extra:Field(0x9901,1,0,65,69,1,8,0))),Problem.Encrypted);
            var b = Fixture(); b[^18] = 1;
            Reject(() => CheckZip(b),Problem.Unsupported);
            foreach (uint attr in new uint[]{0xa1ff0000,0x400,0x10000000})
                Reject(() => CheckZip(Fixture(attrs:attr)),Problem.Unsupported);
            Reject(() => CheckZip(Fixture(extra:Field(0x756e,1))),Problem.Unsupported);
        });
        Test("DeflateEnd", () =>
        {
            byte[] data = "hello"u8.ToArray();
            byte[] raw = Raw(data);
            Reject(() => CheckZip(Fixture(data:data,method:8,compressed:raw[..^1])));
            Reject(() => CheckZip(Fixture(data:data,method:8,compressed:[7])));
            Reject(() => CheckZip(Fixture(data:data,method:8,compressed:[..raw,..new byte[65536]])));
            CheckZip(Fixture(data:data,method:8,compressed:[..raw,0]));
        });
        Test("ReadCancellation", () =>
        {
            using var s = ZipSession.Open(Save(Fixture(method:8,data:new byte[200000])));
            using var c = new CancellationTokenSource();
            try { s.ReadEntry(0,_ => c.Cancel(),c.Token); throw new Exception(); }
            catch (OperationCanceledException) { }
            try { File.Delete(s.Path); throw new Exception(); } catch (IOException) { }
        });
    }

    static void WriterTests()
    {
        Test("Levels", () =>
        {
            Directory.CreateDirectory("zdroj/empty");
            File.WriteAllText("zdroj/čaj.txt",new string('x',10000));
            File.WriteAllBytes("zdroj/zero",[]);
            foreach (var level in ZipSession.Levels)
            {
                var job = Creation.Plan(["zdroj"],level + ".zip",level:level).Single();
                Success(job.Run());
                using var s = ZipSession.Open(job.Target);
                Check(s.Entries.Length == 4 && s.Entries.Any(e => e.Name == "zdroj/empty" && e.Directory));
                var entry = s.Entries.Single(e => e.Name == "zdroj/čaj.txt");
                Check(entry.Method == (level == CompressionLevel.NoCompression ? 0 : 8));
                using var m = new MemoryStream();
                Check(s.ReadEntry(entry.Id,b => m.Write(b.Span)).Entries == 1 && s.Verify().Entries == 4);
                Check(SHA256.HashData(m.ToArray()).SequenceEqual(Hash("zdroj/čaj.txt")));
                var contents = File.ReadAllBytes(job.Target);
                Check((contents[7] & 8) != 0 && BitConverter.ToUInt16(contents,28) == 0);
                Reference("t",Path.GetFileName(job.Target));
            }
        });
        Test("Foreign", () =>
        {
            File.WriteAllText("číslo.txt",new string('z',4000));
            foreach (int method in new[]{0,8})
            {
                Reference("a","-tzip","-mcu=on",method == 0 ? "-mx=0" : "-mm=Deflate",$"foreign{method}.zip","číslo.txt");
                using var z = ZipSession.Open($"foreign{method}.zip");
                Check(z.Entries.Single().Method == method);
                using var m = new MemoryStream();
                z.ReadEntry(0,b => m.Write(b.Span));
                Check(SHA256.HashData(m.ToArray()).SequenceEqual(Hash("číslo.txt")));
            }
        });
        Test("Planning", () =>
        {
            Directory.CreateDirectory("input/sub");
            File.WriteAllText("input/f","a");
            File.WriteAllText("second","b");
            Reject(() => Creation.Plan(["input","input/f"],"many.zip"),Problem.Conflict);
            Reject(() => Creation.Plan(["input"],"input/sub/self.zip"),Problem.Conflict);
            Reject(() => Creation.Plan(["second","second"],"many.zip"),Problem.Conflict);
            var single = Creation.Plan(["input","second"],"many.zip",keepRoot:false).Single();
            Check(single.Names.Contains("f") && single.Names.Contains("sub"));
            Success(single.Run());
            Reject(() => Creation.Plan(["input"],"many.zip"),Problem.Conflict);
            Check(Creation.Plan(["second"],"many.zip",conflict:Conflict.Skip).Single().Run().Status == Outcome.Skipped);
            Success(Creation.Plan(["input"],"many.zip",conflict:Conflict.Number).Single().Run());
            var jobs = Creation.Plan(["input","second"],Environment.CurrentDirectory,separate:true);
            Check(jobs.Length == 2);
            foreach (var j in jobs) Success(j.Run());
        });
        Test("Changed", () =>
        {
            File.WriteAllText("change","a");
            var p = Creation.Plan(["change"],"changed.zip").Single();
            File.AppendAllText("change","b");
            Check(p.Run().Reason == Problem.Conflict && !File.Exists(p.Target));
        });
        Test("CancelIo", () =>
        {
            File.WriteAllText("source","abc");
            var p = Creation.Plan(["source"],"cancel.zip").Single();
            foreach (var phase in new[]{Phase.Create,Phase.Verify,Phase.Publish})
            {
                using var c = new CancellationTokenSource();
                Check(p.Run(u => { if (u.Phase == phase) c.Cancel(); },c.Token).Status == Outcome.Cancelled);
            }
            Check(p.Run(_ => throw new IOException("injected")).Reason == Problem.Io);
            Check(!File.Exists(p.Target) && !Directory.EnumerateFiles(".","*.tmp").Any());
            Check(p.Run(u => { if (u.Phase == Phase.Publish) File.WriteAllText(p.Target,"other"); }).Reason == Problem.Conflict);
            Check(File.ReadAllText(p.Target) == "other");
        });
        Test("Junction", () =>
        {
            string tree = Path.Combine(root,"links");
            Reject(() => Creation.Plan([tree],"links.zip"),Problem.Unsupported);
            Check(Creation.Plan([tree],"links.zip",skipLinks:true).Single().SkippedLinks.Length == 1);
            Success(Creation.Plan([Path.Combine(root,"hard")],"hard.zip").Single().Run());
        });
    }

    static void Reference(params string[] args)
    {
        var bin = Path.GetFullPath(Path.Combine(root,"../at-a/full"));
        string exe = Path.Combine(bin,"7z.exe");
        string dll = Path.Combine(bin,"7z.dll");
        if (File.Exists(exe) && File.Exists(dll))
        {
            Check(Convert.ToHexString(Hash(exe)) == "DC0493429FE28136FCB177A0E77C9875CBB3B0BFF5F2F8EEBA4DF302E98CEF76");
            Check(Convert.ToHexString(Hash(dll)) == "500DB9EB17F3C21B729BA41DD02ECFE1823DA05028C7E4BA129084CC74CC364E");
            var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) info.ArgumentList.Add(a);
            using var p = Process.Start(info)!;
            if (!p.WaitForExit(30000)) { p.Kill(true); p.WaitForExit(); throw new TimeoutException(); }
            Check(p.ExitCode == 0);
            return;
        }
        // Reproducible clean-checkout interoperability check using .NET System.IO.Compression.ZipArchive.
        if (args is ["t", var archivePath])
        {
            using var zip = ZipFile.OpenRead(archivePath);
            foreach (var entry in zip.Entries)
            {
                using var stream = entry.Open();
                stream.CopyTo(Stream.Null);
            }
            return;
        }
        if (args.Length >= 2 && args[0] == "a")
        {
            string zipPath = args[^2];
            string sourceFile = args[^1];
            var level = args.Contains("-mx=0") ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create, Encoding.UTF8);
            zip.CreateEntryFromFile(sourceFile, Path.GetFileName(sourceFile), level);
            return;
        }
        throw new NotSupportedException("Unsupported synthetic Reference args: " + string.Join(' ', args));
    }
}
