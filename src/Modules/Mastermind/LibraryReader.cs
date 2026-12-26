using System.Collections.Concurrent;
using System.Drawing.Imaging;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal enum MapState { Unknown, Available, Missing, Damaged }

/// <summary>Nález v knihovně. Bez Node ukazuje na list, bez Sheet na celou mapu.</summary>
internal sealed record LibraryHit(string Entry, Guid? Sheet, Guid? Node, string Text, string Detail);

/// <summary>
/// Čte mapy z knihovny na pozadí: text pro hledání, miniatury a dostupnost. Výsledky drží podle cesty,
/// velikosti a času změny. Nic neukládá na disk, takže se nedostane ani do zálohy.
/// </summary>
internal sealed class LibraryReader : IDisposable
{
    internal const int MaxHits = 200;
    private const int MaxThumbnails = 96;
    /// <summary>Nedostupná síťová cesta nesmí zdržet zbytek knihovny.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private sealed record Field(string Label, string Text);
    private sealed record Topic(Guid Id, string Text, Field[] Fields);
    private sealed record Page(Guid Id, string Name, Topic[] Topics);
    private readonly record struct Stamp(long Length, DateTime Written);
    private sealed record Texts(Stamp Stamp, Page[] Pages);
    private sealed record Thumbnail(Stamp Stamp, Size Size, Bitmap Image) { public long Used { get; set; } }

    private readonly ConcurrentDictionary<string, Texts> texts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Thumbnail> thumbnails = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, long> unreachable = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim drawing = new(1);
    private readonly CancellationTokenSource closing = new();
    private long clock;

    private static Stamp? StampOf(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new(info.Length, info.LastWriteTimeUtc) : null;
    }

    /// <summary>Spustí čtení mimo UI a po uplynutí trpělivosti ho opustí; cestu pak chvíli nezkouší.</summary>
    private async Task<T> Read<T>(string path, Func<T> read, CancellationToken token)
    {
        if (unreachable.TryGetValue(path, out long until) && Environment.TickCount64 < until)
            throw new IOException("Soubor není dostupný.");
        try { return await Task.Run(read, token).WaitAsync(Patience, token).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            unreachable[path] = Environment.TickCount64 + (long)RetryAfter.TotalMilliseconds;
            throw new IOException("Soubor není dostupný.");
        }
    }

    public async Task<MapState> StateAsync(string path, CancellationToken token)
    {
        try { return await Read(path, () => StampOf(path) != null, token).ConfigureAwait(false) ? MapState.Available : MapState.Missing; }
        catch (Exception e) when (MapFile.Expected(e)) { return MapState.Missing; }
    }

    private static Page[] Extract(Map map) => map.Sheets.Select(s => new Page(s.SheetId, s.Name, s.Nodes.Select(n =>
    {
        var fields = new List<Field> { new("Podtitulek", n.Subtitle), new("Stav", n.Status), new("Poznámka", n.Note), new("Odkaz", n.Link) };
        fields.AddRange(n.Tags.Select(t => new Field("Štítek", t.Name)));
        fields.AddRange(n.Fields.Select(f => new Field(f.Name, f.FormatDisplay())));
        fields.AddRange(n.Fields.Select(f => new Field("Vlastní pole", f.Name)));
        return new Topic(n.Id, n.Text, fields.Where(f => f.Text.Length > 0).ToArray());
    }).ToArray())).ToArray();

    private Page[]? Pages(string path)
    {
        if (StampOf(path) is not { } stamp) return null;
        if (texts.TryGetValue(path, out var known) && known.Stamp == stamp) return known.Pages;
        var pages = Extract(MapFile.Read(path, out _).Map);
        texts[path] = new(stamp, pages);
        return pages;
    }

