using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Harvester;

/// <summary>One downloaded picture; the file is relative to the working folder.</summary>
public sealed record PickedPicture(string File, bool Chosen = true);

/// <summary>Downloaded pictures of one product and the choice made among them. Everything is chosen at the start.</summary>
public sealed record Pick(string Code, ProductResult Result, IReadOnlyList<PickedPicture> Pictures)
{
    public string? Label { get; init; }
    public string? Sheet { get; init; }
    /// <summary>The picture the user made the main one; null leaves the order of the gallery.</summary>
    public int? Main { get; init; }
    /// <summary>The user has already looked at the gallery.</summary>
    public bool Seen { get; init; }

    [JsonIgnore] public int Chosen => Pictures.Count(picture => picture.Chosen);
    [JsonIgnore] public bool HasFiles => Chosen > 0 || Label != null || Sheet != null;
    /// <summary>Every file of the product, chosen or not.</summary>
    [JsonIgnore] public IEnumerable<string> Files => [.. Pictures.Select(picture => picture.File), .. new[] { Label, Sheet }.OfType<string>()];

    /// <summary>Numbers in the file names: zero is the main picture, null a picture left out. The place of a main picture that could not be downloaded stays free.</summary>
    public IReadOnlyList<int?> Numbers()
    {
        int? main = Main ?? (Result.MainMissing ? null : Pictures.Select((picture, index) => (picture, index)).Where(item => item.picture.Chosen).Select(item => (int?)item.index).FirstOrDefault());
        int next = 1;
        return [.. Pictures.Select((picture, index) => !picture.Chosen ? null : index == main ? 0 : (int?)next++)];
    }

    public Pick Choose(int index, bool chosen) => this with
    {
        Pictures = [.. Pictures.Select((picture, at) => at == index ? picture with { Chosen = chosen } : picture)],
        Main = !chosen && Main == index ? null : Main
    };
    public Pick ChooseAll(bool chosen) => this with { Pictures = [.. Pictures.Select(picture => picture with { Chosen = chosen })], Main = chosen ? Main : null };
    public Pick AsMain(int index) => Choose(index, true) with { Main = index };
}

