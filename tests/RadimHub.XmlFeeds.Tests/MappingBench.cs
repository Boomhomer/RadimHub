using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

internal static class MappingBench
{
    internal static async Task Run(string dir,WorkerClient worker,int size)
    {
        if (size is not (50_000_000 or 600_000_000)) throw new ArgumentException("Benchmark size");
        string path=Path.Combine(dir,"synthetic.xml");
        int rows=0;
        using(var file=File.Create(path))
        {
            file.Write("<feed>"u8);
            byte[][] samples=Enumerable.Range(0,4).Select(i=>Encoding.UTF8.GetBytes(
                $"<entry id='000{i}'><name>item{i}</name><image>a</image><image>b</image>"+
                (i%2==0?"<stock>42</stock>":"")+"<field><key>color</key><v>blue</v></field><description>"+
                new string((char)('a'+i),16384)+"</description></entry>")).ToArray();
            while(file.Position+samples[rows%4].Length+7<=size)
            {
                file.Write(samples[rows%4]);
                rows++;
            }
            file.Write("</feed>"u8);
            file.Write(Encoding.ASCII.GetBytes(new string(' ',(int)(size-file.Position))));
        }
        using var input=File.OpenRead(path);
        string hash=Convert.ToHexString(await SHA256.HashDataAsync(input));
        foreach(bool fallback in new[]{false,true})
        {
            var plan=new MappingPlan("/Element:0:4:feed/Element:0:5:entry",new(),[
                new(Guid.NewGuid(),"id","@id"),new(Guid.NewGuid(),"name","name"),new(Guid.NewGuid(),"images","image"),
                new(Guid.NewGuid(),"color",fallback?"field[key='color']/v":"field/v"),new(Guid.NewGuid(),"stock","stock")]);
            var request=new MappingRequest(hash,MappingMode.Extract,plan);
            input.Position=0;
            var clock=Stopwatch.StartNew();
            long directRows=0;
            var sink=new MappingSink(request,_=>directRows++);
            // Trusted deterministic fixture only. Baseline includes the same hashing and profiling pass.
            var direct=XmlEngine.Analyze(input,new(){SamplesPerPath=0},new(0,0),sink);
            double directMs=clock.Elapsed.TotalMilliseconds;
            input.Position=0;
            clock.Restart();
            await using var run=worker.Map(input,request,new(){WorkerTime=TimeSpan.FromMinutes(15)});
            long received=0,items=0;
            await foreach(var record in run.Records.ReadAllAsync())
            {
                received++;
                items+=record.Fields.Sum(f=>f.Original.Length);
            }
            var verified=await run.Completion;
            double ipcMs=clock.Elapsed.TotalMilliseconds;
            Checks.That(received==rows && directRows==rows && direct.Sha256==verified.Footer.Hash &&
                items==rows*5L+(rows+1)/2,"benchmark equivalence");
            using var host=Process.GetCurrentProcess();
            Console.WriteLine(JsonSerializer.Serialize(new {size,rows,fallback,directMs,ipcMs,
                endToEndMinusDirectMs=ipcMs-directMs,MBps=size/ipcMs/1000,items,verified.WireBytes,
                hostPeakBytes=host.PeakWorkingSet64,verified.Footer.WorkerPeakBytes,verified.Footer.WritingMs,
                verified.Footer.SubtreeEvaluationMs,hash}));
        }
    }
}
