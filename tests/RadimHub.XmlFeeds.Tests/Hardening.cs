using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using RadimHub.XmlFeeds;
using static Checks;

internal static class Hardening
{
    internal static async Task Run(string dir, WorkerClient worker)
    {
        await WorkerLifecycle();
        await RealWorker(dir,worker);
        var catalog = new FeedCatalog(Path.Combine(dir,"catalog"));
        await ImportAndValidators(catalog,worker);
        await Recovery(catalog,worker);
        await HttpChecks.Run(catalog,worker);
        Console.WriteLine("PASS HTTP/TLS regression including redirect credentials, partial transfer and timeouts");
    }

    private sealed class StalledInput : MemoryStream
    {
        internal bool Attempted;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellation = default)
        {
            Attempted = true;
            return new(new TaskCompletionSource<int>().Task);
        }
    }

    internal static async Task WorkerLifecycle()
    {
        var fixture = new WorkerClient(Environment.ProcessPath!);
        using var stalled = new StalledInput();
        await Fails<ArgumentException>(()=>fixture.AnalyzeAsync(stalled,new()));
        That(!stalled.Attempted && stalled.CanRead,"uncooperative stream rejected before read");
        foreach (bool cancel in new[]{true,false})
        {
            using var stop = new CancellationTokenSource();
            byte[] payload = new byte[cancel ? 2<<20 : 1];
            payload[0]=(byte)'L'; // The unresponsive fixture never drains the rest of the pipe.
            using var input = new MemoryStream(payload);
            var live = new WorkerProgress();
            var clock = Stopwatch.StartNew();
            var task = fixture.AnalyzeAsync(input,new(){WorkerTime=TimeSpan.FromSeconds(cancel ? 15 : 3)},
                cancellation:stop.Token,live:live);
            while (live.ProvisionalRoot==null && !task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
                await Task.Delay(10);
            That(live.ProvisionalRoot!=null,"live root from running child");
            using var child = Process.GetProcessById(int.Parse(live.ProvisionalRoot![1..]));
            if (cancel)
            {
                stop.Cancel();
                await Fails<OperationCanceledException>(()=>task.WaitAsync(TimeSpan.FromSeconds(10)));
            }
            else
            {
                var completed = await Task.WhenAny(task,Task.Delay(TimeSpan.FromSeconds(10)));
                That(completed==task,"watchdog finished cleanup");
                await Fails<TimeoutException>(()=>task);
            }
            That(child.HasExited && input.CanRead && (cancel || live.Bytes==1),"termination and stream ownership");
            Console.WriteLine($"PASS worker {(cancel?"cancel":"timeout")}, PID {child.Id} exited, joined in {clock.ElapsedMilliseconds} ms from start");
        }
        using var gate = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var valid = new MemoryStream([(byte)'P']);
        var operation = Task.Run(()=>fixture.AnalyzeAsync(valid,new(),p=>
        {
            int pid = int.Parse(p.ProvisionalRoot![1..]);
            try { using var child = Process.GetProcessById(pid); That(child.HasExited,"callback held live child"); }
            catch (ArgumentException) { /* Reaped PID. */ }
            entered.SetResult();
            That(gate.Wait(TimeSpan.FromSeconds(15)),"test callback gate");
        },cancellation.Token));
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            cancellation.Cancel();
            That(!operation.IsCompleted && valid.CanRead,"blocked callback is joined");
        }
        finally { gate.Set(); }
        await Fails<OperationCanceledException>(()=>operation);
        foreach (char mode in "XMEHO")
        {
            using var input = new MemoryStream([(byte)mode]);
            try { await fixture.AnalyzeAsync(input,new()); }
            catch (Exception ex) when (ex is IOException or InvalidDataException) { continue; }
            throw new InvalidOperationException("Unexpected IPC success "+mode);
        }
        Console.WriteLine("PASS uncooperative input, blocked callback ownership, malformed/truncated IPC and digest");
    }

    private static async Task ImportAndValidators(FeedCatalog catalog,WorkerClient worker)
    {
        int full = 0, conditional = 0;
        await using var server = new LocalServer(request=>
        {
            if (request.Headers.GetValueOrDefault("If-None-Match")=="\"one\"")
            {
                Interlocked.Increment(ref conditional);
                return new(304,"");
            }
            Interlocked.Increment(ref full);
            return new(200,"<b1/>","ETag: \"one\"\r\n");
        });
        var source = new Source(Guid.NewGuid(),SourceKind.Http,server.Origin+"/a",PublicHttp:true,TrustNetwork:true);
        var feed = new Feed(Guid.NewGuid(),"Imported",[source],[]);
        void Import(Feed definition) => catalog.Import(FeedCatalog.Pack(new Configuration(1,[],[definition])));
        bool Pending() => catalog.Load(feed.Id).Definition.Sources.Single(s=>s.Id==source.Id).ApprovalRequired;
        var acquirer = new FeedAcquirer(catalog,worker);
        Import(feed);
        var old = catalog.Load(feed.Id);
        Import(feed);
        That(Pending(),"forged approval ignored");
        catalog.SaveFeed(feed with {Name="Pending edit"});
        That(Pending(),"metadata editor cannot implicitly confirm pending grant");
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.ApproveSource(feed.Id,source.Id,old.Revision)));
        await Fails<AcquisitionException>(()=>acquirer.AcquireAsync(feed.Id));
        That(full+conditional==0 && catalog.Load(feed.Id).LastResult=="ApprovalRequired","offline import and blocked acquisition");
        catalog.ApproveSource(feed.Id,source.Id,catalog.Load(feed.Id).Revision);
        var result = await acquirer.AcquireAsync(feed.Id);
        var beforeEdit = catalog.Load(feed.Id);
        catalog.Import(catalog.Export());
        That(!Pending(),"identical local grant retained");
        var group = new FeedGroup(Guid.NewGuid(),"group");
        catalog.SaveGroup(group);
        catalog.SaveFeed(feed with { Name="Renamed" });
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.Success(beforeEdit,result,null)));
        var second = await acquirer.AcquireAsync(feed.Id);
        That(second.NotModified && second.Hash==result.Hash && full==1 && conditional==1,"rename must use HTTP 304");
        var missing = new Source(Guid.NewGuid(),SourceKind.File,Path.Combine(catalog.Root,"missing.xml"));
        catalog.SaveFeed(feed with { Sources=[missing,source],Groups=[group.Id],Description="updated",UpdateIntervalMinutes=30 });
        That((await acquirer.AcquireAsync(feed.Id)).NotModified && full==1 && conditional==2,"priority and metadata");
        Import(feed with { Sources=[source with {Location=server.Origin+"/changed"}] });
        That(Pending() && catalog.Validation(source.Id)==null,"changed URL revokes grant and validator");
        await Fails<AcquisitionException>(()=>acquirer.AcquireAsync(feed.Id));
        That(full==1 && conditional==2,"changed source stayed offline");
        Console.WriteLine($"PASS rename and metadata including priority, HTTP 200={full} HTTP 304={conditional}");
        var unc = new Source(Guid.NewGuid(),SourceKind.File,@"\\offline.invalid\share\SHORT~1.XML",TrustNetwork:true);
        var uncFeed = new Feed(Guid.NewGuid(),"UNC",[unc],[]);
        Import(uncFeed);
        That(catalog.Load(uncFeed.Id).Definition.Sources[0].ApprovalRequired,"UNC pending");
        await Fails<AcquisitionException>(()=>acquirer.AcquireAsync(uncFeed.Id));
        var pinned = source with {Location="https://intranet.invalid/feed",TrustedAddresses=["10.0.0.2"],
            RedirectOrigins=["https://redirect.invalid"]};
        var ip = IPAddress.Parse("10.0.0.2");
        That(HttpSource.AllowsAddress(pinned,new(pinned.Location),ip) &&
            !HttpSource.AllowsAddress(pinned,new(pinned.Location),IPAddress.Parse("10.0.0.3")) &&
            !HttpSource.AllowsAddress(pinned,new("https://redirect.invalid/feed"),ip) &&
            !HttpSource.AllowsAddress(pinned,new("https://other.invalid/feed"),ip),"DNS and redirect scopes");
        foreach (var permission in new[]{new Source(Guid.NewGuid(),SourceKind.Http,"http://public.invalid",PublicHttp:true),
            new Source(Guid.NewGuid(),SourceKind.Http,"https://public.invalid",RedirectOrigins:["https://remote.invalid"]),
            pinned with { Id=Guid.NewGuid(),PublicHttp=false,RedirectOrigins=null }})
        {
            var definition = new Feed(Guid.NewGuid(),"approval",[permission],[]);
            Import(definition);
            That(catalog.Load(definition.Id).Definition.Sources[0].ApprovalRequired,"independent network permission");
        }
        var secure = source with { Location="https://example.invalid/feed",PublicHttp=false };
        foreach (var changed in new[]{ secure with { Location=secure.Location+"2" },secure with { Auth=Authentication.Basic },
            secure with { SecretId=Guid.NewGuid() },secure with { Archive=ArchiveKind.Zip },secure with {Entry="item.xml"},
            secure with { PublicHttp=true },secure with {TrustNetwork=false},secure with {TrustedAddresses=["10.0.0.2"]},
            secure with {RedirectOrigins=["https://other.invalid"]},secure with {Id=Guid.NewGuid()} })
        {
            catalog.SaveFeed(feed with {Sources=[secure]});
            catalog.Use(s=>{s.Exec("INSERT OR REPLACE INTO Validators VALUES($p0,$p1,'endpoint','tag',NULL)",
                secure.Id.ToString(),result.Hash); return true;});
            catalog.SaveFeed(feed with {Sources=[changed]});
            That(catalog.Validation(secure.Id)==null && catalog.Validation(changed.Id)==null,"invalidate changed source");
        }
        catalog.SaveFeed(feed);
        var revision = catalog.Load(feed.Id).Revision;
        catalog.Use(s=>{s.Exec(MappingChecks.DropMappingTables+"DROP TABLE WorkFiles; PRAGMA user_version=1");return true;});
        var migrated = new FeedCatalog(catalog.Root);
        That(migrated.Load(feed.Id).Definition.Sources[0].ApprovalRequired &&
            migrated.Load(feed.Id).Revision!=revision && migrated.Load(feed.Id).LastSuccess?.Hash==result.Hash,
            "v1 grants lack provenance; preserve success");
        Console.WriteLine("PASS import, explicit revision-bound approval, UNC, origin/DNS policy, validator invalidation and v1 migration");
    }

    private static async Task RealWorker(string dir,WorkerClient worker)
    {
        string path = Path.Combine(dir,"ipc.xml");
        // Slightly above the 8 MiB progress interval, with bounded XML tokens.
        using (var output = File.Create(path))
        {
            output.Write("<root>"u8);
            byte[] row = System.Text.Encoding.ASCII.GetBytes("<r>"+new string('a',8192)+"</r>");
            for (int i=0;i<1024;i++) output.Write(row);
            output.Write("</root>"u8);
        }
        var live = new WorkerProgress();
        using var input = File.OpenRead(path);
        string hash = Convert.ToHexString(await SHA256.HashDataAsync(input));
        input.Position=0;
        long start = Stopwatch.GetTimestamp();
        var result = await worker.AnalyzeAsync(input,new(),live:live);
        var elapsed = Stopwatch.GetElapsedTime(start);
        That(live.ProvisionalRoot=="root" && result.Hash==hash && result.Bytes==input.Length &&
            live.Bytes==input.Length && live.RootTimestamp>=start,"real worker progress and digest");
        Console.WriteLine($"PASS real IPC {result.Bytes} bytes, root {Stopwatch.GetElapsedTime(start,live.RootTimestamp).TotalMilliseconds:F0} ms, joined {elapsed.TotalMilliseconds:F0} ms");
        var catalog = new FeedCatalog(Path.Combine(dir,"crash-catalog"));
        var feed = new Feed(Guid.NewGuid(),"crash",[new(Guid.NewGuid(),SourceKind.File,path)],[]);
        catalog.SaveFeed(feed);
        var startInfo = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute=false,CreateNoWindow=true };
        foreach (string arg in new[]{"crash",Environment.GetCommandLineArgs()[2],catalog.Root,feed.Id.ToString()})
            startInfo.ArgumentList.Add(arg);
        using var child = Process.Start(startInfo)!;
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
        That(child.ExitCode==93 && catalog.Load(feed.Id).LastResult=="Running","interrupted acquisition");
        await new FeedAcquirer(catalog,worker).RecoverAsync();
        That(catalog.Load(feed.Id).LastResult=="Interrupted" &&
            !Directory.EnumerateFiles(Path.Combine(catalog.Root,"staging"),"*.rhstage").Any(),"registered stage recovery");
        Console.WriteLine("PASS abrupt acquisition process exit 93 and recovery under a new lease");
    }

    private static async Task Recovery(FeedCatalog catalog,WorkerClient worker)
    {
        var acquire = new FeedAcquirer(catalog,worker);
        string staging = Path.Combine(catalog.Root,"staging"), snapshots = Path.Combine(catalog.Root,"snapshots");
        var journal = new WorkJournal(catalog,staging,snapshots);
        (string Stage,string Target,string Hash) Publish(byte[] bytes)
        {
            string stage = Guid.NewGuid().ToString("N")+".rhstage";
            string path = Path.Combine(staging,stage), hash = Convert.ToHexString(SHA256.HashData(bytes));
            using (var stream = journal.Create(path)) stream.Write(bytes);
            journal.Publishing(path,hash);
            string target = Path.Combine(snapshots,hash+".xml");
            File.Move(path,target);
            return (stage,target,hash);
        }
        var damaged = Publish("original"u8.ToArray());
        File.WriteAllText(damaged.Target,"corrupt");
        var intact = Publish("unused"u8.ToArray());
        var replaced = Publish("replaced"u8.ToArray());
        File.Move(replaced.Target,replaced.Target+".elsewhere");
        File.WriteAllText(replaced.Target,"foreign");
        string unknown = Path.Combine(staging,Guid.NewGuid().ToString("N")+".rhstage");
        File.WriteAllText(unknown,"foreign");
        string reused = Path.Combine(staging,Guid.NewGuid().ToString("N")+".rhstage");
        using (var stream = journal.Create(reused)) stream.WriteByte(1);
        File.Move(reused,reused+".old");
        File.WriteAllText(reused,"different identity");
        File.WriteAllText(Path.Combine(staging,replaced.Hash+".pending"),"legacy");
        await acquire.RecoverAsync();
        string saved = Path.Combine(staging,"quarantine",damaged.Stage+".corrupt");
        That(File.ReadAllText(saved)=="corrupt" && !File.Exists(intact.Target),"owned corrupt quarantined, intact discarded");
        catalog.Use(s=>{s.Exec("UPDATE WorkFiles SET issue=NULL WHERE stage=$p0",damaged.Stage);return true;});
        var restarted = new FeedAcquirer(new FeedCatalog(catalog.Root),worker);
        await restarted.RecoverAsync();
        var findings = await restarted.RecoveryFindingsAsync();
        That(findings.Any(f=>f.Code=="Quarantined" && f.SnapshotHash==damaged.Hash) &&
            findings.Any(f=>f.Code=="UnclaimedTarget" && f.SnapshotHash==replaced.Hash) &&
            findings.Any(f=>f.Code=="UnclaimedStage" && f.File==Path.GetFileName(unknown)) &&
            findings.Any(f=>f.Code=="StageIdentityChanged" && f.File==Path.GetFileName(reused)) &&
            File.ReadAllText(reused)=="different identity" &&
            findings.Any(f=>f.Code=="LegacyUnclaimedCorrupt") && File.ReadAllText(replaced.Target)=="foreign" &&
            File.ReadAllText(unknown)=="foreign" && File.ReadAllText(saved)=="corrupt","restart and unknown ownership");
        var shared = Publish("<shared/>"u8.ToArray());
        var local = new Source(Guid.NewGuid(),SourceKind.File,Path.Combine(catalog.Root,"input.xml"));
        var feeds = new[]{Guid.NewGuid(),Guid.NewGuid()};
        foreach (var id in feeds)
        {
            var src = local with {Id=Guid.NewGuid()};
            catalog.SaveFeed(new(id,"shared",[src],[]));
            catalog.Success(catalog.Load(id),new(src.Id,shared.Hash,9,1,1,DateTimeOffset.UtcNow,null,null,false),null);
        }
        File.WriteAllText(shared.Target,"damaged shared file");
        await restarted.RecoverAsync();
        That((await restarted.RecoveryFindingsAsync()).Any(f=>f.Code=="KnownCorrupt" && f.SnapshotHash==shared.Hash) &&
            File.ReadAllText(shared.Target)=="damaged shared file" && feeds.All(id=>catalog.Load(id).LastSuccess?.Hash==shared.Hash),
            "shared references protected");
        File.Delete(shared.Target);
        await restarted.RecoverAsync();
        That((await restarted.RecoveryFindingsAsync()).Any(f=>f.Code=="KnownMissing" && f.SnapshotHash==shared.Hash),"missing catalogued publication");
        File.WriteAllText(shared.Target,"old corrupt bytes");
        File.WriteAllBytes(local.Location,"<shared/>"u8.ToArray());
        var repaired = await restarted.AcquireAsync(feeds[0]);
        That(repaired.Hash==shared.Hash && feeds.All(id=>catalog.Load(id).LastSuccess?.Hash==shared.Hash) &&
            File.ReadAllText(shared.Target)=="<shared/>" &&
            Directory.EnumerateFiles(Path.Combine(staging,"quarantine"),"*.replaced")
                .Any(path=>File.ReadAllText(path)=="old corrupt bytes"),"preserve previous bytes during repair");
        Console.WriteLine("PASS journal recovery, quarantine restart window, owned orphan, unknown replacement and stage, legacy marker, shared corrupt/missing snapshot");
    }
}
