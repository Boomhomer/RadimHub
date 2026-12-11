using System.ComponentModel;
using System.Runtime.InteropServices;

namespace BackupV2;

// A Windows test workspace under the caller's trusted checkout. The ZIP reader never supplies any path.
internal sealed class OwnedStage : IDisposable
{
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileIdentity> _renamedFiles = new(StringComparer.OrdinalIgnoreCase);
    public string DirectoryPath { get; }

    public OwnedStage(string root)
    {
        RejectReparseAncestors(root);
        DirectoryPath = Path.Combine(root, Guid.NewGuid().ToString("N"));
        if (!CreateDirectory(DirectoryPath, IntPtr.Zero))
            throw new IOException("Unable to create a new owned test directory.",
                new Win32Exception(Marshal.GetLastWin32Error()));
    }

    public FileStream Create(string name)
    {
        if (name.Length == 0 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.')
            || name is "." or "..")
            throw new ArgumentException("Expected a fixed test filename.", nameof(name));
        RejectReparseAncestors(DirectoryPath);
        var path = Path.Combine(DirectoryPath, name);
        if (_files.Contains(path))
            throw new IOException("Duplicate stage filename.");
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        _files.Add(path);
        return file;
    }

    internal FileStream CreateForRename(string name)
    {
        RejectReparseAncestors(DirectoryPath);
        var path = Path.Combine(DirectoryPath, name);
        var file = WindowsHandle.CreateForRename(path);
        try
        {
            _renamedFiles.Add(path, WindowsHandle.Inspect(file.SafeFileHandle, path));
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    // Called after the prototype moved its own file by handle into this test directory.
    internal void TrackPublishedFile(string name, FileIdentity identity) =>
        _renamedFiles.Add(Path.Combine(DirectoryPath, name), identity);

    public void Dispose()
    {
        RejectReparseAncestors(DirectoryPath);
        foreach (var (path, identity) in _renamedFiles)
        {
            if (File.Exists(path))
                WindowsHandle.DeleteOwned(path, identity);
        }
        foreach (var path in _files)
        {
            if (!File.Exists(path))
                continue;
            RejectReparseAncestors(path);
            File.Delete(path);
        }
        Directory.Delete(DirectoryPath);
    }

    public static void RejectReparseAncestors(string path)
    {
        for (string? part = Path.GetFullPath(path); part is not null; part = Path.GetDirectoryName(part))
        {
            if (File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Reparse point in test workspace.");
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectory(string path, IntPtr securityAttributes);
}
