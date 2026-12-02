using System.Diagnostics;
using System.Net;
using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

internal static partial class Program
{
    private static async Task MeasureG62()
    {
        var assets=new List<byte[]>();
        var assetShapes=new List<(uint width,uint height,string codec)>();
        for(int i=0;i<20;i++)
        {
            uint width=(uint)(1100+67*i),height=(uint)(1000+23*i);
            var format=(i%5) switch {0=>MagickFormat.WebP,1 or 2=>MagickFormat.Jpeg,_=>MagickFormat.Png};
            using var image=new MagickImage(MagickColors.White,width,height);
            var paint=new Drawables();
            var random=new Random(i+121);
            for(int j=0;j<90;j++)
            {
                double x=random.Next((int)width),y=random.Next((int)height);
                paint.FillColor(new MagickColor((byte)random.Next(256),(byte)random.Next(256),(byte)random.Next(256)))
                    .Rectangle(x,y,Math.Min(width-1,x+random.Next(25,510)),Math.Min(height-1,y+random.Next(25,360)));
            }
            paint.Draw(image);
            assets.Add(image.ToByteArray(format));assetShapes.Add((width,height,format.ToString()));
        }
        for(int i=0;i<4;i++)assets.Add(Xml("<circle cx='12' cy='12' r='8' fill='#b56e39'/><rect width='12' height='8' x='15' y='6' fill='blue'/>"));
        assets.Add("{\"error\":\"not an image\"}"u8.ToArray());
        var settings=new ImageDownloadSettings(Processing:new(false,new(){Format=ImageFileFormat.Jpeg,Quality=90,
            Resize=new(){Mode=ImageResizeMode.Fit,Width=1200,Height=1200}},new(320,220)));
        string target=Dir("processed");
        var requests=Enumerable.Range(0,144).Select(i=>Request("g62-"+i,"asset/"+(i%36),"K"+i.ToString("D3"))).ToArray();
        using var transport=new Handler(async (uri,_,token)=>
        {
            int i=int.Parse(uri.Segments[^1]);await Task.Delay(5+i%9,token);
            return i==35?new(HttpStatusCode.NotFound):Reply(assets[i%assets.Count]);
        });
        await using var engine=new ImageDownloadEngine(settings,transport);
        using var samples=new CancellationTokenSource();using var process=Process.GetCurrentProcess();
        process.Refresh();long baseline=process.WorkingSet64,peak=baseline,stage=0;
        var sampler=Task.Run(async () =>
        {
            while(!samples.IsCancellationRequested)
            {
                process.Refresh();peak=Math.Max(peak,process.WorkingSet64);
                stage=Math.Max(stage,Directory.Exists(target)?Directory.EnumerateFiles(target,".radimhub-batch-*.tmp").Sum(Length):0);
                await Task.Delay(15);
            }
        });
        ImageDownloadBatch batch;
        try {batch=await engine.DownloadAsync(requests,target);}
        finally{samples.Cancel();await sampler;}
        Clean(target);
        Need(batch.Summary.Total==144 && batch.Summary.Published>120 && batch.Summary.Failed>0 && batch.Summary.HttpRequests==36,
            "Representative batch totals " + string.Join(" | ",batch.Results.GroupBy(r=>(r.State,r.Diagnostic)).Select(group=>new{group.Key,Count=group.Count()})));
        var began=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var slow=new ImageDownloadEngine(settings,new Handler(async (_,_,token)=>
        {began.TrySetResult();await Task.Delay(Timeout.Infinite,token);return Reply(Png);}));
        using var cancellation=new CancellationTokenSource();
        var pending=slow.DownloadAsync(requests,Dir("canceled"),cancellation:cancellation.Token);
        await began.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var watch=Stopwatch.StartNew();cancellation.Cancel();var stopped=await pending;watch.Stop();
        Need(stopped.Summary.Canceled==144 && stopped.Summary.ActiveTransfers==0,"Settled cancellation");
        Clean(Dir("canceled"));
        Write("g62-measure.json",new {samples=batch.Summary.Total,batch.Summary.HttpRequests,batch.Summary.Published,batch.Summary.Failed,
            batch.Summary.TransferredBytes,elapsedMilliseconds=batch.Elapsed.TotalMilliseconds,
            acquisitionMilliseconds=batch.Timings!.Acquisition.TotalMilliseconds,validationMilliseconds=batch.Timings.Validation.TotalMilliseconds,
            conversionMilliseconds=batch.Timings.Conversion.TotalMilliseconds,publicationMilliseconds=batch.Timings.Publication.TotalMilliseconds,
            resultingBytes=batch.Results.Where(item=>item.PublishedOwnFile).Sum(item=>item.Output!.Bytes),
            peakWorkingSetIncreaseBytes=peak-baseline,peakSampledBatchStagingBytes=stage,peakTransfers=transport.Peak,uniqueSizes=assetShapes.Count,
            shortestSource=1100,longestSource=2373,cancellationMilliseconds=watch.Elapsed.TotalMilliseconds});

        static long Length(string file){try{return new FileInfo(file).Length;}catch(IOException){return 0;}}
    }
}
