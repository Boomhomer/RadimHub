using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RadimHub.Backup;

namespace RadimHub.Restore;

// Exists only while the exclusive gate and the private recovery parent are held.
[SupportedOSPlatform("windows")]
internal sealed class ClaimStaging(Action<bool> report) : IDisposable
{
    private readonly Stack<(string Path, LocalBackupIdentity Id, bool Directory)> _owned = [];
    internal bool Publishing { get; set; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateDirectoryW(string path, IntPtr security);

    internal static void CreateNewDirectory(string path)
    {
        if (!CreateDirectoryW(path, IntPtr.Zero))
            throw new IOException("Cannot reserve staging directory.", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
    }

    internal void Directory(string path)
    {
        RestoreGate.EnsurePrivateRoot(path, exclusive: true);
        _owned.Push((path, DiskTransaction.DirectoryId(path), true));
    }

    internal FileStream Create(string path)
    {
        var file = LocalBackupFile.CreateOwned(path);
        try { Track(path, LocalBackupFile.Identify(file.SafeFileHandle, path)); return file; }
        catch { file.Dispose(); throw; }
    }

    internal void Track(string path, LocalBackupIdentity id) => _owned.Push((path, id, false));

    public void Dispose()
    {
        if (Publishing) return;
        bool clean = true;
        while (_owned.TryPop(out var entry))
        {
            try
            {
                using var parent = new PrivateBackupDirectory(Path.GetDirectoryName(entry.Path)!);
                using var handle = LocalBackupFile.OpenForRename(entry.Path, entry.Directory);
                LocalBackupFile.DeleteOwned(handle, entry.Path, entry.Id, entry.Directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { clean = false; }
        }
        report(clean);
    }
}
