using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Harvester.Data;

/// <summary>One product of the stored list. The result of the last download is local and never goes to a backup.</summary>
public sealed record StoredProduct(string Code, IReadOnlyList<string> Links, IReadOnlyList<EprelChoice> Eprels, IReadOnlyList<int> Rows, string? WrongEprel, string? Choice)
{
    public ProductResult? Result { get; init; }

    public static StoredProduct From(HarvestProduct product, ProductResult? result) =>
        new(product.Code, product.Links, product.Eprels, product.Rows, product.WrongEprel, product.Choice) { Result = result };
    public HarvestProduct Product() => new(Code, Links, Eprels, Rows, WrongEprel) { Choice = Choice };
}

/// <summary>The whole state of the module: the output folder (null is the default one), the list and the last folder with results.</summary>
public sealed record HarvesterDocument(int SchemaVersion, string? OutputDirectory, IReadOnlyList<StoredProduct> Products)
{
    public const int Version = 1, MaxProducts = 20_000;
    public static HarvesterDocument Empty { get; } = new(Version, null, []);
    public string? LastFolder { get; init; }
    /// <summary>The last successfully downloaded product of every web, for the check of the supported webs. Local, never in a backup.</summary>
    public IReadOnlyDictionary<string, string>? Samples { get; init; }

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>The part of the document that a backup carries.</summary>
    public HarvesterDocument Portable() => this with { LastFolder = null, Samples = null, Products = [.. Products.Select(product => product with { Result = null })] };

    public static void Validate(HarvesterDocument document)
    {
        if (document.SchemaVersion != Version) throw new InvalidDataException("Nepodporovaná verze dat Harvesteru.");
        foreach (string? path in new[] { document.OutputDirectory, document.LastFolder })
            if (path is not null && (path.Length > 32000 || !Path.IsPathFullyQualified(path))) throw new InvalidDataException("Složka v datech Harvesteru není platná úplná cesta.");
        if (document.Products is null || document.Products.Count > MaxProducts || document.Products.Any(product => string.IsNullOrWhiteSpace(product?.Code) || product.Links is null ||
            product.Eprels is null || product.Rows is null || product.Links.Any(link => link is null) || product.Eprels.Any(item => Eprel.Number(item?.Number) is not { Length: > 0 })))
            throw new InvalidDataException("Seznam produktů Harvesteru není platný.");
        if (document.Samples?.Any(sample => string.IsNullOrWhiteSpace(sample.Value)) == true) throw new InvalidDataException("Ukázkové produkty v datech Harvesteru nejsou platné.");
        if (document.Products.DistinctBy(product => product.Code, StringComparer.OrdinalIgnoreCase).Count() != document.Products.Count)
            throw new InvalidDataException("Seznam produktů Harvesteru obsahuje stejný kód dvakrát.");
    }

    public byte[] Encode() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    public static HarvesterDocument Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var document = JsonSerializer.Deserialize<HarvesterDocument>(bytes, Json) ?? throw new InvalidDataException("Data Harvesteru jsou prázdná.");
            Validate(document);
            return document;
        }
        catch (JsonException error) { throw new InvalidDataException("Data Harvesteru nelze přečíst.", error); }
    }
}

public delegate Task<HarvestResult> HarvestRunner(IReadOnlyList<HarvestProduct> products, string folder, IProgress<HarvestProgress> progress, CancellationToken token);

public delegate Task<IReadOnlyList<SiteCheckResult>> SiteChecker(IReadOnlyDictionary<string, string> samples, IProgress<SiteCheckResult> progress, CancellationToken token);

/// <summary>Owns the only document of the module. Files are downloaded by the runner and the webs are read by the checker, which tests replace.</summary>
public sealed class HarvesterServices(string directory, Func<IDisposable>? enterWriter = null, HarvestRunner? runner = null, SiteChecker? checker = null)
{
    public const string ComponentId = "Harvester";
    public static string PathOf(string directory) => Path.Combine(directory, "harvester.json");
    public static string DefaultOutput => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Harvester");

    /// <summary>The working folder of the choice of pictures. It lies beside the document, so no backup carries it.</summary>
    public PickStore Picks()
    {
        string folder = Path.Combine(directory, "Vyber");
        LocalStoragePath.Require(Path.Combine(folder, "vyber.json"), ".part");
        return new(folder);
    }

    public HarvestRunner Runner { get; } = runner ?? RunAsync;
    public SiteChecker Checker { get; } = checker ?? CheckAsync;

    public HarvesterDocument Read()
    {
        LocalStoragePath.Require(PathOf(directory), ".write.lock");
        return new DocumentFile(PathOf(directory)).Read().Bytes is { } bytes ? HarvesterDocument.Decode(bytes) : HarvesterDocument.Empty;
    }

    /// <summary>Unreadable data are never overwritten silently, the read then fails first.</summary>
    public void Save(HarvesterDocument document)
    {
        HarvesterDocument.Validate(document);
        using var writer = enterWriter?.Invoke();
        LocalStoragePath.Require(PathOf(directory), ".write.lock");
        var file = new DocumentFile(PathOf(directory));
        var current = file.Read();
        if (current.Bytes is { } bytes) HarvesterDocument.Decode(bytes);
        file.Write(current.Revision, document.Encode());
    }

    private static async Task<HarvestResult> RunAsync(IReadOnlyList<HarvestProduct> products, string folder, IProgress<HarvestProgress> progress, CancellationToken token)
    {
        using var documents = new DocumentDownloader(GalleryReader.Network);
        await using var browser = new WindowsBrowser();
        return await new Harvest(documents, browser).RunAsync(products, folder, progress, token).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<SiteCheckResult>> CheckAsync(IReadOnlyDictionary<string, string> samples, IProgress<SiteCheckResult> progress, CancellationToken token)
    {
        using var documents = new DocumentDownloader(GalleryReader.Network);
        await using var browser = new WindowsBrowser();
        return await new Harvest(documents, browser).CheckSitesAsync(samples, progress, token).ConfigureAwait(false);
    }
}
