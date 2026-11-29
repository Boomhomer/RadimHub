using System.Net;

namespace RadimHub.XmlFeeds;

/// <summary>Public image transfers use the same checked DNS-to-socket path as feed acquisition.</summary>
public static class ProductImageSource
{
    public const int MaximumBytes = 6 << 20;

    public static bool TryUrl(string input,out Uri url)
    {
        if (input.Length is >0 and <=2048 && !input.Any(char.IsControl) &&
            Uri.TryCreate(input, UriKind.Absolute, out var candidate) &&
            candidate.Scheme is "http" or "https" && candidate.IsDefaultPort && !candidate.IsLoopback &&
            candidate.HostNameType is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6 &&
            candidate.UserInfo.Length==0 && candidate.Fragment.Length==0 &&
            (candidate.Scheme=="https" || candidate.Query.Length==0) &&
            (!IPAddress.TryParse(candidate.IdnHost,out var address) ||
                HttpSource.AllowsAddress(PublicSource(candidate),candidate,address)))
        {
            url=candidate;
            return true;
        }
        url=null!;
        return false;
    }

    private static Source PublicSource(Uri url) => new(Guid.Empty,SourceKind.Http,url.AbsoluteUri,PublicHttp:url.Scheme=="http");

    public static async Task<byte[]> FetchAsync(string input,CancellationToken cancellation=default)
    {
        if (!TryUrl(input,out var url)) throw new InvalidDataException("ImageUrlPolicy");
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        stop.CancelAfter(TimeSpan.FromSeconds(16));
        var limits=new AcquisitionLimits { InputBytes=MaximumBytes,Connect=TimeSpan.FromSeconds(4),Idle=TimeSpan.FromSeconds(5) };
        using var data=new MemoryStream();
        try
        {
            await new HttpSource(limits,new(limits,null),null).Copy(PublicSource(url),_ => (data,MaximumBytes),null,stop.Token)
                .ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(!cancellation.IsCancellationRequested) { throw new TimeoutException("ImageTimeout"); }
        stop.Token.ThrowIfCancellationRequested();
        return data.ToArray();
    }
}
