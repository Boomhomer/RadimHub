using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-150 (Continuous Gallery Viewer): immutable snapshot of the active filtered and sorted record sequence
/// (catalogue, collection, or Wishlist/Hledám) from which the viewer was opened. Navigation never wraps around,
/// never jumps outside the captured context, and never mutates catalogue data, filters, or sort order.
/// </summary>
internal sealed class GalleryViewerContext
{
    private readonly CatalogEntry[] _records;

    public GalleryViewerContext(IReadOnlyList<CatalogEntry> records, int startIndex)
    {
        if (records.Count == 0) throw new ArgumentException("Kontext prohlížeče musí obsahovat alespoň jeden záznam.", nameof(records));
        _records = [.. records];
        Index = Math.Clamp(startIndex, 0, _records.Length - 1);
    }

    public static GalleryViewerContext FromSelection(IReadOnlyList<CatalogEntry> results, CatalogEntry fallback)
    {
        for (int i = 0; i < results.Count; i++)
            if (string.Equals(results[i].Id, fallback.Id, StringComparison.Ordinal))
                return new GalleryViewerContext(results, i);
        return new GalleryViewerContext([fallback], 0);
    }

    public IReadOnlyList<CatalogEntry> Records => _records;
    public int Index { get; private set; }
    public int Count => _records.Length;
    public CatalogEntry Current => _records[Index];
    public bool CanPrevious => Index > 0;
    public bool CanNext => Index + 1 < _records.Length;
    public string PositionText => $"{Index + 1} / {_records.Length}";
    public string CurrentTitle => CatalogText.Title(Current.Item);

    public CatalogEntry? Peek(int offset)
    {
        int at = Index + offset;
        return at >= 0 && at < _records.Length ? _records[at] : null;
    }

    public bool Move(int delta)
    {
        if (delta == 0) return false;
        int next = Index + delta;
        if (next < 0 || next >= _records.Length) return false;
        Index = next;
        return true;
    }
}
