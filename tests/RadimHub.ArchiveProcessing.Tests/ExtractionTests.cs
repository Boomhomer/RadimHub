using System.Runtime.InteropServices;
using System.Text.Json;

internal static partial class Suite
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern bool CreateHardLinkW(string link,string existing,nint security);

    static int Crash()
    {
        using var s = ZipSession.Open("crash.bin");
        var plan = Extraction.Plan(s,"never");
        plan.RunWithReceipts(r => Console.WriteLine(JsonSerializer.Serialize(r)), u =>
        {
            if (u.Bytes > 0) { Console.Out.Flush(); Process.GetCurrentProcess().Kill(); }
        });
        return 0;
    }

    static void CrashRecovery()
    {
        File.WriteAllBytes("crash.bin",Fixture("dir/data",new byte[200000]));
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
            WorkingDirectory = Environment.CurrentDirectory
        };
        if (Path.GetFileNameWithoutExtension(info.FileName) == "dotnet")
            info.ArgumentList.Add(typeof(Suite).Assembly.Location);
        info.ArgumentList.Add("crash");
        using var child = Process.Start(info)!;
        var log = child.StandardOutput.ReadToEndAsync();
        if (!child.WaitForExit(30000)) { child.Kill(true); child.WaitForExit(); throw new TimeoutException(); }
        Check(child.ExitCode != 0 && !Directory.Exists("never"));
        var receipts = log.Result.Split('\n',StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize<StageReceipt>(line)!).ToArray();
        Check(receipts.Length == 3 && Directory.Exists(receipts[0].Root));
        string other = ".singularity-" + Guid.NewGuid().ToString("N") + ".stage";
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other,"other"),"foreign");
        Reject(() => Extraction.CleanupAbandoned([receipts[0] with { Index = 0 }]),Problem.Conflict);
        Extraction.CleanupAbandoned(receipts);
        Check(!Directory.Exists(receipts[0].Root) && File.ReadAllText(Path.Combine(other,"other")) == "foreign");
    }

    static void ExtractionTests()
    {
        string sentinel = Path.Combine(root,"outside","sentinel");
        byte[] before = Hash(sentinel);
        Test("Full", () =>
        {
            using var s = ZipSession.Open(Save(Fixture("sub/ž.txt",method:8)));
            var p = Extraction.Plan(s);
            Success(p.Run());
            Check(File.ReadAllText(Path.Combine(p.Target,"sub/ž.txt")) == "123456789");
            using var empty = ZipSession.Open(Save([0x50,0x4b,5,6,..new byte[18]]));
            Success(Extraction.Plan(empty).Run());
        });
        Test("Selection", () =>
        {
            Directory.CreateDirectory("pick/dir/empty");
            File.WriteAllText("pick/dir/ž","selected");
            File.WriteAllText("pick/other","unselected");
            var creation = Creation.Plan(["pick"],"pick.zip",level:CompressionLevel.NoCompression).Single();
            Success(creation.Run());
            long offset;
            using (var z = ZipSession.Open("pick.zip"))
            {
                offset = z.Entries.Single(e => e.Name == "pick/other").DataOffset;
                Success(Extraction.Plan(z,"complete").Run());
                Check(Directory.Exists("complete/pick/dir/empty") && File.Exists("complete/pick/other"));
                Check(File.GetLastWriteTimeUtc("complete/pick/dir") ==
                    z.Entries.Single(e => e.Name == "pick/dir").ModifiedUtc);
            }
            byte[] b = File.ReadAllBytes("pick.zip");
            b[offset] ^= 1;
            string file = Save(b);
            byte[] original = Hash(file);
            using var s = ZipSession.Open(file);
            Reject(() => s.Verify());
            Reject(() => Extraction.Plan(s,"choice",[1,1]),Problem.Conflict);
            Reject(() => Extraction.Plan(s,"choice",[-1]),Problem.Conflict);
            Reject(() => Extraction.Plan(s,"choice",[]),Problem.Conflict);
            var p = Extraction.Plan(s,"choice",[s.Entries.Single(e => e.Name == "pick/dir").Id]);
            Check(p.Selection.Length == 3);
            Success(p.Run());
            Check(Directory.Exists("choice/pick/dir/empty") && !File.Exists("choice/pick/other") &&
                Hash("choice/pick/dir/ž").SequenceEqual(Hash("pick/dir/ž")) && Hash(file).SequenceEqual(original));
        });
        Test("LegacyExtraction", () =>
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            byte[] raw = Encoding.GetEncoding(852).GetBytes("čaj");
            string file = Save(Fixture(raw:raw,flags:0));
            Reject(() => ZipSession.Open(file),Problem.EncodingRequired);
            using var s = ZipSession.Open(file,codePage:852);
            Success(Extraction.Plan(s,"legacy").Run());
            Check(File.Exists("legacy/čaj"));
        });
        Test("WindowsNames", () =>
        {
            foreach (var name in new[]{ "../x", @"..\x", "/x", @"\\host\share", @"\\?\C:\x", "C:/x", "a:b",
                "a//b", @"a\b", "a/../b", "x\0x", "NUL.jpg", "com1.txt", "LPT¹", "a.", "a ", "aux .log" })
                Reject(() => ZipSession.Open(Save(Fixture(name))),Problem.Conflict);
        });
        Test("Aliases", () =>
        {
            foreach (var (a,b) in new[]{ ("x","X"), ("é","e\u0301"), ("x","x"), ("x","x/y"), ("x/y","x"),
                ("a/x","A/y") })
            {
                var policy = new Names();
                policy.Add(a,false);
                Reject(() => policy.Add(b,false),Problem.Conflict);
            }
        });
        Test("Times", () =>
        {
            DateTime dos = new DateTime(2024,1,1,0,0,0,DateTimeKind.Local).ToUniversalTime();
            DateTime ext = DateTime.UnixEpoch.AddSeconds(1700100100);
            DateTime ntfs = ext.AddTicks(654321);
            byte[] unix = Field(0x5455,[1,..BitConverter.GetBytes(1700100100)]);
            byte[] nt = Field(10,[0,0,0,0,1,0,24,0,..BitConverter.GetBytes(ntfs.ToFileTimeUtc()),..new byte[16]]);
            foreach (var (extra,expected) in new[]{(Array.Empty<byte>(),dos),(unix,ext),(unix.Concat(nt).ToArray(),ntfs)})
            {
                using var s = ZipSession.Open(Save(Fixture(extra:extra)));
                var p = Extraction.Plan(s);
                Success(p.Run());
                Check(File.GetLastWriteTimeUtc(Path.Combine(p.Target,"a")) == expected);
            }
        });
        Test("ExtractLimits", () =>
        {
            Reject(() => ZipSession.Open(Save(Fixture(method:8,data:new byte[10000])),new(Total:20)),Problem.Limit);
            foreach (var (bytes,expected) in new[]{
                (Fixture(method:8,data:new byte[10000],length:20),Problem.Limit),
                (Fixture(method:8,length:11),Problem.Corrupt), (Fixture(crc:42),Problem.Corrupt) })
            {
                using var s = ZipSession.Open(Save(bytes),new(Total:20));
                var p = Extraction.Plan(s);
                var r = p.Run();
                Check(r.Reason == expected && !Directory.Exists(p.Target),r.ToString());
            }
        });
        Test("SpaceIoCancel", () =>
        {
            using var s = ZipSession.Open(Save(Fixture(data:new byte[200000])));
            var p = Extraction.Plan(s);
            Check(p.Execute(null,default,null,p.RequiredBytes-1).Reason == Problem.Io);
            string? stage = null;
            var io = p.RunWithReceipts(r => stage = r.Root,_ => throw new IOException("injected"));
            Check(io.Reason == Problem.Io && stage != null && !Directory.Exists(stage));
            foreach (var phase in new[]{Phase.Extract,Phase.Publish})
            {
                using var cancel = new CancellationTokenSource();
                var result = p.RunWithReceipts(r => stage = r.Root,u => { if (u.Phase == phase) cancel.Cancel(); },cancel.Token);
                Check(result.Status == Outcome.Cancelled && !Directory.Exists(stage) && !Directory.Exists(p.Target));
            }
        });
        Test("Batch", () =>
        {
            Directory.CreateDirectory("batch");
            using var a = ZipSession.Open(Save(Fixture()));
            using var b = ZipSession.Open(Save(Fixture()));
            var plans = Extraction.PlanMany([a,b],"batch");
            Check(plans[0].Target != plans[1].Target);
            using var c = new CancellationTokenSource();
            var results = Batch.Run(plans,(i,u) => { if (i == 1) c.Cancel(); },c.Token);
            Check(results.Status == Outcome.Partial && results.Jobs[0].Status == Outcome.Completed &&
                results.Jobs[1].Status == Outcome.Cancelled && !Directory.Exists(plans[1].Target));
            var jobs = new[] {Extraction.Plan(a,"same"),Extraction.Plan(b,"same")};
            var collision = Batch.Run(jobs);
            Check(collision.Jobs[0].Status == Outcome.Completed && collision.Jobs[1].Reason == Problem.Conflict);
            Check(Extraction.Plan(a,"same",conflict:Conflict.Skip).Run().Status == Outcome.Skipped);
            var numbered = Extraction.Plan(a,"same",conflict:Conflict.Number);
            Check(numbered.Target.EndsWith("same (2)",StringComparison.Ordinal));
            Success(numbered.Run());
            Reject(() => Extraction.Plan(a,a.Path),Problem.Conflict);
        });
        Test("TargetSwap", () =>
        {
            using var s = ZipSession.Open(Save(Fixture()));
            Directory.CreateDirectory("dest");
            var p = Extraction.Plan(s,"dest/new");
            Directory.Move("dest","dest.old");
            Directory.CreateDirectory("dest");
            Check(p.Run().Reason == Problem.Conflict && !Directory.Exists("dest/new"));
        });
        Test("PublishRace", () =>
        {
            using var s = ZipSession.Open(Save(Fixture()));
            Directory.CreateDirectory("locked");
            var p = Extraction.Plan(s,"locked/new");
            var r = p.Run(u =>
            {
                if (u.Phase != Phase.Publish) return;
                try { Directory.Move("locked","swapped"); throw new Exception("Parent was not pinned"); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Directory.CreateDirectory(p.Target);
                File.WriteAllText(Path.Combine(p.Target,"marker"),"untouched");
            });
            Check(r.Reason == Problem.Conflict && File.ReadAllText("locked/new/marker") == "untouched" &&
                !File.Exists("locked/new/a"),r.ToString());
        });
        Test("Reparse", () =>
        {
            using var s = ZipSession.Open(Save(Fixture("sentinel")));
            Reject(() => Extraction.Plan(s,Path.Combine(root,"links","junction","victim")),Problem.Conflict);
            Reject(() => Extraction.Plan(s,Path.Combine(root,"hard")),Problem.Conflict);
            Check(!Directory.Exists(Path.Combine(root,"outside","victim")));
        });
        Test("HardlinkStage", () =>
        {
            using var s = ZipSession.Open(Save(Fixture("sentinel")));
            var p = Extraction.Plan(s);
            string? link = null;
            var r = p.RunWithReceipts(receipt =>
            {
                if (receipt.Relative != "") return;
                link = Path.Combine(receipt.Root,"sentinel");
                if (!CreateHardLinkW(link,sentinel,0))
                {
                    int error = Marshal.GetLastWin32Error();
                    Check(error == 32,$"Hardlink injection error {error}");
                    link = null;
                }
            });
            if (link == null) { Success(r); Check(Hash(sentinel).SequenceEqual(before)); return; }
            Check(r.Status == Outcome.Failed && r.Detail!.Contains("Cleanup") && !Directory.Exists(p.Target)
                && File.Exists(link) && Hash(sentinel).SequenceEqual(before),r.ToString());
        });
        Test("Sealed", () =>
        {
            using var s = ZipSession.Open(Save(Fixture("sub/a")));
            var p = Extraction.Plan(s);
            var receipts = new List<StageReceipt>();
            bool blocked = false;
            var result = p.RunWithReceipts(receipts.Add,u =>
            {
                if (u.Phase != Phase.Publish) return;
                try { File.WriteAllText(Path.Combine(receipts[0].Root,"sub","intruder"),"foreign"); }
                catch (UnauthorizedAccessException) { blocked = true; }
            });
            Success(result);
            Check(blocked);
            File.WriteAllText(Path.Combine(p.Target,"sub","after"),"user");
            File.AppendAllText(Path.Combine(p.Target,"sub","a"),"!");
        });
        Test("ForeignStage", () =>
        {
            using var s = ZipSession.Open(Save(Fixture()));
            var p = Extraction.Plan(s);
            var receipts = new List<StageReceipt>();
            string? added = null;
            var result = p.RunWithReceipts(receipts.Add,u =>
            {
                if (u.Phase != Phase.Extract || added != null) return;
                added = Path.Combine(receipts[0].Root,"unowned");
                File.WriteAllText(added,"other");
            });
            Check(added != null && File.Exists(added) && File.ReadAllText(added) == "other" &&
                result.Status == Outcome.Failed && result.Detail!.Contains("Cleanup") && !Directory.Exists(p.Target),
                result.ToString());
            // Only the test owns this injection.
            File.Delete(added!);
            Extraction.CleanupAbandoned([receipts[0]]);
        });
        Test("CrashRecovery",CrashRecovery);
        Test("Sentinel", () => Check(Hash(sentinel).SequenceEqual(before) && Hash(Path.Combine(root,"hard")).SequenceEqual(before)));
    }
}
