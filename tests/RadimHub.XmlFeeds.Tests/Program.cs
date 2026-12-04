using RadimHub.XmlFeeds;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if (args.Length == 0)
{
    // Protocol fault fixture. Started by WorkerClient with redirected stdin.
    using var input = Console.OpenStandardInput();
    using var output = Console.OpenStandardOutput();
    byte[] header = new byte[28];
    input.ReadExactly(header);
    if(header.AsSpan(0,4).SequenceEqual("RHI1"u8)) return IndexChecks.Fault(header,input,output);
    if(header.AsSpan(0,4).SequenceEqual("RHM2"u8)) return MappingChecks.FaultReply(header,input,output);
    int mode = input.ReadByte();
    if (mode == 'X') return 31;
    if (mode is 'L' or 'P')
    {
        output.Write(header,0,20);
        byte[] pid = Encoding.ASCII.GetBytes("p"+Environment.ProcessId);
        output.WriteByte((byte)pid.Length);
        output.Write(pid);
        output.Flush();
        if (mode=='L') await Task.Delay(Timeout.InfiniteTimeSpan);
        byte[] valid = new byte[52];
        SHA256.HashData(new byte[]{(byte)mode}).CopyTo(valid,0);
        BinaryPrimitives.WriteInt64LittleEndian(valid.AsSpan(32),1);
        BinaryPrimitives.WriteInt64LittleEndian(valid.AsSpan(40),1);
        BinaryPrimitives.WriteInt32LittleEndian(valid.AsSpan(48),1);
        output.Write(valid);
        return 0;
    }
    if (mode == 'T') { await Task.Delay(Timeout.InfiniteTimeSpan); return 32; }
    output.Write(header,0,20);
    output.WriteByte(mode == 'M' ? (byte)255 : (byte)1);
    output.WriteByte((byte)'r');
    if (mode == 'E') return 0;
    byte[] summary = new byte[52];
    BinaryPrimitives.WriteInt64LittleEndian(summary.AsSpan(32),1);
    BinaryPrimitives.WriteInt64LittleEndian(summary.AsSpan(40),1);
    BinaryPrimitives.WriteInt32LittleEndian(summary.AsSpan(48),1);
    output.Write(summary);
    if (mode == 'O') output.WriteByte(1);
    return 0;
}
if (!File.Exists("RadimHub.slnx") || !Directory.Exists(".git")) throw new IOException("RepositoryRootRequired");
if(args is ["g11-orphan",var orphanRoot])
{
    using var abandoned=AnalyticalStore.Open(Path.GetFullPath(orphanRoot));
    abandoned.Session.Exec("CREATE TABLE fixture(value TEXT); INSERT INTO fixture VALUES('synthetic')");
    Environment.Exit(77);
}
if (args is ["d1-open",var measuredCatalog])
{
    IndexHardening.MeasureOpen(measuredCatalog,true);
    return 0;
}
if (args is ["catalog-upgrade-kill",var upgradeRoot,var upgradeRecovery,var upgradeStep])
{
    CatalogMarkerChecks.KillChild(upgradeRoot,upgradeRecovery,upgradeStep);
    return 1;
}
if (args is ["index-pin",var pinCatalog,var pinFeed])
{
    var library=new FeedCatalog(pinCatalog);
    var lease=library.OpenNavigation(new([Guid.Parse(pinFeed)]),TimeSpan.FromSeconds(10));
    if (lease.Generations.Count!=1) return 1;
    Environment.Exit(94);
}
if(args is ["update-crash",var executable,var directory,var target])
{
    var catalog=new FeedCatalog(directory);
    var feed=Guid.Parse(target);
    await new FeedIndex(catalog,new WorkerClient(executable)).BuildAsync(feed,new(RadimHub.XmlProcessing.IndexMode.Full,IndexBench.RowPath),
        new(){BatchRecords=16},reuseGeneration:catalog.ActiveGeneration(feed));
    return 0;
}
if (args is ["index-crash",var childWorker,var childCatalog,var childFeed])
{
    await new FeedIndex(new FeedCatalog(childCatalog),new WorkerClient(Path.GetFullPath(childWorker)))
        .BuildAsync(Guid.Parse(childFeed),new(RadimHub.XmlProcessing.IndexMode.Structural));
    return 0;
}
if (args is ["crash", var workerFile, var catalogPath, var feedId])
{
    var library = new FeedCatalog(catalogPath);
    await new FeedAcquirer(library,new WorkerClient(Path.GetFullPath(workerFile))).AcquireAsync(Guid.Parse(feedId),
        p => { if (p.ProvisionalRoot != null) Environment.Exit(93); });
    return 1;
}
if (args is ["index-bench-search" or "index-bench-distribution",var searchRun])
{
    if (!Guid.TryParseExact(searchRun,"N",out _)) throw new ArgumentException("RunId");
    string runRoot=Path.GetFullPath(Path.Combine("artifacts/xml-index/runs",searchRun));
    if(args[0]=="index-bench-search") IndexBench.Search(runRoot);
    else IndexBench.Distribution(runRoot);
    return 0;
}
if (args is ["index-bench-build",var indexWorker,var sizeText,var runName])
{
    if (!Guid.TryParseExact(runName,"N",out _)) throw new ArgumentException("RunId");
    await IndexBench.Build(Path.GetFullPath(Path.Combine("artifacts/xml-index/runs",runName)),
        new WorkerClient(Path.GetFullPath(indexWorker)),int.Parse(sizeText));
    return 0;
}
string parent = Path.GetFullPath("artifacts/xml-feeds/runs");
if(args is ["updates-large-resume",var resumeWorker,var runId])
{
    if(!Guid.TryParseExact(runId,"N",out _)) throw new ArgumentException("RunId");
    string run=Path.Combine(parent,runId);
    Paths.CheckLinks(run);
    await UpdateBench.Run(run,new WorkerClient(Path.GetFullPath(resumeWorker)),large:true,resume:true);
    return 0;
}
Paths.CheckLinks(parent);
Directory.CreateDirectory(parent);
string dir = Path.Combine(parent,Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
var worker = new WorkerClient(Path.GetFullPath(args[1]));
try
{
    if(args[0]=="d42") await CatalogMarkerChecks.Run(dir,worker);
    else if(args[0]=="d441") await CatalogRestoreStateChecks.Run(dir,worker);
    else if(args[0]=="workflow-mapping") await WorkflowMappingChecks.Run(dir,worker);
    else if(args[0]=="v6a") await ValueLengthChecks.Run(dir,worker);
    else if(args[0]=="v6b-policy") OverflowChecks.Policy(dir);
    else if(args[0]=="v6b-worker") await OverflowChecks.Worker(worker);
    else if(args[0]=="v6b-index") await OverflowIndexChecks.Run(dir,worker);
    else if(args[0]=="v6c") await OmissionConsumerChecks.Run(dir,worker);
    else if(args[0]=="search-omissions") await SearchOmissionChecks.Parameters(dir,worker);
    else if(args[0]=="search-omissions-perf") await SearchOmissionChecks.Measure(dir,worker);
    else if(args[0]=="h3-index") await H3IndexChecks.Run(dir,worker);
    else if(args[0]=="h3-mapping") await H3MappingChecks.Run(dir,worker);
    else if(args[0]=="h2") await ProductParameterChecks.Run(dir,worker);
    else if(args[0]=="g41") await EnrichmentHardening.Run(dir,worker);
    else if(args[0]=="g51") await ExportChecks.Hardening(dir,worker);
    else if(args[0]=="g5-faults") await ExportChecks.Faults(dir);
    else if(args[0]=="g45-perf") await EnrichmentExportMeasure.Run(dir,worker);
    else if(args[0]=="g5") await ExportChecks.Run(dir);
    else if(args[0]=="g4") await EnrichmentChecks.Run(dir,worker);
    else if(args[0]=="g3-hardening") await HistoryChecks.HardenAnalytics(dir,worker);
    else if(args[0]=="g11") await ComparisonChecks.Harden(dir,worker);
    else if(args[0]=="g21") await QualityChecks.Harden(dir,worker);
    else if(args[0]=="g31") await StructureMonitorChecks.Run(dir,worker);
    else if(args[0]=="g31h") await StructureMonitorChecks.Harden(dir,worker);
    else if(args[0]=="g32") await HistoryChecks.Assortment(dir,worker);
    else if(args[0]=="g33") await HistoryChecks.Values(dir,worker);
    else if(args[0]=="g3-history-perf") await HistoryChecks.Measure(dir,worker);
    else if(args[0]=="g2") await QualityChecks.Run(dir,worker);
    else if(args[0]=="g2-perf") await QualityChecks.Measure(dir,worker);
    else if(args[0]=="g1") await ComparisonChecks.Run(dir,worker);
    else if(args[0]=="g1-perf") await ComparisonChecks.Measure(dir,worker);
    else if(args[0]=="f62") await UnitNormalizationChecks.RunHardening(dir,worker);
    else if(args[0]=="f61") await UnitNormalizationChecks.Run(dir,worker);
    else if(args[0]=="f5") await SearchWorkspaceChecks.Run(dir,worker);
    else if(args[0]=="f5-reference") await SearchWorkspaceChecks.Reference(dir,worker,args[2]);
    else if(args[0]=="f41") await MappingHardeningChecks.Run(dir,worker);
    else if(args[0]=="f4") await MappingEditorChecks.Run(dir,worker);
    else if(args[0]=="f4-reference") await MappingEditorChecks.Reference(dir,worker,args[2],args[3]);
    else if(args[0]=="e1") await UpdateHardening.Run(dir,worker);
    else if(args[0]=="update-recovery") await UpdateRecovery.Run(dir,worker,Path.GetFullPath(args[1]));
    else if(args[0]=="updates") await UpdateChecks.Run(dir,worker);
    else if(args[0] is "updates-bench" or "updates-large") await UpdateBench.Run(dir,worker,args[0]=="updates-large");
    else if (args[0]=="d1") await IndexHardening.Run(dir,worker);
    else if (args[0] is "index" or "index-search") await IndexChecks.Run(dir,worker,Path.GetFullPath(args[1]),args[0]=="index-search");
    else if (args[0]=="c1") await HistoryHardening.Run(dir,worker);
    else if (args[0]=="mapping-bench") await MappingBench.Run(dir,worker,int.Parse(args[2]));
    else if (args[0]=="mapping") await MappingChecks.Run(dir,worker);
    else if (args[0] == "h1-sources") await H1Sources.Run(dir,worker);
    else if (args[0] == "h1-dimensions") UnitNormalizationChecks.CheckDimensions();
    else if (args[0] == "b1") await Hardening.Run(dir,worker);
    else if (args[0] == "check") await Checks.Run(dir,worker);
    else if (args[0] == "bench")
    {
        long bytes = long.Parse(args[2]);
        if (bytes is not (50_000_000 or 600_000_000 or 1_000_000_000)) throw new ArgumentException();
        string path = Path.Combine(dir,"fixture.xml");
        using (var output = File.Create(path))
        {
            byte[] start = [0xef,0xbb,0xbf,.."<root>"u8];
            output.Write(start);
            byte[] row = Encoding.UTF8.GetBytes("<entry key='0007'>"+new string('a',8192)+"</entry>");
            while (output.Position+row.Length+7 <= bytes) output.Write(row);
            output.Write("</root>"u8);
            output.Write(Encoding.ASCII.GetBytes(new string(' ',(int)(bytes-output.Position))));
        }
        var catalog = new FeedCatalog(Path.Combine(dir,"data"));
        var source = new Source(Guid.NewGuid(),SourceKind.File,path);
        var id = Guid.NewGuid();
        catalog.SaveFeed(new(id,"benchmark",[source],[]));
        using var proc = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        var live = new WorkerProgress();
        long started = Stopwatch.GetTimestamp();
        double firstCopy = 0, copied = 0, staged = 0, verified = 0;
        var result = await new FeedAcquirer(catalog,worker).AcquireAsync(id,p =>
        {
            if (p.Stage == "Copying")
            {
                if (firstCopy == 0) firstCopy = clock.Elapsed.TotalMilliseconds;
                copied = clock.Elapsed.TotalMilliseconds;
            }
            if (p.Stage == "Staged") staged = clock.Elapsed.TotalMilliseconds;
            if (p.Stage == "Verified") verified = clock.Elapsed.TotalMilliseconds;
        },live:live);
        double preview = Stopwatch.GetElapsedTime(started,live.RootTimestamp).TotalMilliseconds;
        double total = clock.Elapsed.TotalMilliseconds;
        using var original = File.OpenRead(path);
        if (result.Bytes != bytes || Convert.ToHexString(await SHA256.HashDataAsync(original)) != result.Hash ||
            catalog.Load(id).LastSuccess?.Hash != result.Hash) throw new InvalidDataException("Benchmark verification");
        proc.Refresh();
        Console.WriteLine(JsonSerializer.Serialize(new { bytes,result.Nodes,result.Paths,result.Hash,
            firstCopyProgressMs=firstCopy,lastCopyProgressMs=copied,stagedMs=staged,workerRootMs=preview,
            validationAndIpcMs=verified-staged,publicationMs=total-verified,totalMs=total,
            MBps=bytes/total/1000,hostPeakWorkingSet=proc.PeakWorkingSet64,snapshotBytes=new FileInfo(Path.Combine(dir,"data","snapshots",result.Hash+".xml")).Length }));
    }
    else throw new ArgumentException("Unknown mode");
}
finally
{
    // Only synthetic data below the unique directory allocated by this invocation.
    if (Path.GetDirectoryName(Path.GetFullPath(dir)) != parent || !Guid.TryParseExact(Path.GetFileName(dir),"N",out _))
        throw new IOException("Unexpected test directory");
    Paths.CheckLinks(dir);
    foreach (string item in Directory.EnumerateFileSystemEntries(dir,"*",SearchOption.AllDirectories)) Paths.CheckLinks(item);
    Directory.Delete(dir,true);
}
return 0;
