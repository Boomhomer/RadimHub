using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.XmlFeeds;

internal static class Checks
{
    internal static void That(bool ok,string message) { if (!ok) throw new InvalidOperationException(message); }
    internal static async Task Fails<T>(Func<Task> action) where T:Exception
    {
        try { await action(); } catch (T) { return; }
        throw new InvalidOperationException("Expected "+typeof(T).Name);
    }
    private static async Task Step(string name,Func<Task> action)
    { await action(); Console.WriteLine("PASS "+name); }

    internal static async Task Run(string dir, WorkerClient worker)
    {
        var catalog = new FeedCatalog(Path.Combine(dir,"catalog"));
        string xml = Path.Combine(dir,"original.xml");
        byte[] content = [0xef,0xbb,0xbf,.."<r>0007</r>"u8];
        File.WriteAllBytes(xml,content);
        var group = new FeedGroup(Guid.NewGuid(),"G");
        var other = new FeedGroup(Guid.NewGuid(),"H");
        var source = new Source(Guid.NewGuid(),SourceKind.File,xml);
        var feed = new Feed(Guid.NewGuid(),"Local",[source],[group.Id,other.Id]);
        var acquire = new FeedAcquirer(catalog,worker);
        await Step("Catalog CRUD, persistence, references, import rollback and scopes",async () =>
        {
            catalog.SaveGroup(group); catalog.SaveGroup(other); catalog.SaveFeed(feed);
            var reopened = new FeedCatalog(catalog.Root);
            reopened.SaveFeed(feed with { Name="Renamed",UpdateIntervalMinutes=15 });
            That(catalog.Load(feed.Id).Definition.Name=="Renamed" && catalog.Select([feed.Id],[group.Id,other.Id],true).Count==1,"scope");
            string backup = catalog.Export();
            var restore = new FeedCatalog(Path.Combine(dir,"restore"));
            restore.Import(backup);
            var imported=JsonSerializer.Deserialize<Configuration>(backup)!;
            string expected=FeedCatalog.Pack(imported with {Feeds=imported.Feeds.Select(f=>f with
                {Sources=f.Sources.Select(src=>src with {ApprovalRequired=true}).ToArray()}).ToArray()});
            That(restore.Export()==expected,"config roundtrip with approval required for imported sources");
            var invalid = new Configuration(1,[group with {Name="Wrong"}],[feed with {Groups=[Guid.NewGuid()]}]);
            await Fails<SqliteException>(()=>Task.Run(()=>restore.Import(FeedCatalog.Pack(invalid))));
            That(restore.Export()==expected,"atomic import");
            restore.RemoveGroup(group.Id); That(restore.Load(feed.Id).Definition.Groups.Length==1,"group removal");
            restore.RemoveFeed(feed.Id); That(restore.Select(all:true).Count==0,"delete feed");
            That(catalog.Use(s=>(long)s.One("PRAGMA foreign_keys")!,false)==1,"foreign keys");
            await Fails<SqliteException>(()=>Task.Run(()=>catalog.Use(s=>
            {
                long pages=(long)s.One("PRAGMA page_count")!;
                s.Exec("PRAGMA max_page_count="+pages);
                try { s.Exec("UPDATE Feeds SET description=zeroblob(4194304)"); }
                catch (SqliteException e) when (e.SqliteErrorCode!=13) { throw new InvalidOperationException("Expected SQLITE_FULL",e); }
                return true;
            })));
            That(catalog.Load(feed.Id).Definition.Description==null,"SQLITE_FULL rollback");
        });
        await Step("Priority, fallback, deduplication, immutable bytes and concurrent attempts",async () =>
        {
            var missing = source with {Id=Guid.NewGuid(),Location=Path.Combine(dir,"missing.xml")};
            catalog.SaveFeed(feed with {Sources=[missing,source]});
            var success = await acquire.AcquireAsync(feed.Id);
            That(success.SourceId==source.Id && success.FallbackReason=="SourceMissing" && success.SourceModified!=null,"fallback reason");
            That(success.Hash==Convert.ToHexString(SHA256.HashData(content)),"BOM identity");
            catalog.SaveFeed(feed with {Sources=[missing,source],Fallback=false});
            await Fails<AcquisitionException>(()=>acquire.AcquireAsync(feed.Id));
            That(catalog.Load(feed.Id).LastSuccess!.Hash==success.Hash,"preserve prior");
            catalog.SaveFeed(feed);
            var copy = feed with {Id=Guid.NewGuid(),Sources=[source with {Id=Guid.NewGuid()}]};
            catalog.SaveFeed(copy);
            await Task.WhenAll(acquire.AcquireAsync(feed.Id),acquire.AcquireAsync(copy.Id));
            string snapshots = Path.Combine(catalog.Root,"snapshots");
            That(Directory.GetFiles(snapshots,"*.xml").Length==1,"cross-feed dedup");
            File.WriteAllText(Path.Combine(snapshots,success.Hash+".xml"),"bad");
            await acquire.AcquireAsync(copy.Id);
            That(File.ReadAllBytes(Path.Combine(snapshots,success.Hash+".xml")).SequenceEqual(content),"repair corruption");
            using var verified=await acquire.OpenSnapshotAsync(success.Hash);
            That(!verified.CanWrite && verified.Position==0 && verified.ReadByte()==0xef,"pinned snapshot handle");
        });
        await Step("Stable file handle, folder tie, malformed source and cancellation",async () =>
        {
            string folder = Directory.CreateDirectory(Path.Combine(dir,"watch")).FullName;
            string a = Path.Combine(folder,"a.xml"), b = Path.Combine(folder,"b.xml");
            File.WriteAllText(a,"<r>"+new string('x',2_000_000)+"</r>"); File.WriteAllText(b,"<wrong/>");
            File.SetLastWriteTimeUtc(b,File.GetLastWriteTimeUtc(a));
            catalog.SaveFeed(feed with {Sources=[source with {Kind=SourceKind.Folder,Location=folder}]});
            bool blocked=false;
            var success=await acquire.AcquireAsync(feed.Id,p=>
            {
                if (p.Stage!="Copying") return;
                try { using var change=new FileStream(a,FileMode.Open,FileAccess.Write,FileShare.ReadWrite); }
                catch(IOException){blocked=true;}
            });
            That(blocked && success.Bytes==new FileInfo(a).Length,"writer excluded and tie");
            using var cts = new CancellationTokenSource();
            await Fails<OperationCanceledException>(()=>acquire.AcquireAsync(feed.Id,p=>cts.Cancel(),cts.Token));
            That(catalog.Load(feed.Id).LastResult=="Canceled" && catalog.Load(feed.Id).LastSuccess==success,"cancel rollback");
            File.WriteAllText(a,"<broken>");
            await Fails<AcquisitionException>(()=>acquire.AcquireAsync(feed.Id));
            That(catalog.Load(feed.Id).LastSuccess==success,"invalid XML rollback");
        });
        await Step("ZIP/GZIP selection, CRC, boundaries, quotas and nested data",()=>ArchiveChecks(dir,catalog,worker,feed,source,content));
        await Step("HTTP 200/304, redirect, failure, idle, Basic and Bearer TLS origin policy",()=>HttpChecks.Run(catalog,worker));
        await Step("DPAPI, public export and storage schema refusal",async () =>
        {
            var vault=new SecretVault(catalog);
            const string secret="never-export-canary";
            var id=vault.Store(new(Token:secret,Query:"key="+secret));
            That(vault.Get(id).Token==secret,"DPAPI roundtrip");
            var secure=new Source(Guid.NewGuid(),SourceKind.Http,"https://example.invalid/feed",Auth:Authentication.Bearer,PrivateQuery:true,SecretId:id);
            catalog.SaveFeed(feed with {Sources=[secure]});
            That(!catalog.Export().Contains(secret) && !catalog.Export().Contains(id.ToString()) &&
                !Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(catalog.Root,"secrets",id.ToString("N")+".dpapi"))).Contains(secret),"secret leak");
            await Fails<InvalidDataException>(()=>Task.Run(()=>catalog.SaveFeed(feed with {Sources=[secure with {Location="http://example.invalid/?key="+secret}]})));
            await Fails<InvalidDataException>(()=>Task.Run(()=>catalog.SaveFeed(feed with {Sources=[source with {Location=@"\\unapproved\share\feed.xml"}]})));
            var unknown=new FeedCatalog(Path.Combine(dir,"unknown"));
            unknown.Use(s=>{ s.Exec("PRAGMA user_version=12");return true; });
            await Fails<InvalidDataException>(()=>Task.Run(()=>new FeedCatalog(unknown.Root)));
            That(unknown.Use(s=>(long)s.One("PRAGMA user_version")!,false)==12,"unknown version");
            string bad=Directory.CreateDirectory(Path.Combine(dir,"bad","library")).FullName;
            string file=Path.Combine(bad,"feed.db");
            File.WriteAllText(file,"damaged");
            await Fails<SqliteException>(()=>Task.Run(()=>new FeedCatalog(Path.Combine(dir,"bad"))));
            That(File.ReadAllText(file)=="damaged","damaged db retained");
        });
        await Step("Crash during production acquisition and restart cleanup",async () =>
        {
            catalog.SaveFeed(feed);
            var start=new ProcessStartInfo(Environment.ProcessPath!) {UseShellExecute=false,CreateNoWindow=true};
            foreach (string arg in new[]{"crash",Environment.GetCommandLineArgs()[2],catalog.Root,feed.Id.ToString()}) start.ArgumentList.Add(arg);
            using var child=Process.Start(start)!;
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
            That(child.ExitCode==93 && catalog.Load(feed.Id).LastResult=="Running","real interruption");
            await acquire.RecoverAsync();
            That(catalog.Load(feed.Id).LastResult=="Interrupted" && !Directory.EnumerateFiles(Path.Combine(catalog.Root,"staging"),"*.rhstage").Any(),"recovery");
            string orphan=Convert.ToHexString(SHA256.HashData("orphan"u8));
            string objectPath=Path.Combine(catalog.Root,"snapshots",orphan+".xml");
            File.WriteAllBytes(objectPath,"orphan"u8.ToArray());
            File.WriteAllBytes(Path.Combine(catalog.Root,"staging",orphan+".pending"),[]);
            await acquire.RecoverAsync();
            That(File.Exists(objectPath) && (await acquire.RecoveryFindingsAsync()).Any(f=>f.SnapshotHash==orphan),"unclaimed legacy publication retained");
        });
        await Step("Worker memory ceiling, watchdog, cancellation, bad/truncated/oversized IPC",async () =>
        {
            var fixture=new WorkerClient(Environment.ProcessPath!);
            foreach(char c in "XMEHO")
            {
                bool rejected=false;
                try { await fixture.AnalyzeAsync(new MemoryStream([(byte)c]),new()); }
                catch(Exception e) when(e is IOException or InvalidDataException){rejected=true;}
                That(rejected,"bad IPC "+c);
            }
            await Fails<TimeoutException>(()=>fixture.AnalyzeAsync(new MemoryStream([(byte)'T']),new(){WorkerTime=TimeSpan.FromMilliseconds(500)}));
            using var stop=new CancellationTokenSource(500);
            await Fails<OperationCanceledException>(()=>fixture.AnalyzeAsync(new MemoryStream([(byte)'T']),new(),cancellation:stop.Token));
            using var large=new FileStream(Path.Combine(dir,"memory.xml"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
            large.Write("<r><!--"u8);
            byte[] block=Enumerable.Repeat((byte)'a',65536).ToArray();
            for(int i=0;i<2048;i++) large.Write(block);
            large.Write("--></r>"u8); large.Position=0;
            try { await worker.AnalyzeAsync(large,new(){WorkerMiB=192}); throw new InvalidOperationException("Expected hard limit"); }
            catch(InvalidDataException e) when(e.Message=="WorkerMemory"){ }
        });
    }

    private static async Task ArchiveChecks(string dir,FeedCatalog catalog,WorkerClient worker,Feed feed,Source src,byte[] data)
    {
        string zip=Path.Combine(dir,"test.zip"), gzip=Path.Combine(dir,"test.gz");
        using(var file=File.Create(zip))
        using(var archive=new ZipArchive(file,ZipArchiveMode.Create))
            foreach(string name in new[]{"a.xml","../escape.xml"})
            { using var entry=archive.CreateEntry(name).Open(); entry.Write(data); }
        var acquire=new FeedAcquirer(catalog,worker);
        void Set(Source source)=>catalog.SaveFeed(feed with {Sources=[source]});
        var zipped=src with {Location=zip,Archive=ArchiveKind.Zip};
        Set(zipped);
        await Fails<AcquisitionException>(()=>acquire.AcquireAsync(feed.Id));
        Set(zipped with {Entry="../escape.xml"});
        That((await acquire.AcquireAsync(feed.Id)).Bytes==data.Length && !File.Exists(Path.Combine(dir,"escape.xml")),"opaque entry name");
        await Fails<AcquisitionException>(()=>new FeedAcquirer(catalog,worker,new(){Entries=1}).AcquireAsync(feed.Id));
        byte[] damaged=File.ReadAllBytes(zip);
        int central=damaged.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        That(central>=0,"ZIP central header");
        damaged[central+16]^=1;
        File.WriteAllBytes(zip,damaged);
        await Fails<AcquisitionException>(()=>acquire.AcquireAsync(feed.Id));
        void Compress(byte[] bytes)
        { using var f=File.Create(gzip); using var g=new GZipStream(f,CompressionLevel.Fastest); g.Write(bytes); }
        Compress(data);
        Set(src with {Location=gzip,Archive=ArchiveKind.Gzip});
        That((await acquire.AcquireAsync(feed.Id)).Hash==Convert.ToHexString(SHA256.HashData(data)),"gzip identity");
        var gzipBytes=File.ReadAllBytes(gzip);
        gzipBytes[^8]^=1; File.WriteAllBytes(gzip,gzipBytes);
        await Fails<AcquisitionException>(()=>acquire.AcquireAsync(feed.Id));
        File.WriteAllBytes(gzip,gzipBytes[..^8]);
        await Fails<AcquisitionException>(()=>acquire.AcquireAsync(feed.Id));
        Compress(File.ReadAllBytes(zip));
        await Fails<AcquisitionException>(()=>acquire.AcquireAsync(feed.Id));
        Compress(Encoding.UTF8.GetBytes("<r>"+new string('x',65536)+"</r>"));
        foreach(var limits in new AcquisitionLimits[]{new(){Ratio=2},new(){XmlBytes=100},new(){InputBytes=10}})
            await Fails<AcquisitionException>(()=>new FeedAcquirer(catalog,worker,limits).AcquireAsync(feed.Id));
    }
}
