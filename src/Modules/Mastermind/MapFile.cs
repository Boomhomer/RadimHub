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
    internal const int CurrentVersion = 9;
    internal const int Limit = 16 * 1024 * 1024;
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

    private static void Local(string path, string extension = ".mmind")
    {
        if (path.Length < 4 || path.AsSpan(2).Contains(':') ||
            !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Vyberte místní soubor s příponou {extension}.");
        LocalStoragePath.Require(path);
    }

    internal static byte[] SerializeTemplateBytes(Map map)
    {
        map.Validate();
        var images = Images(map);
        var attachments = UniqueAttachments(map);
        var icons = UniqueIcons(map);
        byte[] bytes = Pack(map, images, attachments, icons, null);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var entry = zip.CreateEntry("map.json").Open()) entry.Write(bytes);
            foreach (var n in images)
            {
                using var image = zip.CreateEntry(ImagePath(n.Id), CompressionLevel.NoCompression).Open();
                image.Write(n.Picture!.Bytes);
            }
            foreach (var (sha, data) in attachments)
            {
                using var att = zip.CreateEntry(AttachmentPath(sha), CompressionLevel.NoCompression).Open();
                att.Write(data);
            }
            foreach (var (sha, data) in icons)
            {
                using var ic = zip.CreateEntry(IconPath(sha), CompressionLevel.NoCompression).Open();
                ic.Write(data);
            }
        }
        return ms.ToArray();
    }

    internal static MapFile ReadTemplate(string path)
    {
        Local(path, ".mmtemplate");
        using var file = File.OpenRead(path);
        return Read(file, recovery: false);
    }

    internal static void WriteTemplate(string path, Map map, string staging)
    {
        Local(path, ".mmtemplate");
        map.Validate();
        var images = Images(map);
        var attachments = UniqueAttachments(map);
        var icons = UniqueIcons(map);
        byte[] bytes = Pack(map, images, attachments, icons, null);
        string temp = Path.Combine(staging, $"{Guid.NewGuid():N}.tmp");
        LocalStoragePath.Require(temp);
        bool created = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    using (var entry = zip.CreateEntry("map.json").Open()) entry.Write(bytes);
                    foreach (var n in images)
                    {
                        using var image = zip.CreateEntry(ImagePath(n.Id), CompressionLevel.NoCompression).Open();
                        image.Write(n.Picture!.Bytes);
                    }
                    foreach (var (sha, data) in attachments)
                    {
                        using var att = zip.CreateEntry(AttachmentPath(sha), CompressionLevel.NoCompression).Open();
                        att.Write(data);
                    }
                    foreach (var (sha, data) in icons)
                    {
                        using var ic = zip.CreateEntry(IconPath(sha), CompressionLevel.NoCompression).Open();
                        ic.Write(data);
                    }
                }
                output.Flush(true);
            }
            File.Move(temp, path, true);
            created = false;
        }
        finally
        {
            if (created && File.Exists(temp)) File.Delete(temp);
        }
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

    private static byte[] ReadEntry(ZipArchiveEntry entry, long maxBytes = Limit)
    {
        if (entry.Length is <= 0 || entry.Length > maxBytes) throw new InvalidDataException("Neplatná velikost položky.");
        using var stream = entry.Open();
        byte[] bytes = new byte[entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Chybná velikost položky.");
        return bytes;
    }

    private static string ImagePath(Guid id) => $"images/{id:N}";
    private static string AttachmentPath(string sha256) => $"attachments/{sha256}";
    private static string IconPath(string sha256) => $"icons/{sha256}";

    private static bool IsSafeArchiveEntryName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.StartsWith('/') || name.Contains('\\') || name.Contains("..", StringComparison.Ordinal) || name.Contains(':'))
            return false;
        if (name == "map.json") return true;
        if (name.StartsWith("images/", StringComparison.Ordinal))
            return name.Length == 7 + 32 && Guid.TryParseExact(name.AsSpan(7), "N", out _);
        if (name.StartsWith("attachments/", StringComparison.Ordinal))
            return name.Length == 12 + 64 && AttachmentRules.IsValidSha256(name[12..]);
        if (name.StartsWith("icons/", StringComparison.Ordinal))
            return name.Length == 6 + 64 && AttachmentRules.IsValidSha256(name[6..]);
        return false;
    }

    private static bool HasV6NodeContent(Node n) =>
        n.GraphicIcon != null || n.LocalStyle != null || n.BranchStyle != null || n.InheritStyle;

    private static bool IsV7Structure(Structure s) =>
        s is Structure.Process or Structure.Matrix or Structure.Cycle or Structure.Network;

    private static bool IsV9Structure(Structure s) =>
        s is Structure.FamilyTree or Structure.Venn or Structure.Concentric or Structure.PieChart;

    private static bool HasV9NodeContent(Node n) =>
        !string.IsNullOrEmpty(n.BirthDate)
        || !string.IsNullOrEmpty(n.DeathDate)
        || n.PartnerId != null
        || n.WeightValue != null
        || (n.BranchLayout is { } bl && IsV9Structure(bl));

    private static bool HasV9SheetContent(Sheet s) =>
        IsV9Structure(s.Layout) || s.Nodes.Any(HasV9NodeContent);

    private static bool HasV7IncomingContent(Node n) =>
        !string.IsNullOrEmpty(n.IncomingLabel)
        || n.IncomingRoute != null
        || n.IncomingStartSide != AnchorSide.Auto
        || n.IncomingEndSide != AnchorSide.Auto
        || n.IncomingBendOffset != 0f
        || n.IncomingLabelOffset != default
        || n.IncomingColor != null
        || n.IncomingStroke != null
        || n.IncomingArrows != null;

    private static bool HasV7SheetContent(Sheet s) =>
        IsV7Structure(s.Layout)
        || s.Direction != ProcessDirection.TopDown
        || s.AxisLabels is { Length: > 0 }
        || s.Nodes.Any(n =>
            NodeShapes.IsV7Shape(n.Style.Shape)
            || (n.LocalStyle?.Shape is { } ls && NodeShapes.IsV7Shape(ls))
            || (n.BranchStyle?.Shape is { } bs && NodeShapes.IsV7Shape(bs))
            || (n.BranchLayout is { } bl && IsV7Structure(bl))
            || HasV7IncomingContent(n))
        || s.Relations.Any(r => !ConnectorGeometry.IsDefaultLegacyRelation(r))
        || s.Graphics.Any(g => NodeShapes.IsV7Shape(g.Style.Shape))
        || (s.StyleRules?.Levels.Any(l => l.Style.Shape is { } sh && NodeShapes.IsV7Shape(sh)) == true);

    public static MapFile Read(string path, out Source source, bool recovery = false)
    {
        Local(path);
        using var file = File.OpenRead(path);
        source = new(path, Hash(file));
        file.Position = 0;
        return Read(file, recovery);
    }

    internal static MapFile Read(Stream file, bool recovery = false)
    {
        if (file.Length > Limit) throw new InvalidDataException("Soubor je příliš velký.");
        using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        long remaining = Limit;
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        foreach (var item in zip.Entries)
        {
            if (!IsSafeArchiveEntryName(item.FullName)
                || item.Length <= 0 || item.Length > remaining || (remaining -= item.Length) < 0
                || !entries.TryAdd(item.FullName, item))
                throw new InvalidDataException("Nepovolená, příliš velká nebo duplicitní položka.");
        }
        if (!entries.Remove("map.json", out var entry)) throw new InvalidDataException("Chybí map.json.");
        byte[] bytes = ReadEntry(entry);
        var doc = JsonSerializer.Deserialize<MapFile>(bytes, Options);
        if (doc is not { Version: 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9, Map: not null } || doc.Original != null &&
            (!recovery || doc.Original.Path is null || doc.Original.Revision is not { Length: 64 }))
            throw new InvalidDataException("Neplatná nebo nepodporovaná verze mapy.");
        doc.Map.Validate(loading: true);
        if (doc.Version < 5 && (doc.Map.Sheets.SelectMany(s => s.Nodes).Any(NodeContentRules.HasV5NodeContent)
            || doc.Map.Sheets.Any(s => s.ViewMode != ViewMode.Standard)
            || entries.Keys.Any(k => k.StartsWith("attachments/", StringComparison.Ordinal))))
            throw new InvalidDataException("Starší verze schématu nesmí obsahovat pole nebo přílohy v5.");
        if (doc.Version < 6 && (doc.Map.Sheets.SelectMany(s => s.Nodes).Any(HasV6NodeContent)
            || doc.Map.Sheets.Any(s => s.StyleRules != null)
            || entries.Keys.Any(k => k.StartsWith("icons/", StringComparison.Ordinal))))
            throw new InvalidDataException("Starší verze schématu nesmí obsahovat grafické ikony nebo styly v6.");
        if (doc.Version < 7 && doc.Map.Sheets.Any(HasV7SheetContent))
            throw new InvalidDataException("Starší verze schématu nesmí obsahovat diagramy, tvary ani vedení spojnic v7.");
        if (doc.Version < 9 && doc.Map.Sheets.Any(HasV9SheetContent))
            throw new InvalidDataException("Starší verze schématu nesmí obsahovat diagramy ani pole v9.");
        var attachmentBlobs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var iconBlobs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long totalUniqueAttachmentBytes = 0;
        Node[] Hydrate(Node[] nodes) => nodes.Select(n =>
        {
            var current = n;
            if (current.HasPicture)
            {
                if (doc.Version == 1 || !entries.Remove(ImagePath(current.Id), out var image))
                    throw new InvalidDataException("Chybí vložený obrázek.");
                byte[] picBytes = ReadEntry(image);
                if (doc.Version < 8 && SafeSvg.LooksLikeSvg(picBytes))
                    throw new InvalidDataException("Starší verze schématu nesmí obsahovat vektorové SVG obrázky v8.");
                current = current with { Picture = Picture.Load(picBytes) };
            }
            if (current.GraphicIcon?.Custom is { } customIcon)
            {
                if (!iconBlobs.TryGetValue(customIcon.Sha256, out var iconBytes))
                {
                    if (!entries.Remove(IconPath(customIcon.Sha256), out var iconEntry))
                        throw new InvalidDataException("Chybí vložená vlastní ikona.");
                    if (iconEntry.Length > CustomIconRef.MaxBytes)
                        throw new InvalidDataException("Vlastní ikona překračuje povolenou velikost.");
                    iconBytes = ReadEntry(iconEntry, CustomIconRef.MaxBytes);
                    if (doc.Version < 8 && SafeSvg.LooksLikeSvg(iconBytes))
                        throw new InvalidDataException("Starší verze schématu nesmí obsahovat vlastní SVG ikony v8.");
                    var validated = IconLibrary.LoadAndValidateIcon(iconBytes, customIcon.Name);
                    if (validated.Sha256 != customIcon.Sha256 || validated.Width != customIcon.Width || validated.Height != customIcon.Height)
                        throw new InvalidDataException("Poškozená nebo nekonzistentní vlastní ikona.");
                    iconBlobs[customIcon.Sha256] = iconBytes;
                }
                current = current with { GraphicIcon = current.GraphicIcon with { Custom = customIcon with { Bytes = iconBytes } } };
            }
            if (current.Attachments.Length > 0)
            {
                var hydratedAtts = new AttachmentRef[current.Attachments.Length];
                for (int i = 0; i < current.Attachments.Length; i++)
                {
                    var att = current.Attachments[i];
                    if (!attachmentBlobs.TryGetValue(att.Sha256, out var blob))
                    {
                        if (!entries.Remove(AttachmentPath(att.Sha256), out var attEntry))
                            throw new InvalidDataException("Chybí vložená příloha.");
                        if (attEntry.Length != att.Size || attEntry.Length > AttachmentRef.MaxSingleBytes)
                            throw new InvalidDataException("Neplatná velikost vložené přílohy.");
                        if ((totalUniqueAttachmentBytes += attEntry.Length) > AttachmentRef.MaxTotalUniqueBytes)
                            throw new InvalidDataException("Součet příloh překračuje povolený limit.");
                        blob = ReadEntry(attEntry, AttachmentRef.MaxSingleBytes);
                        if (AttachmentRules.ComputeSha256(blob) != att.Sha256)
                            throw new InvalidDataException("Poškozená vložená příloha (nesouhlasí SHA-256).");
                        attachmentBlobs[att.Sha256] = blob;
                    }
                    else if (blob.Length != att.Size)
                    {
                        throw new InvalidDataException("Nekonzistentní velikost sdílené přílohy.");
                    }
                    hydratedAtts[i] = att with { Bytes = blob };
                }
                current = current with { Attachments = hydratedAtts };
            }
            return current;
        }).ToArray();
        var map = doc.Map with { Nodes = Hydrate(doc.Map.Nodes),
            Others = doc.Map.Others.Select(s => s with { Nodes = Hydrate(s.Nodes) }).ToArray() };
        if (entries.Count > 0) throw new InvalidDataException("Nepovolená položka archivu.");
        return doc with { Map = map };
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

    private static byte[] Pack(Map map, Node[] images, (string Sha256, byte[] Bytes)[] attachments, (string Sha256, byte[] Bytes)[] icons, Source? original)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new MapFile(CurrentVersion, map, original), Options);
        long total = bytes.Length + images.Sum(n => (long)n.Picture!.Bytes.Length)
            + attachments.Sum(a => (long)a.Bytes.Length)
            + icons.Sum(i => (long)i.Bytes.Length);
        if (total > Limit) throw new InvalidDataException("Dokument překračuje 16 MiB.");
        return bytes;
    }

    private static Node[] Images(Map map) => map.Sheets.SelectMany(s => s.Nodes).Where(n => n.HasPicture).ToArray();

    private static (string Sha256, byte[] Bytes)[] UniqueAttachments(Map map)
    {
        var seen = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var att in map.Sheets.SelectMany(s => s.Nodes).SelectMany(n => n.Attachments))
        {
            if (att.Bytes == null) throw new InvalidDataException("Chybí binární data přílohy.");
            seen.TryAdd(att.Sha256, att.Bytes);
        }
        return seen.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)).ToArray();
    }

    private static (string Sha256, byte[] Bytes)[] UniqueIcons(Map map)
    {
        var seen = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var n in map.Sheets.SelectMany(s => s.Nodes))
        {
            if (n.GraphicIcon?.Custom is { } custom)
            {
                if (custom.Bytes == null) throw new InvalidDataException("Chybí binární data vlastní ikony.");
                seen.TryAdd(custom.Sha256, custom.Bytes);
            }
        }
        return seen.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)).ToArray();
    }

    internal static byte[] ClipboardBytes(Map map)
    {
        map.Validate();
        var images = Images(map);
        var attachments = UniqueAttachments(map);
        var icons = UniqueIcons(map);
        byte[] json = Pack(map, images, attachments, icons, null);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            using (var entry = zip.CreateEntry("map.json").Open()) entry.Write(json);
            foreach (var node in images)
            {
                using var image = zip.CreateEntry(ImagePath(node.Id), CompressionLevel.NoCompression).Open();
                image.Write(node.Picture!.Bytes);
            }
            foreach (var (sha, data) in attachments)
            {
                using var att = zip.CreateEntry(AttachmentPath(sha), CompressionLevel.NoCompression).Open();
                att.Write(data);
            }
            foreach (var (sha, data) in icons)
            {
                using var ic = zip.CreateEntry(IconPath(sha), CompressionLevel.NoCompression).Open();
                ic.Write(data);
            }
        }
        if (buffer.Length > Limit) throw new InvalidDataException("Obsah schránky je příliš velký.");
        return buffer.ToArray();
    }

    public static void CheckContentSize(Map map, Source? original) => Pack(map, Images(map), UniqueAttachments(map), UniqueIcons(map), original);

    public static Source Write(string path, Map map, string? expected, Source? original = null, string? staging = null)
    {
        Local(path);
        map.Validate();
        var images = Images(map);
        var attachments = UniqueAttachments(map);
        var icons = UniqueIcons(map);
        byte[] bytes = Pack(map, images, attachments, icons, original);
        string temp = Path.Combine(staging ?? Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        LocalStoragePath.Require(temp);
        bool created = false;
        try
        {
            string revision;
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    using (var entry = zip.CreateEntry("map.json").Open()) entry.Write(bytes);
                    foreach (var n in images)
                    {
                        using var image = zip.CreateEntry(ImagePath(n.Id), CompressionLevel.NoCompression).Open();
                        image.Write(n.Picture!.Bytes);
                    }
                    foreach (var (sha, data) in attachments)
                    {
                        using var att = zip.CreateEntry(AttachmentPath(sha), CompressionLevel.NoCompression).Open();
                        att.Write(data);
                    }
                    foreach (var (sha, data) in icons)
                    {
                        using var ic = zip.CreateEntry(IconPath(sha), CompressionLevel.NoCompression).Open();
                        ic.Write(data);
                    }
                }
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
