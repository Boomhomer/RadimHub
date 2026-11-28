using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static partial class IndexBench
{
    internal const string RootPath="/Element:0:4:feed";
    internal const string RowPath=RootPath+"/Element:0:1:r";
    internal const string CodePath=RowPath+"/Attribute:0:4:code";
    internal const string TitlePath=RowPath+"/Element:0:5:title";
    internal static readonly Guid FeedId=new("cb144241-f537-48ca-9d2c-24973516510f");
    internal static async Task Build(string root,WorkerClient worker,int bytes)
    {
        if (bytes is not (50_000_000 or 600_000_000)) throw new ArgumentOutOfRangeException(nameof(bytes));
        Paths.CheckLinks(root);
        Directory.CreateDirectory(root);
        string file=Path.Combine(root,"synthetic.xml");
        int count=(bytes-13)/600;
        using (var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072))
        {
            stream.Write("<feed>"u8);
            for(int i=0;i<count;i++)
            {
                var prefix=Encoding.UTF8.GetBytes(FormattableString.Invariant($"<r code='{i:D8}'><title>Česká řada model{i:D8}</title><body>"));
                stream.Write(prefix);
                byte[] padding=new byte[600-prefix.Length-11];
                padding.AsSpan().Fill((byte)('a'+i%26));
                stream.Write(padding);
                stream.Write("</body></r>"u8);
            }
            stream.Write("</feed>"u8);
            stream.Write(Encoding.ASCII.GetBytes(new string(' ',checked((int)(bytes-stream.Position)))));
        }
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        catalog.SaveFeed(new(FeedId,"Index qualification",[new(Guid.NewGuid(),SourceKind.File,file)],[]));
        var acquisition=await new FeedAcquirer(catalog,worker,new(){WorkerTime=TimeSpan.FromMinutes(30),Total=TimeSpan.FromHours(1)}).AcquireAsync(FeedId);
        var watch=Stopwatch.StartNew();
        var result=await new FeedIndex(catalog,worker).BuildAsync(FeedId,new(IndexMode.Selective,RowPath,[CodePath,TitlePath]));
        double buildMs=watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        catalog.ActivateGeneration(result.Identity,null);
        double activationMs=watch.Elapsed.TotalMilliseconds;
        That(result.Extraction.Records==count+1 && result.Extraction.Values==2L*count,"Benchmark counts");
        if(bytes==600_000_000) That(result.WireBytes>256L<<20,"Dense IPC");
        using var process=Process.GetCurrentProcess();
        var json=JsonSerializer.Serialize(new{bytes,count,buildMs,activationMs,hostPeakBytes=process.PeakWorkingSet64,
            result,dbBytes=new FileInfo(Path.Combine(root,"catalog","library","feed.db")).Length});
        File.WriteAllText(Path.Combine(root,"build.json"),json);
        Console.WriteLine(json);
    }
}
