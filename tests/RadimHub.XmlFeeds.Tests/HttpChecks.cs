using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using RadimHub.XmlFeeds;

internal sealed record Request(string Path, Dictionary<string,string> Headers);
internal sealed record Reply(int Status,string Body,string Headers="",int? Declared=null,bool Stall=false);

internal sealed class LocalServer : IAsyncDisposable
{
    private readonly TcpListener server = new(IPAddress.Loopback,0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    internal readonly string Origin;
    internal LocalServer(Func<Request,Reply> handle,X509Certificate2? certificate=null)
    {
        server.Start();
        Origin = (certificate==null?"http":"https")+"://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port;
        loop = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                using var socket = await server.AcceptTcpClientAsync(stop.Token);
                try
                {
                    using var net = socket.GetStream();
                    using var tls = certificate == null ? null : new SslStream(net,true);
                    Stream transport = net;
                    if (tls != null) { await tls.AuthenticateAsServerAsync(certificate!); transport = tls; }
                    using var reader = new StreamReader(transport,Encoding.ASCII,false,1024,true);
                    string? line = await reader.ReadLineAsync(stop.Token);
                    if (line == null) continue;
                    string path = line.Split(' ')[1];
                    var headers = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                    while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync(stop.Token)))
                    {
                        int p=line.IndexOf(':');
                        headers.Add(line[..p],line[(p+1)..].Trim());
                    }
                    var reply = handle(new(path,headers));
                    byte[] body = Encoding.UTF8.GetBytes(reply.Body);
                    string head = $"HTTP/1.1 {reply.Status} Test\r\nConnection: close\r\nContent-Length: {reply.Declared ?? body.Length}\r\n{reply.Headers}\r\n";
                    await transport.WriteAsync(Encoding.ASCII.GetBytes(head),stop.Token);
                    if (reply.Stall) await Task.Delay(600,stop.Token);
                    await transport.WriteAsync(body,stop.Token);
                }
                catch (Exception e) when (e is IOException or System.Security.Authentication.AuthenticationException) { }
            }
        });
    }
    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        server.Stop();
        try { await loop; } catch (OperationCanceledException) { } catch (SocketException) when (stop.IsCancellationRequested) { }
        stop.Dispose();
    }
}

internal static class HttpChecks
{
    internal static async Task Run(FeedCatalog catalog, WorkerClient worker)
    {
        int conditional=0, full=0;
        await using var server = new LocalServer(req =>
        {
            if (req.Path == "/redirect") return new(302,"","Location: /feed\r\n");
            if (req.Path == "/bad") return new(200,"<r",Declared:20);
            if (req.Path == "/slow") return new(200,"<r/>",Stall:true);
            if (req.Path != "/feed") return new(503,"");
            if (req.Headers.GetValueOrDefault("If-None-Match") == "\"v1\"" && req.Headers.ContainsKey("If-Modified-Since"))
            { conditional++; return new(304,""); }
            full++;
            return new(200,"<http/>","ETag: \"v1\"\r\nLast-Modified: Tue, 04 Mar 2025 10:00:00 GMT\r\n");
        });
        var src = new Source(Guid.NewGuid(),SourceKind.Http,server.Origin+"/redirect",PublicHttp:true,TrustNetwork:true);
        var f = new Feed(Guid.NewGuid(),"HTTP",[src],[]);
        catalog.SaveFeed(f);
        var acquire = new FeedAcquirer(catalog,worker);
        var first = await acquire.AcquireAsync(f.Id);
        var next = await acquire.AcquireAsync(f.Id);
        Checks.That(next.NotModified && next.Hash==first.Hash && conditional==1,"304");
        File.Delete(Path.Combine(catalog.Root,"snapshots",first.Hash+".xml"));
        Checks.That(!(await acquire.AcquireAsync(f.Id)).NotModified && full==2,"missing cached object");
        foreach (var endpoint in new[] { "/bad","/down","/slow" })
        {
            catalog.SaveFeed(f with { Sources=[src with { Location=server.Origin+endpoint }] });
            await Checks.Fails<AcquisitionException>(()=>new FeedAcquirer(catalog,worker,new(){Idle=TimeSpan.FromMilliseconds(150)}).AcquireAsync(f.Id));
            Checks.That(catalog.Load(f.Id).LastSuccess!.Hash==first.Hash,"retain prior HTTP success");
        }
        catalog.SaveFeed(f with { Sources=[src with { TrustNetwork=false }] });
        await Checks.Fails<AcquisitionException>(()=>acquire.AcquireAsync(f.Id));
        string local=Path.Combine(Path.GetDirectoryName(catalog.Root)!,"fallback.xml");
        File.WriteAllText(local,"<fallback/>");
        var backup=new Source(Guid.NewGuid(),SourceKind.File,local);
        catalog.SaveFeed(f with {Sources=[src with {Location=server.Origin+"/down"},backup]});
        var fallback=await acquire.AcquireAsync(f.Id);
        Checks.That(fallback.SourceId==backup.Id && fallback.FallbackReason=="HTTP503" && fallback.SourceModified!=null,"mixed sources");
        catalog.SaveFeed(f with { Sources=[src with { Location=server.Origin+"/slow" }] });
        await Checks.Fails<TimeoutException>(()=>new FeedAcquirer(catalog,worker,new(){Total=TimeSpan.FromMilliseconds(100)}).AcquireAsync(f.Id));
        await Authentication(catalog);
    }

