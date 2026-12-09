using System.Runtime.InteropServices;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

internal static class StreamAndFileTests
{
    internal static async Task Run(Suite suite)
    {
        await suite.Run("B3 non-seekable input and write-only non-seekable output",async () =>
        {
            using var source=System.IO.File.OpenRead(FilePath("input.Png")); using var input=new NonSeekable(source);
            using var sink=new MemoryStream(); using var output=new NonSeekable(sink,write:true);
            var result=await Processor.ConvertAsync(input,output,new() { Format=ImageFileFormat.Avif }); Require(result.Succeeded,result.ToString());
            Require(source.CanRead && sink.CanWrite && !input.Disposed && !output.Disposed);
            sink.Position=0; using var decoded=new MagickImage(sink); Require(decoded.Width==192);
        });
        await suite.Run("B3 non-seekable oversized input stops spooling and leaves caller open",async () =>
        {
            using var source=System.IO.File.OpenRead(FilePath("input.Png")); using var input=new NonSeekable(source);
            Error(await new ImageProcessor(new() { MaxInputBytes=16 }).InspectAsync(input),ImageErrorCode.ResourceLimit);
            Require(!input.Disposed && source.CanRead);
        });
        await suite.Run("B3 caller output failure leaves source open and no owned spool",async () =>
        {
            using var input=System.IO.File.OpenRead(FilePath("input.Png")); using var output=new FailingOutput();
            var result=await Processor.ConvertAsync(input,output,new()); Require(result.Error?.Code==ImageErrorCode.Io,result.ToString());
            Require(input.CanRead && !Directory.EnumerateFiles(EngineRuntime.Root,"work-*").Any());
        });
        await suite.Run("B3 cancel inside native read does not complete/dispose until actual return",async () =>
        {
            using var file=System.IO.File.OpenRead(FilePath("input.Png")); using var input=new GatedNativeInput(file);
            using var output=new MemoryStream(); using var cancel=new CancellationTokenSource();
            var task=Processor.ConvertAsync(input,output,new(),cancel.Token);
            try
            {
                await input.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                cancel.Cancel(); await Task.Delay(30); Require(!task.IsCompleted && !input.Disposed,"Returned while native callback still blocked");
            }
            finally { input.Release.Set(); }
            try { await task; throw new InvalidOperationException("Cancellation ignored"); }
            catch (OperationCanceledException e) { Require(e.CancellationToken==cancel.Token); }
            Require(!input.Disposed && file.CanRead && output.Length==0);
            Require(!Directory.EnumerateFiles(EngineRuntime.Root,"work-*").Any());
            Require((await Processor.InspectFileAsync(FilePath("input.Png"))).Succeeded);
        });
        await suite.Run("B3 pre-canceled file conversion never publishes",async () =>
        {
            using var cancel=new CancellationTokenSource(); cancel.Cancel(); string output=FilePath("cancelled.png");
            try { await Processor.ConvertFileAsync(FilePath("input.Png"),output,new(),cancel.Token); throw new InvalidOperationException("Cancellation ignored"); }
            catch (OperationCanceledException) { }
            Require(!System.IO.File.Exists(output) && !Directory.EnumerateFiles(Root,".radimhub-image-*.tmp").Any());
        });
        await suite.Run("B3 caller native-read IO error retains structured IO classification",async () =>
        {
            using var file=System.IO.File.OpenRead(FilePath("input.Png"));using var input=new GatedNativeInput(file) { Fail=true };
            using var output=new MemoryStream();input.Release.Set();
            var result=await Processor.ConvertAsync(input,output,new());Require(result.Error?.Code==ImageErrorCode.Io,result.ToString());
            Require(!input.Disposed&&file.CanRead&&output.Length==0);
        });
        await suite.Run("B3 atomic parallel collision, one winner and no source changes",async () =>
        {
            string input=FilePath("input.Png"),output=FilePath("raced.png"); byte[] before=System.IO.File.ReadAllBytes(input);
            var tasks=Enumerable.Range(0,4).Select(_=>Processor.ConvertFileAsync(input,output,new() { Format=ImageFileFormat.Png })).ToArray();
            var results=await Task.WhenAll(tasks);
            Require(results.Count(r=>r.Succeeded)==1 && results.Count(r=>r.Error?.Code==ImageErrorCode.Collision)==3);
            Require(before.SequenceEqual(System.IO.File.ReadAllBytes(input)) && !Directory.EnumerateFiles(Root,".radimhub-image-*.tmp").Any());
            using var decoded=new MagickImage(output); Require(decoded.Width==192);
        });
        await suite.Run("B3 hardlink identity is refused without touching source",async () =>
        {
            string input=FilePath("input.Png"),alias=FilePath("alias.png"); Require(CreateHardLink(alias,input,IntPtr.Zero));
            byte[] before=System.IO.File.ReadAllBytes(input);
            var result=await Processor.ConvertFileAsync(input,alias,new()); Require(result.Error?.Code==ImageErrorCode.SourceDestinationConflict,result.ToString());
            Require(before.SequenceEqual(System.IO.File.ReadAllBytes(input)) && before.SequenceEqual(System.IO.File.ReadAllBytes(alias)));
        });
        await suite.Run("B3 missing destination directory and invalid Windows device/ADS paths",async () =>
        {
            var missing=await Processor.ConvertFileAsync(FilePath("input.Png"),FilePath("absent/out.png"),new()); Require(missing.Error?.Code==ImageErrorCode.Io);
            foreach (string path in new[] { FilePath("NUL.png"),FilePath("out.png:stream"),FilePath("out.png ") })
            {
                var result=await Processor.ConvertFileAsync(FilePath("input.Png"),path,new()); Require(result.Error?.Code==ImageErrorCode.InvalidOptions,result.ToString());
            }
        });
        await suite.Run("B3 owned temporary files and native cache released",()=>
        {
            Require(!Directory.EnumerateFiles(EngineRuntime.Root,"work-*").Any());
            Require(!Directory.EnumerateFiles(Path.Combine(EngineRuntime.Root,"cache")).Any());
            return Task.CompletedTask;
        });
        await suite.Run("B3 UI-free assembly and public API",()=>
        {
            var assembly=typeof(ImageProcessor).Assembly;
            // IC-E3 (RH-045): the only RadimHub library the engine may use is the UI-free FileNaming (name templates); it has
            // no references of its own. Contracts, Core, Shell and modules stay forbidden (IMAGE_PROCESSING_ARCHITECTURE).
            static bool Forbidden(System.Reflection.AssemblyName a)=>a.Name?.Contains("Windows.Forms")==true || a.Name?.StartsWith("RadimHub.")==true;
            var references=assembly.GetReferencedAssemblies();
            Require(!references.Any(a=>Forbidden(a) && a.Name!="RadimHub.FileNaming"),string.Join(", ",references.Select(a=>a.Name)));
            var naming=typeof(RadimHub.FileNaming.FileNameTemplate).Assembly;
            Require(!naming.GetReferencedAssemblies().Any(Forbidden),"FileNaming: "+string.Join(", ",naming.GetReferencedAssemblies().Select(a=>a.Name)));
            foreach (var type in assembly.GetExportedTypes())
                foreach (var method in type.GetMethods(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.DeclaredOnly))
                    Require(!method.ToString()!.Contains("ImageMagick",StringComparison.Ordinal),method.ToString()!);
            return Task.CompletedTask;
        });
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLink(string newFile,string existing,IntPtr security);

    private sealed class NonSeekable(Stream inner,bool write=false):Stream
    {
        internal bool Disposed { get; private set; }
        public override bool CanRead=>!write; public override bool CanWrite=>write; public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException(); public override long Position { get=>throw new NotSupportedException();set=>throw new NotSupportedException(); }
        public override int Read(byte[] buffer,int offset,int count)=>inner.Read(buffer,offset,count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)=>inner.ReadAsync(buffer,token);
        public override void Write(byte[] buffer,int offset,int count)=>inner.Write(buffer,offset,count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken token=default)=>inner.WriteAsync(buffer,token);
        public override void Flush()=>inner.Flush(); public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Disposed=true; base.Dispose(disposing); }
    }
    private sealed class FailingOutput:Stream
    {
        public override bool CanRead=>false;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException(); public override long Position { get=>throw new NotSupportedException();set=>throw new NotSupportedException(); }
        public override void Write(byte[] b,int o,int c)=>throw new IOException("Isolated simulated output failure");
        public override void Flush(){} public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long v)=>throw new NotSupportedException();
    }
    private sealed class GatedNativeInput(Stream inner):Stream
    {
        internal bool Fail { get; init; }
        private int _starts;
        internal TaskCompletionSource Entered { get; }=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ManualResetEventSlim Release { get; }=new();
        internal bool Disposed { get; private set; }
        public override int Read(byte[] b,int o,int c)=>Read(b.AsSpan(o,c));
        public override int Read(Span<byte> b)
        {
            // First visit to position 0 is managed preflight. Second is native
            // image.Read after the successful complete preflight reset.
            if(inner.Position==0 && Interlocked.Increment(ref _starts)==2)
            { Entered.TrySetResult(); if(!Release.Wait(TimeSpan.FromSeconds(10))) throw new IOException("Test handshake timed out"); if(Fail)throw new IOException("Isolated native read failure"); }
            return inner.Read(b);
        }
        public override bool CanRead=>true;public override bool CanSeek=>true;public override bool CanWrite=>false;
        public override long Length=>inner.Length;public override long Position { get=>inner.Position;set=>inner.Position=value; }
        public override long Seek(long o,SeekOrigin s)=>inner.Seek(o,s);public override void Flush(){}
        public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void SetLength(long v)=>throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Disposed=true;if(disposing) Release.Dispose();base.Dispose(disposing); }
    }
}
