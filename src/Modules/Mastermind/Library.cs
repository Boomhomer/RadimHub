using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal enum EntryState { Active, Archived, Trashed }

/// <summary>
/// Mapa v knihovně. Id se nemění s názvem, skupinou ani stavem. Group je název skupiny GroupId;
/// samotný název bez GroupId má jen katalog z verze 0.6.2 a starší.
/// </summary>
internal sealed record LibraryEntry(string Path, string Group, bool Favorite, DateTimeOffset Opened)
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string? GroupId { get; init; }
    public string[] Tags { get; init; } = [];
    public EntryState State { get; init; }

    public string Name => Title.Length > 0 ? Title : System.IO.Path.GetFileNameWithoutExtension(Path);
    [JsonIgnore]
    public bool Managed => ManagedMaps.ValidName(Path);
    public override string ToString() => $"{(Favorite ? "★ " : "")}{Name}";
}

internal sealed record NamedTheme(string Name, MapTheme Theme);

internal sealed record LibraryTemplateEntry(string Id, string Name, string Category, string FileName, DateTimeOffset Created)
{
    [JsonIgnore]
    public bool Valid => !string.IsNullOrWhiteSpace(Id) && Id.Length == 32 && Guid.TryParseExact(Id, "N", out _)
        && !string.IsNullOrWhiteSpace(Name) && Name.Length <= 80 && !Name.Any(char.IsControl)
        && Category is { Length: <= 48 } && !Category.Any(char.IsControl)
        && ManagedMaps.ValidTemplateName(FileName);
}

/// <summary>
/// Katalog map. Schéma 2 (0.7.0) ukládá mapy pod klíčem Entries místo Maps: starší verze takový katalog odmítne,
/// místo aby při prvním zápisu tiše zahodila skupiny, štítky, archiv a koš.
/// </summary>
internal sealed partial record Library([property: JsonPropertyName("Entries")] LibraryEntry[] Maps, NamedTheme[] Themes)
{
    private const int Limit = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { IgnoreReadOnlyProperties = true };

