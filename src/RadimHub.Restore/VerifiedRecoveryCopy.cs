using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.Restore;

/// <summary>A recovery copy held by the coordinator for the duration of a rollback.</summary>
[SupportedOSPlatform("windows")]
public sealed class VerifiedRecoveryCopy
{
    private readonly Stack<SafeFileHandle> _directories = new();
    private readonly FileStream _file;

    internal VerifiedRecoveryCopy(string path)
    {
        LocalStoragePath.Require(path);
        Path = path;
        var ancestors = new Stack<string>();
        for (var directory = new FileInfo(path).Directory; directory is not null; directory = directory.Parent)
            ancestors.Push(directory.FullName);
        try
        {
            foreach (string directory in ancestors)
                _directories.Push(Open(directory, directory: true));
            var file = Open(path, directory: false);
            try { _file = new(file, FileAccess.Read); }
            catch { file.Dispose(); throw; }
        }
        catch
        {
            CloseDirectories();
            throw;
        }
    }

    /// <summary>Stable path while verifying and restoring. A database consumer must open it read-only
    /// as a standalone snapshot without applying journals or sidecars.</summary>
    public string Path { get; }
    internal RadimHub.Backup.LocalBackupIdentity Identity =>
        RadimHub.Backup.LocalBackupFile.Identify(_file.SafeFileHandle, Path);

    /// <summary>Reads the bytes from the same handle used to verify the journal hash.</summary>
    public byte[] ReadAllBytes()
    {
        _file.Position = 0;
        byte[] bytes = new byte[checked((int)_file.Length)];
        _file.ReadExactly(bytes);
        return bytes;
    }

    internal string Hash()
    {
        _file.Position = 0;
        return Convert.ToHexString(SHA256.HashData(_file));
    }

    internal void Close()
    {
        _file.Dispose();
        CloseDirectories();
    }

    private void CloseDirectories()
    {
        while (_directories.TryPop(out var directory)) directory.Dispose();
    }

    private static SafeFileHandle Open(string path, bool directory)
    {
        const uint listDirectoryAndReadAttributes = 0x81, genericRead = 0x80000000;
        const uint backupSemantics = 0x02000000, openReparsePoint = 0x00200000, openExisting = 3;
        // Deny deletion on the leaf and its ancestors, and deny writes to the copy.
        var access = directory ? listDirectoryAndReadAttributes : genericRead;
        var share = directory ? FileShare.ReadWrite : FileShare.Read;
        var handle = CreateFileW(path, access, share, IntPtr.Zero, openExisting,
            openReparsePoint | (directory ? backupSemantics : 0), IntPtr.Zero);
        try
        {
            if (handle.IsInvalid)
                throw new IOException("Ochranný soubor nebo jeho složku nelze otevřít.", Marshal.GetHRForLastWin32Error());
            var attributes = File.GetAttributes(handle);
            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0 ||
                attributes.HasFlag(FileAttributes.Directory) != directory)
                throw new InvalidDataException("Neplatná cesta k ochranné kopii.");
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        IntPtr security, uint creation, uint flags, IntPtr template);
}
