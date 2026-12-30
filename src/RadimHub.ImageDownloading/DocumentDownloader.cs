using System.Collections.Concurrent;
using System.Text;

namespace RadimHub.ImageDownloading;

public sealed record DocumentRequest(string Url, long MaxBytes = 16L << 20)
{
    public string? Accept { get; init; }
    /// <summary>Extra headers of a public page request. Cookies and authorization are not supported.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }
}

/// <summary>A downloaded page or file, or the reason why it could not be downloaded.</summary>
public sealed record DownloadedDocument(Uri? Address, byte[] Content, string? MediaType, string? Charset, int Attempts,
    DownloadState State, string? Diagnostic)
{
    public bool Succeeded => State == DownloadState.Completed;

    /// <summary>Content as text: a byte order mark, then the declared charset, then UTF-8.</summary>
    public string Text()
    {
        Encoding encoding = Encoding.UTF8;
        try { if (Charset != null) encoding = Encoding.GetEncoding(Charset.Trim('"', '\'', ' ')); }
        catch (ArgumentException) { }
        using var reader = new StreamReader(new MemoryStream(Content), encoding, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}

/// <summary>Downloads public pages, JSON and PDF into memory with the same address policy, retries and limits as images.</summary>
public sealed class DocumentDownloader : IDisposable
{
    private readonly DownloadNetwork _network;
    private readonly DownloadNetworkOptions _options;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _hosts = new(StringComparer.OrdinalIgnoreCase);

    static DocumentDownloader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public DocumentDownloader(DownloadNetworkOptions? options = null) : this(options ?? new(), null) { }

    internal DocumentDownloader(DownloadNetworkOptions options, HttpMessageHandler? testHandler)
    {
        options.Validate();
        _options = options;
        _network = new(options, testHandler);
    }

    public async Task<DownloadedDocument> DownloadAsync(DocumentRequest request, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxBytes is < 1 or > 64L << 20) throw new ArgumentOutOfRangeException(nameof(request));
        Uri? address = null;
        string? type = null, charset = null;
        int attempts = 0;
        try
        {
            using var target = new MemoryStream();
            await _network.FetchAsync(DownloadNetwork.Target(request.Url, _options.AllowPublicHttp), target, request.MaxBytes,
                host => _hosts.GetOrAdd(host, _ => new(_options.PerHost, _options.PerHost)), attempt => attempts = attempt,
                (_, _) => { }, _ => { }, cancellation, Prepare, (uri, content) =>
                {
                    address = uri;
                    type = content.Headers.ContentType?.MediaType;
                    charset = content.Headers.ContentType?.CharSet;
                }).ConfigureAwait(false);
            return new(address, target.ToArray(), type, charset, attempts, DownloadState.Completed, null);
        }
        catch (DownloadFailure error)
        {
            return new(address, [], type, charset, attempts, error.Kind switch
            {
                Failure.Url => DownloadState.RejectedUrl, Failure.ByteLimit => DownloadState.LimitExceeded,
                Failure.Format => DownloadState.UnsupportedFormat, Failure.Invalid => DownloadState.InvalidContent,
                _ => DownloadState.NetworkError
            }, error.Message);
        }

        void Prepare(HttpRequestMessage message)
        {
            if (request.Accept != null) message.Headers.TryAddWithoutValidation("Accept", request.Accept);
            foreach (var (name, value) in request.Headers ?? new Dictionary<string, string>())
            {
                message.Headers.Remove(name);
                message.Headers.TryAddWithoutValidation(name, value);
            }
        }
    }

    public void Dispose() => _network.Dispose();
}
