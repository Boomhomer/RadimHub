using System.Globalization;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>
/// media-index.json: what the originals contained when they were read last time on this computer. It only saves reading; it
/// proves nothing, it is not in Backup V2 and losing it costs one complete reading. A known hash is used only when
/// <list type="number">
/// <item>the folder, the path, the length, the time of the content, the time of any change of the file (ChangeTime) and the
/// identity of the file are exactly those that were read,</item>
/// <item>the drive is NTFS or ReFS. Others have coarse times (FAT32 two seconds) or no time of change, so there everything is read,</item>
/// <item>both times are at least <see cref="Window"/> older than the start of that reading, and neither a time nor the
/// reading itself lies in the future. A file changed at the moment of the reading could be changed once more in the same
/// step of the clock and look the same; the window is far above the step of NTFS (100 ns, in practice up to 16 ms) and
/// covers small corrections of the clock.</item>
/// </list>
/// What is left is a program that changes the content, keeps the length and puts back both times. The complete reading finds it.
/// </summary>
internal sealed class MediaIndex
{
    internal const string FileName = "media-index.json", Format = "radimnexus.archivist.media-index";
    internal const int Version = 1;
    internal static readonly TimeSpan Window = TimeSpan.FromSeconds(2);

    private sealed record Entry(FileFacts Facts, string Sha256, long ReadAt);
    private readonly string _path;
    private readonly MediaHooks _hooks;
    private readonly Dictionary<string, Dictionary<string, Entry>> _roots = new(StringComparer.OrdinalIgnoreCase);
    private bool _changed;

    internal MediaIndex(string moduleDirectory, MediaHooks hooks)
    {
        _path = Path.Combine(moduleDirectory, FileName);
        _hooks = hooks;
        try
        {
            using var file = new FileStream(FileHandle.ReadShared(_path), FileAccess.Read, 1 << 16);
            if (file.Length > StrictJson.MaxBytes) return;
            byte[] bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            var content = SealedJson.Read(bytes, Format, Version, "Index", "indexDamaged");
            foreach (var root in content["roots"]!.AsArray())
            {
                var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
                foreach (var item in root!["files"]!.AsArray())
                {
                    string[] parts = item!["facts"]!.GetValue<string>().Split(' ');
                    long Part(int i) => long.Parse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                    string sha = item["sha256"]!.GetValue<string>();
                    if (!MediaSnapshot.IsHash(sha)) throw new FormatException();
                    entries[item["path"]!.GetValue<string>()] = new(new((uint)Part(0), unchecked((ulong)Part(1)), Part(2), Part(3), Part(4)), sha, Part(5));
                }
                _roots[root["folder"]!.GetValue<string>()] = entries;
            }
        }
        // Any doubt means an empty index: everything is read again.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException or FormatException or OverflowException or InvalidOperationException or NullReferenceException or IndexOutOfRangeException or ArgumentException) { _roots.Clear(); }
    }

    internal string? Find(string root, string path, FileFacts facts)
    {
        if (!_roots.TryGetValue(root, out var files) || !files.TryGetValue(path, out var known) || known.Facts != facts || facts.Changed == 0) return null;
        long now = _hooks.UtcNow.ToFileTimeUtc(), newest = Math.Max(facts.Modified, facts.Changed);
        if (known.ReadAt > now || newest > now || newest + Window.Ticks >= known.ReadAt) return null;
        return MediaPlace.HasExactTimes(root, _hooks) ? known.Sha256 : null;
    }

    /// <param name="readAt">The moment before the file was opened for the reading.</param>
    internal void Remember(string root, string path, FileFacts facts, string sha, DateTime readAt)
    {
        if (!_roots.TryGetValue(root, out var files)) _roots[root] = files = new(StringComparer.Ordinal);
        files[path] = new(facts, sha, readAt.ToFileTimeUtc());
        _changed = true;
    }

    /// <summary>Drops what is no longer in the folder.</summary>
    internal void Keep(string root, IReadOnlySet<string> paths)
    {
        if (!_roots.TryGetValue(root, out var files)) return;
        foreach (string gone in files.Keys.Where(p => !paths.Contains(p)).ToArray()) { files.Remove(gone); _changed = true; }
    }

    /// <summary>An index that cannot be written costs only time.</summary>
    internal void Save()
    {
        if (!_changed) return;
        string staging = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            byte[] bytes = SealedJson.Write(new JsonObject
            {
                ["format"] = Format, ["version"] = Version,
                ["roots"] = new JsonArray([.. _roots.Select(r => (JsonNode)new JsonObject
                {
                    ["folder"] = r.Key,
                    ["files"] = new JsonArray([.. r.Value.Select(f => (JsonNode)new JsonObject
                    {
                        ["path"] = f.Key, ["sha256"] = f.Value.Sha256,
                        ["facts"] = string.Create(CultureInfo.InvariantCulture, $"{f.Value.Facts.Volume} {unchecked((long)f.Value.Facts.File)} {f.Value.Facts.Length} {f.Value.Facts.Modified} {f.Value.Facts.Changed} {f.Value.ReadAt}")
                    })])
                })])
            });
            GuardedReplace.EnsureFolder(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(staging, bytes);
            File.Move(staging, _path, overwrite: true);
            _changed = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { try { File.Delete(staging); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { } }
    }
}
