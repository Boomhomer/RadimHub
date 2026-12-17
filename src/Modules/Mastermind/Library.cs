using System.Text.Json;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed record LibraryEntry(string Path, string Group, bool Favorite, DateTimeOffset Opened)
{
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    public override string ToString() => $"{(Favorite ? "★ " : "")}{Name}";
}

internal sealed record NamedTheme(string Name, MapTheme Theme);

internal sealed record Library(LibraryEntry[] Maps, NamedTheme[] Themes)
{
    private const int Limit = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { IgnoreReadOnlyProperties = true };

    public static Library Empty { get; } = new([], []);

    public IEnumerable<LibraryEntry> Find(string query) => Maps
        .Where(m => m.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase))
        .OrderByDescending(m => m.Favorite).ThenByDescending(m => m.Opened);

    public Library Remember(string path)
    {
        var existing = Maps.FirstOrDefault(e => e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return Change(existing with { Opened = DateTimeOffset.UtcNow });
        return this with { Maps = [.. Maps, new(path, "", false, DateTimeOffset.UtcNow)] };
    }

    public Library Change(LibraryEntry entry) => this with
    {
        Maps = Maps.Select(e => e.Path.Equals(entry.Path, StringComparison.OrdinalIgnoreCase) ? entry : e).ToArray()
    };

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
        library.Validate();
        return library;
    }

    private void Validate()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if (Maps == null || Themes == null || Maps.Any(m => m?.Path is not { Length: > 0 and <= 4096 }
            || !(ManagedMaps.ValidName(m.Path) || Path.IsPathFullyQualified(m.Path)
                && m.Path.EndsWith(".mmind", StringComparison.OrdinalIgnoreCase))
            || !paths.Add(m.Path) || m.Group is not { Length: <= 80 })
            || Themes.Any(t => t?.Name is not { Length: > 0 and <= 80 } || !names.Add(t.Name)
                || t.Theme is not { Valid: true }))
            throw new InvalidDataException("Neplatná knihovna map nebo motivů.");
    }

    public void Write(string path, string? staging = null, bool overwrite = true)
    {
        Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Options);
        if (bytes.Length > Limit) throw new InvalidDataException("Knihovna je příliš velká.");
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
            File.Move(temp, path, overwrite);
        }
        finally { output.Dispose(); File.Delete(temp); }
    }
}