    /// <summary>
    /// Hledá v názvech, štítcích a obsahu map. Otevřené mapy bere z paměti včetně neuložených změn.
    /// Nálezy hlásí po mapách; chybná mapa se jen ohlásí a hledání pokračuje.
    /// </summary>
    public async Task SearchAsync(IReadOnlyList<LibraryEntry> entries, Func<LibraryEntry, string> resolve, string query,
        IReadOnlyDictionary<string, Map> open, Action<LibraryHit[]> found, Action<LibraryEntry, MapState> failed, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, closing.Token);
        int left = MaxHits;
        foreach (var entry in entries.OrderBy(e => e.Managed ? 0 : 1))
        {
            linked.Token.ThrowIfCancellationRequested();
            if (left <= 0) return;
            string path = resolve(entry);
            Page[]? pages = null;
            try
            {
                pages = open.TryGetValue(entry.Id, out var live) ? await Task.Run(() => Extract(live), linked.Token).ConfigureAwait(false)
                    : await Read(path, () => Pages(path), linked.Token).ConfigureAwait(false);
                if (pages == null) failed(entry, MapState.Missing);
            }
            catch (IOException) { failed(entry, MapState.Missing); }
            catch (Exception e) when (MapFile.Expected(e)) { failed(entry, MapState.Damaged); }
            var hits = Match(entry, pages ?? [], query).Take(left).ToArray();
            left -= hits.Length;
            if (hits.Length > 0) found(hits);
        }
    }

    private static IEnumerable<LibraryHit> Match(LibraryEntry entry, Page[] pages, string query)
    {
        bool Has(string text) => text.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        if (Has(entry.Name)) yield return new(entry.Id, null, null, entry.Name, "Název mapy");
        foreach (string tag in entry.Tags.Where(Has)) yield return new(entry.Id, null, null, entry.Name, $"Štítek mapy: {tag}");
        foreach (var page in pages)
        {
            if (Has(page.Name)) yield return new(entry.Id, page.Id, null, page.Name, "Název listu");
            foreach (var topic in page.Topics)
            {
                if (Has(topic.Text)) yield return new(entry.Id, page.Id, topic.Id, Line(topic.Text), page.Name);
                else if (topic.Fields.FirstOrDefault(f => Has(f.Text)) is { } field)
                    yield return new(entry.Id, page.Id, topic.Id, Line(topic.Text), $"{page.Name}  ·  {field.Label}: {Around(field.Text, query)}");
            }
        }
    }

    private static string Line(string text) => text.ReplaceLineEndings(" ").Trim();

    private static string Around(string text, string query)
    {
        text = Line(text);
        int at = Math.Max(0, text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase));
        int from = Math.Max(0, at - 24), to = Math.Min(text.Length, at + query.Length + 60);
        return (from > 0 ? "…" : "") + text[from..to] + (to < text.Length ? "…" : "");
    }

    /// <summary>Miniatura prvního listu. Kreslí se vždy jen jedna, aby velká knihovna nezahltila počítač.</summary>
    public async Task<(Bitmap? Image, MapState State)> ThumbnailAsync(string path, Size size, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, closing.Token);
        await drawing.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            var image = await Read(path, () => Draw(path, size), linked.Token).ConfigureAwait(false);
            return (image, image == null ? MapState.Missing : MapState.Available);
        }
        catch (IOException) { return (null, MapState.Missing); }
        catch (Exception e) when (MapFile.Expected(e)) { return (null, MapState.Damaged); }
        finally { drawing.Release(); }
    }

    private Bitmap? Draw(string path, Size size)
    {
        if (StampOf(path) is not { } stamp) return null;
        if (thumbnails.TryGetValue(path, out var known) && known.Stamp == stamp && known.Size == size)
        {
            known.Used = Interlocked.Increment(ref clock);
            return known.Image;
        }
        var image = Render(MapFile.Read(path, out _).Map, size);
        thumbnails[path] = new(stamp, size, image) { Used = Interlocked.Increment(ref clock) };
        // Vyřazené obrázky může ještě kreslit karta, proto je uvolní až GC.
        foreach (var old in thumbnails.OrderByDescending(t => t.Value.Used).Skip(MaxThumbnails).ToArray()) thumbnails.TryRemove(old);
        return image;
    }

    internal static Bitmap Render(Map map, Size size)
    {
        var sheet = map.OpenSheet(map.Sheets.First().SheetId);
        var scene = new Geometry(sheet);
        var bounds = SKRect.Inflate(scene.Bounds, 24, 24);
        float scale = Math.Min(2, Math.Min(size.Width / bounds.Width, size.Height / bounds.Height));
        var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(new(Point.Empty, size), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul),
                data.Scan0, data.Stride);
            surface.Canvas.Translate(size.Width / 2f - bounds.MidX * scale, size.Height / 2f - bounds.MidY * scale);
            surface.Canvas.Scale(scale);
            Renderer.Draw(surface.Canvas, sheet, scene, [], scale);
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    public void Dispose()
    {
        closing.Cancel();
        thumbnails.Clear();
        texts.Clear();
    }
}
