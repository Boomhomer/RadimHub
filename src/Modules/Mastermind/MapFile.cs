using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed record Source(string Path, string Revision)
{
    public bool Conflicts()
    {
        try { return MapFile.Revision(Path) != Revision; }
        catch (Exception e) when (MapFile.Expected(e)) { return true; }
    }
}

internal sealed record MapFile(int Version, Map Map, Source? Original)
{
    private const int Limit = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 12
    };

    public static bool Expected(Exception e) => e is IOException or InvalidDataException
        or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException;

    private static void Local(string path)
    {
        if (path.Length < 4 || path.AsSpan(2).Contains(':') ||
            !path.EndsWith(".mmind", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Vyberte místní soubor s příponou .mmind.");
        LocalStoragePath.Require(path);
    }

    private static string Hash(Stream stream)
    {
        if (stream.Length > Limit) throw new InvalidDataException("Soubor je příliš velký.");
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static string? Revision(string path)
    {
        Local(path);
        try { using var file = File.OpenRead(path); return Hash(file); }
        catch (FileNotFoundException) { return null; }
    }

    public static MapFile Read(string path, out Source source, bool recovery = false)
    {
        Local(path);
        using var file = File.OpenRead(path);
        source = new(path, Hash(file));
        file.Position = 0;
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        if (zip.Entries.Count != 1 || zip.Entries[0] is not { FullName: "map.json", Length: > 0 and <= Limit } entry)
            throw new InvalidDataException("Očekáván jediný soubor map.json do 16 MiB.");
        using var stream = entry.Open();
        byte[] bytes = new byte[entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Chybná velikost položky.");
        var doc = JsonSerializer.Deserialize<MapFile>(bytes, Options);
        if (doc is not { Version: 1, Map: not null } || doc.Original != null &&
            (!recovery || doc.Original.Path is null || doc.Original.Revision is not { Length: 64 }))
            throw new InvalidDataException("Neplatná nebo nepodporovaná verze mapy.");
        doc.Map.Validate();
        return doc;
    }

    // FileShare.Delete permits another atomic replacement even while we hold the verified handle.
    // Validate the file actually displaced and never discard an unexpected revision.
    internal static void Exchange(string temp, string path, string expected, string revision)
    {
        string displaced = temp + ".mmind";
        File.Replace(temp, path, displaced);
        try
        {
            if (Revision(displaced) == expected)
            {
                File.Delete(displaced);
                return;
            }
            if (Revision(path) == revision)
            {
                string rollback = temp + ".rollback.mmind";
                File.Replace(displaced, path, rollback);
                if (Revision(rollback) == revision) File.Delete(rollback);
                else throw new IOException($"Další souběžná verze je v {rollback}.");
            }
        }
        catch (Exception e) when (Expected(e))
        {
            throw new IOException($"Nelze ověřit výměnu souboru. Zkontrolujte {displaced}. {e.Message}", e);
        }
        throw new IOException(File.Exists(displaced)
            ? $"Souběžná změna byla zachována v {displaced}."
            : "Dokument se během uložení změnil. Původní změna byla vrácena. Použijte Uložit jako.");
    }

    public static Source Write(string path, Map map, string? expected, Source? original = null)
    {
        Local(path);
        map.Validate();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new MapFile(1, map, original), Options);
        if (bytes.Length > Limit) throw new InvalidDataException("Dokument překračuje 16 MiB.");
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            string revision;
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
                using (var entry = zip.CreateEntry("map.json").Open())
                    entry.Write(bytes);
                output.Flush(true);
                output.Position = 0;
                revision = Hash(output);
            }
            Local(path);
            if (expected is null) File.Move(temp, path);
            else
            {
                using var previous = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (Hash(previous) != expected)
                    throw new IOException("Dokument byl změněn mimo editor. Použijte Uložit jako.");
                Exchange(temp, path, expected, revision);
            }
            created = false;
            return new(path, revision);
        }
        finally
        {
            if (created) File.Delete(temp);
        }
    }
}
