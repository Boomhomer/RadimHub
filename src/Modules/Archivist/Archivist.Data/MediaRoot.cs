using Microsoft.Win32.SafeHandles;
using RadimHub.Restore;

namespace RadimHub.Archivist;

/// <summary>A path that will not be used. The reason is a stable code; the path itself is not repeated.</summary>
public sealed class PathRefusedException(string reason) : IOException("Cesta byla odmítnuta: " + reason) { public string Reason { get; } = reason; }

/// <summary>
/// Read-only access below one folder chosen by the user. Every folder on the way is opened without following links and held
/// open without delete sharing until the file itself is open, so a checked folder cannot be renamed or exchanged for a link
/// in between. The opened file is then compared with the expected path by its handle, not by its name.
/// </summary>
public sealed class MediaRoot : IDisposable
{
    private readonly SafeFileHandle _root;

    private MediaRoot(string path, SafeFileHandle root) { FullPath = path; _root = root; }
    public string FullPath { get; }

    /// <summary>Only a folder on a local fixed drive with no link in any ancestor; anything else is refused.</summary>
    public static MediaRoot Open(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        try { LocalStoragePath.Require(Path.Combine(full, "x")); } catch (IOException) { throw new PathRefusedException("root"); }
        return new(full, FileHandle.Folder(full));
    }

    public void Dispose() => _root.Dispose();

    public FileStream OpenRead(string relative)
    {
        if (RelativePath.Refusal(relative, out var segments) is { } refusal) throw new PathRefusedException(refusal);
        var held = new List<SafeFileHandle>();
        try
        {
            string current = FullPath;
            foreach (string part in segments[..^1]) held.Add(FileHandle.Folder(current = Path.Join(current, part)));
            return new FileStream(FileHandle.Read(Path.Join(current, segments[^1])), FileAccess.Read, 1 << 17);
        }
        finally { foreach (var handle in held) handle.Dispose(); }
    }
}