    internal static async Task Authentication(FeedCatalog catalog)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(1));
        // Schannel requires an addressable private key for the TLS server credential.
        using var cert = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx),null,X509KeyStorageFlags.UserKeySet);
        var chain = new X509ChainPolicy { TrustMode=X509ChainTrustMode.CustomRootTrust, RevocationMode=X509RevocationMode.NoCheck };
        chain.CustomTrustStore.Add(cert);
        string? forwarded="unvisited", initial=null;
        await using var second = new LocalServer(r=> { forwarded=r.Headers.GetValueOrDefault("Authorization"); return new(200,"<ok/>"); },cert);
        await using var first = new LocalServer(r=>
        {
            initial=r.Headers.GetValueOrDefault("Authorization");
            if (r.Path=="/private/feed?key=%63anary&key=%2f&space=a+b&tilde=%7e") return new(200,"<signed/>");
            return new(302,"","Location: "+second.Origin+"/data\r\n");
        },cert);
        var vault = new SecretVault(catalog);
        var id = vault.Store(new("user","pass","test-canary"));
        var limits = new AcquisitionLimits();
        var adapter = new HttpSource(limits,new(limits,null),vault,chain);
        var signed = new Source(Guid.NewGuid(),SourceKind.Http,first.Origin,TrustNetwork:true,PrivateQuery:true,
            SecretId:vault.Store(new(Query:"key=%63anary&key=%2f&space=a+b&tilde=%7e",Path:"/private/feed")));
        using var signedBody = new MemoryStream();
        await adapter.Copy(signed,_=>(signedBody,limits.InputBytes),null,default);
        Checks.That(Encoding.UTF8.GetString(signedBody.ToArray())=="<signed/>","private URL path and query");
        await Checks.Fails<InvalidDataException>(()=>adapter.Copy(signed with
        {
            RedirectOrigins=[second.Origin], SecretId=vault.Store(new(Query:"key=redirect"))
        },_=>(signedBody,limits.InputBytes),null,default));
        Checks.That(forwarded=="unvisited","private query forbids even an approved cross-origin redirect");
        foreach (var mode in new[] { RadimHub.XmlFeeds.Authentication.Basic,RadimHub.XmlFeeds.Authentication.Bearer })
        {
            var source = new Source(Guid.NewGuid(),SourceKind.Http,first.Origin+"/data",TrustNetwork:true,
                Auth:mode,SecretId:id,RedirectOrigins:[second.Origin]);
            using var output = new MemoryStream();
            if (mode == RadimHub.XmlFeeds.Authentication.Basic)
                await Checks.Fails<HttpRequestException>(()=>new HttpSource(limits,new(limits,null),vault).Copy(source,_=>(output,limits.InputBytes),null,default));
            await adapter.Copy(source,_=>(output,limits.InputBytes),null,default);
            Checks.That(initial==(mode==RadimHub.XmlFeeds.Authentication.Basic?"Basic dXNlcjpwYXNz":"Bearer test-canary") && forwarded==null,"redirect auth");
            await Checks.Fails<InvalidDataException>(()=>adapter.Copy(source with {RedirectOrigins=[]},_=>(output,limits.InputBytes),null,default));
        }
    }
}