/// <summary>The working folder of the choice: downloaded files in a subfolder of every download and the choice itself. Nothing here belongs to a backup.</summary>
public sealed class PickStore(string directory)
{
    private const int Version = 1;
    private sealed record Document(int SchemaVersion, IReadOnlyList<Pick> Products);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, Converters = { new JsonStringEnumConverter() } };
    private string ChoiceFile => Path.Combine(directory, "vyber.json");

    public string PathOf(string file) => Path.Combine(directory, file);

    /// <summary>A new folder for one download, so a repeated product never meets its older files.</summary>
    public string NewFolder() => Path.Combine(directory, Guid.NewGuid().ToString("N"));

    /// <summary>The result of a download as the start of the choice.</summary>
    public Pick Take(ProductResult result) => new(result.Code, result, [.. result.Files.Select(file => new PickedPicture(Relative(file)))])
    {
        Label = result.LabelFile is { } label ? Relative(label) : null,
        Sheet = result.SheetFile is { } sheet ? Relative(sheet) : null
    };

    private string Relative(string file)
    {
        string path = Path.GetRelativePath(directory, file);
        return Safe(path) ? path : throw new IOException("Soubor není v pracovní složce.");
    }

    private static bool Safe(string? path) => path is { Length: > 0 } && !Path.IsPathRooted(path) && !path.Contains(':') && !path.Split('/', '\\').Any(part => part is "" or "." or "..");

    /// <summary>A repeated download keeps the choice for the pictures that came again. When less came than before, the older one stays.</summary>
    public Pick Renew(Pick old, Pick fresh)
    {
        if (fresh.Files.Count() < old.Files.Count()) return old;
        if (old.Main == null && old.Chosen == old.Pictures.Count) return fresh;
        var before = old.Pictures.Select((picture, index) => (Print(picture.File), picture.Chosen, Main: index == old.Main)).ToArray();
        var next = fresh;
        for (int i = 0; i < fresh.Pictures.Count; i++)
        {
            if (Print(fresh.Pictures[i].File) is not { } print) continue;
            var same = before.FirstOrDefault(item => item.Item1 == print);
            if (same.Item1 == null) continue;
            if (same.Main) next = next.AsMain(i);
            else if (!same.Chosen) next = next.Choose(i, false);
        }
        return next;
    }

    private string? Print(string file)
    {
        try { return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(PathOf(file)))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The unfinished choice. Products whose files are gone are left out.</summary>
    public IReadOnlyList<Pick> Read()
    {
        if (!File.Exists(ChoiceFile)) return [];
        try
        {
            var document = JsonSerializer.Deserialize<Document>(File.ReadAllBytes(ChoiceFile), Json);
            if (document is not { SchemaVersion: Version, Products: not null } || document.Products.Any(pick => pick is not { Code.Length: > 0, Result.Links: not null, Pictures: not null } ||
                pick.Pictures.Any(picture => picture == null) || !pick.Files.All(Safe) || pick.Main is { } main && (main < 0 || main >= pick.Pictures.Count || !pick.Pictures[main].Chosen)))
                throw new InvalidDataException("Rozdělaný výběr fotek není platný.");
            return [.. document.Products.Where(pick => pick.Files.All(file => File.Exists(PathOf(file))))];
        }
        catch (JsonException error) { throw new InvalidDataException("Rozdělaný výběr fotek nelze přečíst.", error); }
    }

    public void Write(IEnumerable<Pick> picks)
    {
        Directory.CreateDirectory(directory);
        string part = ChoiceFile + ".part";
        File.WriteAllBytes(part, JsonSerializer.SerializeToUtf8Bytes(new Document(Version, [.. picks]), Json));
        File.Move(part, ChoiceFile, true);
    }

    /// <summary>Deletes downloads that no product of the choice uses. Only the folders made here are touched; a file in use waits for the next time.</summary>
    public void Clean(IEnumerable<Pick> keep)
    {
        if (!Directory.Exists(directory)) return;
        var used = keep.SelectMany(pick => pick.Files).Select(PathOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in Directory.GetDirectories(directory).Where(path => Guid.TryParseExact(Path.GetFileName(path), "N", out _)))
            try
            {
                if (new DirectoryInfo(folder).LinkTarget != null) continue;
                string[] files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
                if (!files.Any(used.Contains)) { Directory.Delete(folder, true); continue; }
                foreach (string file in files.Where(file => !used.Contains(file))) File.Delete(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Copies the chosen files of whole products into the output folder. A product that fails or is canceled leaves nothing there and stays in the choice.</summary>
    public async Task<HarvestResult> SaveAsync(IReadOnlyList<(HarvestProduct Product, Pick Pick)> items, string folder, IProgress<HarvestProgress>? progress = null, CancellationToken cancellation = default)
    {
        var results = new List<ProductResult>();
        for (int i = 0; i < items.Count && !cancellation.IsCancellationRequested; i++)
        {
            var (product, pick) = items[i];
            progress?.Report(new(i, ProductState.Downloading, "ukládá se"));
            var done = new List<string>();
            try
            {
                var numbers = pick.Numbers();
                for (int at = 0; at < numbers.Count; at++)
                    if (numbers[at] is { } number) await CopyAsync(pick.Pictures[at].File, "", number).ConfigureAwait(false);
                if (pick.Label != null) await CopyAsync(pick.Label, Harvest.LabelFolder, 0).ConfigureAwait(false);
                if (pick.Sheet != null) await CopyAsync(pick.Sheet, Harvest.SheetFolder, 0).ConfigureAwait(false);
                var result = Harvest.Evaluate(product, pick.Result.Links, pick.Result.Label, pick.Result.Sheet, pick.Result.MainMissing && pick.Main == null && (pick.Chosen > 0 || pick.Pictures.Count == 0),
                    pick.Result.State == ProductState.Canceled, pick.Chosen, !pick.Seen) with { Picked = true };
                if (result.Text.Length == 0) result = result with { Text = "bez obrázků" };
                results.Add(result);
                progress?.Report(new(i, result.State, result.Text, result));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
            {
                foreach (string path in done)
                    try { File.Delete(path); }
                    catch (Exception left) when (left is IOException or UnauthorizedAccessException) { }
                if (error is OperationCanceledException) break;
                progress?.Report(new(i, ProductState.Failed, error.Message));
            }

            async Task CopyAsync(string file, string under, int number)
            {
                string target = Path.Combine(folder, under, Harvest.Stem(product.Code, number) + Path.GetExtension(file)), part = target + ".part";
                if (File.Exists(target)) throw new IOException($"Soubor {Path.GetFileName(target)} už existuje.");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                try
                {
                    await using (var from = File.OpenRead(PathOf(file)))
                    await using (var to = new FileStream(part, FileMode.Create, FileAccess.Write))
                        await from.CopyToAsync(to, cancellation).ConfigureAwait(false);
                    File.Move(part, target);
                    done.Add(target);
                }
                finally { File.Delete(part); }
            }
        }
        return new(folder, results);
    }
}
