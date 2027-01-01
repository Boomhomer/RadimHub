using System.Text.Json;
using RadimHub.Storage;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>
/// How the notes are shown: the navigation panel, the board grid, the closed rows of the tree, the open page, the
/// checklists that show their finished items below the others (<see cref="DoneLast"/>) and the zoom of the boards in
/// percent, by the page; a page at 100 % is not listed.
/// </summary>
public sealed record MemoirLayout(bool Navigation = true, bool Grid = false, Guid? Page = null, Guid[]? Collapsed = null, Guid[]? DoneLast = null, Dictionary<Guid, int>? Zoom = null, Guid[]? RecentPages = null);

/// <summary>
/// memoir-layout.json next to the notes (MEM-EW): presentation only, never part of the notes or a backup. A missing or
/// damaged file means the default layout, a newer one is left alone; a failed write loses nothing but the layout.
/// </summary>
public sealed class MemoirLayoutStore(string directory, Func<IDisposable>? enterWriter = null)
{
    public const string FileName = "memoir-layout.json";
    private sealed record Model(int Schema, MemoirLayout? Layout);
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    private readonly DocumentFile _file = new(Path.Combine(directory, FileName));
    private DocumentRevision _revision;
    private bool _canSave;

    public MemoirLayout Load()
    {
        _canSave = false;
        try
        {
            DocumentSnapshot snapshot = _file.Read();
            _revision = snapshot.Revision;
            _canSave = true;
            if (snapshot.Bytes is not { } bytes) return new();
            Model? model = JsonSerializer.Deserialize<Model>(bytes, Options);
            _canSave = model is null or { Schema: <= 1 };
            return model is { Schema: 1, Layout: { } layout } ? layout : new();
        }
        catch (JsonException) { return new(); }
        catch (Exception error) when (IsStorage(error)) { return new(); }
    }

    public bool Save(MemoirLayout layout)
    {
        if (!_canSave) return false;
        try
        {
            using IDisposable? lease = enterWriter?.Invoke();
            _revision = _file.Write(_revision, JsonSerializer.SerializeToUtf8Bytes(new Model(1, layout), Options));
            return true;
        }
        catch (Exception error) when (IsStorage(error) || error is InvalidOperationException) { return false; }
    }

    private static bool IsStorage(Exception error) => error is IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
