using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The current record and the selected ones, always by ID. The selection lives inside the shown result: another order or page
/// keeps it, a filter drops what it hides, so nothing can later be done to a record that the user does not see in the result.
/// </summary>
internal sealed class GallerySelection
{
    private readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _at = new(StringComparer.Ordinal);
    private string? _anchor;

    public IReadOnlyList<CatalogEntry> Results { get; private set; } = [];
    /// <summary>The record of the detail and of the keyboard; null only when the result is empty.</summary>
    public string? Current { get; private set; }
    public int Count => _selected.Count;
    public bool Contains(string id) => _selected.Contains(id);
    public int IndexOf(string? id) => id != null && _at.TryGetValue(id, out int at) ? at : -1;
    /// <summary>In the order of the result.</summary>
    public IReadOnlyList<string> Ids => [.. Results.Where(e => _selected.Contains(e.Id)).Select(e => e.Id)];

    /// <summary>Another result. When the current record is gone, its nearest surviving neighbour takes over.</summary>
    public void Show(IReadOnlyList<CatalogEntry> results)
    {
        var before = Results;
        int old = IndexOf(Current);
        Results = results;
        _at.Clear();
        for (int i = 0; i < results.Count; i++) _at.Add(results[i].Id, i);
        _selected.RemoveWhere(id => !_at.ContainsKey(id));
        if (_anchor != null && !_at.ContainsKey(_anchor)) _anchor = null;
        if (IndexOf(Current) >= 0) return;
        Current = old < 0 ? null : before.Skip(old).Concat(before.Take(old).Reverse()).Select(e => e.Id).FirstOrDefault(_at.ContainsKey);
        Current ??= results.Count > 0 ? results[0].Id : null;
    }

    /// <summary>A click or a key: alone it selects one record, toggling adds or removes it, a range goes from the last picked record over all pages.</summary>
    public void Pick(string id, bool toggle = false, bool range = false)
    {
        if (IndexOf(id) < 0) return;
        if (range && (_anchor ?? Current) is { } from && IndexOf(from) >= 0)
        {
            if (!toggle) _selected.Clear();
            int a = IndexOf(from), b = IndexOf(id);
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) _selected.Add(Results[i].Id);
            _anchor = from;
        }
        else
        {
            if (!toggle) { _selected.Clear(); _selected.Add(id); }
            else if (!_selected.Remove(id)) _selected.Add(id);
            _anchor = id;
        }
        Current = id;
    }

    /// <summary>Makes a record current and leaves the selection alone.</summary>
    public void Go(string? id) { if (IndexOf(id) >= 0) Current = id; }
    public void Select(IEnumerable<string> ids) { foreach (string id in ids) if (IndexOf(id) >= 0) _selected.Add(id); }
    public void SelectAll() { foreach (var entry in Results) _selected.Add(entry.Id); }
    public void Clear() { _selected.Clear(); _anchor = null; }
    public void Reset() { Clear(); Current = null; Results = []; _at.Clear(); }
}