    public int Schema { get; init; } = 1;
    [JsonPropertyName("Maps"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LibraryEntry[]? LegacyMaps { get; init; }
    public LibraryGroup[] Groups { get; init; } = [];
    public string[] FavoriteIcons { get; init; } = [];
    public LibraryIconEntry[] CustomIcons { get; init; } = [];
    public BranchPalette[] Palettes { get; init; } = [];
    public StylePreset[] Presets { get; init; } = [];
    public LibraryTemplateEntry[] Templates { get; init; } = [];

    public static Library Empty { get; } = new([], []);

    /// <summary>Aktivní mapy podle názvu nebo štítku; archiv a koš sem nepatří.</summary>
    public IEnumerable<LibraryEntry> Find(string query, EntryState state = EntryState.Active) => Maps
        .Where(m => m.State == state && (m.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || m.Tags.Any(t => t.Contains(query, StringComparison.CurrentCultureIgnoreCase))))
        .OrderByDescending(m => m.Favorite).ThenByDescending(m => m.Opened);

    public Library Remember(string path)
    {
        var existing = Maps.FirstOrDefault(e => e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return Change(existing with { Opened = DateTimeOffset.UtcNow });
        return this with { Maps = [.. Maps, new(path, "", false, DateTimeOffset.UtcNow) { Id = NewId() }] };
    }

    public Library Change(LibraryEntry entry) => this with
    {
        Maps = Maps.Select(e => e.Path.Equals(entry.Path, StringComparison.OrdinalIgnoreCase) ? entry : e).ToArray()
    };

    public Library ToggleFavoriteIcon(string key)
    {
        var list = (FavoriteIcons ?? []).ToList();
        int idx = list.FindIndex(k => string.Equals(k, key, StringComparison.Ordinal));
        if (idx >= 0) list.RemoveAt(idx);
        else if (list.Count < 128) list.Add(key);
        return this with { FavoriteIcons = list.ToArray() };
    }

    public bool IsFavoriteIcon(string key) =>
        (FavoriteIcons ?? []).Any(k => string.Equals(k, key, StringComparison.Ordinal));

    public static Library Read(string path)
    {
        LocalStoragePath.Require(path);
        try
        {
            using var input = File.OpenRead(path);
            return Read(input);
        }
        catch (FileNotFoundException) { return Empty; }
        catch (DirectoryNotFoundException) { return Empty; }
    }

    internal static Library Read(Stream input)
    {
        if (input.Length > Limit) throw new InvalidDataException("Knihovna je příliš velká.");
        var library = JsonSerializer.Deserialize<Library>(input, Options)
            ?? throw new InvalidDataException("Knihovna je prázdná.");
        library = library with
        {
            FavoriteIcons = library.FavoriteIcons ?? [],
            CustomIcons = library.CustomIcons ?? [],
            Palettes = library.Palettes ?? [],
            Presets = library.Presets ?? [],
            Templates = library.Templates ?? []
        };
        library = library.Upgraded();
        library.Validate();
        return library;
    }

    private void Validate()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if (Maps == null || Themes == null)
            throw new InvalidDataException("Neplatná knihovna map nebo motivů.");
        if (Maps.Any(m => m?.Path is not { Length: > 0 and <= 4096 }
            || !(ManagedMaps.ValidName(m.Path) || Path.IsPathFullyQualified(m.Path)
                && m.Path.EndsWith(".mmind", StringComparison.OrdinalIgnoreCase))
            || !paths.Add(m.Path) || m.Group is not { Length: <= 80 })
            || Themes.Any(t => t?.Name is not { Length: > 0 and <= 80 } || !names.Add(t.Name)
                || t.Theme is not { Valid: true }))
            throw new InvalidDataException("Neplatná knihovna map nebo motivů.");
        ValidateDocuments();

        if ((FavoriteIcons?.Length ?? 0) > 128
            || (FavoriteIcons ?? []).Any(k => string.IsNullOrWhiteSpace(k) || k.Length > 96 || k.Any(char.IsControl)))
            throw new InvalidDataException("Neplatné oblíbené ikony v knihovně.");

        var iconShas = new HashSet<string>(StringComparer.Ordinal);
        if ((CustomIcons?.Length ?? 0) > ManagedMaps.IconLimit
            || (CustomIcons ?? []).Any(i => i is not { Valid: true } || !iconShas.Add(i.Sha256)))
            throw new InvalidDataException("Neplatné vlastní ikony v knihovně.");

        var paletteNames = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if ((Palettes?.Length ?? 0) > 64
            || (Palettes ?? []).Any(p => p is not { Valid: true } || !paletteNames.Add(p.Name)))
            throw new InvalidDataException("Neplatné palety v knihovně.");

        var presetNames = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if ((Presets?.Length ?? 0) > 64
            || (Presets ?? []).Any(p => p is not { Valid: true } || !presetNames.Add(p.Name)))
            throw new InvalidDataException("Neplatné presety v knihovně.");

        var tplFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if ((Templates?.Length ?? 0) > ManagedMaps.TemplateLimit
            || (Templates ?? []).Any(t => t is not { Valid: true } || !tplFiles.Add(t.FileName)))
            throw new InvalidDataException("Neplatné šablony v knihovně.");
    }

    internal byte[] SerializeValidatedBytes()
    {
        var current = Upgraded();
        current.Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(current, Options);
        if (bytes.Length > Limit) throw new InvalidDataException("Knihovna je příliš velká.");
        return bytes;
    }

    internal static void MoveWithRetry(string source, string destination, bool overwrite, int maxAttempts = 6, int initialDelayMs = 25)
    {
        int delay = initialDelayMs;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(source, destination, overwrite);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && IsTransientFileAccess(ex))
            {
                Thread.Sleep(delay);
                delay = Math.Min(delay * 2, 200);
            }
        }
    }

    private static bool IsTransientFileAccess(Exception ex) => ex is UnauthorizedAccessException
        || (ex is IOException io && (io.HResult == unchecked((int)0x80070020)
            || io.HResult == unchecked((int)0x80070021)
            || io.HResult == unchecked((int)0x80070005)));

    public void Write(string path, string? staging = null, bool overwrite = true)
    {
        var bytes = SerializeValidatedBytes();
        LocalStoragePath.Require(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = Path.Combine(staging ?? Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        LocalStoragePath.Require(temp);
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            output.Write(bytes);
            output.Flush(true);
            output.Dispose();
            MoveWithRetry(temp, path, overwrite);
        }
        finally { output.Dispose(); if (File.Exists(temp)) File.Delete(temp); }
    }
}
