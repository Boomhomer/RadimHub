using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace RadimHub.Restore;

/// <summary>
/// Shared read-only guard for live local stores. Accepts only an absolute path on a fixed
/// local drive letter that is not a SUBST alias, and refuses reparse points or offline
/// entries on the document, its sidecars and every existing ancestor. Missing entries are
/// accepted and never created, so preview and export stay free of side effects.
/// </summary>
[SupportedOSPlatform("windows")]
public static class LocalStoragePath
{
    public static void Require(string filePath, params string[] sidecarSuffixes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!Path.IsPathFullyQualified(filePath) || filePath.StartsWith(@"\\", StringComparison.Ordinal) ||
            filePath.StartsWith(@"//", StringComparison.Ordinal))
            throw new IOException("Úložiště musí být na místním disku s písmenem jednotky.");
        string full = Path.GetFullPath(filePath);
        string root = Path.GetPathRoot(full)!;
        if (root.Length != 3 || !char.IsAsciiLetter(root[0]) || root[1] != ':' || root[2] != '\\')
            throw new IOException("Úložiště musí být na místním disku s písmenem jednotky.");
        if (new DriveInfo(root).DriveType != DriveType.Fixed)
            throw new IOException("Úložiště vyžaduje místní pevný disk.");
        if (IsSubstitute(root[..2]))
            throw new IOException("Úložiště je na přesměrované jednotce SUBST.");
        for (DirectoryInfo? directory = new(Path.GetDirectoryName(full)!); directory is not null; directory = directory.Parent)
            Refuse(directory.FullName);
        Refuse(full);
        foreach (string suffix in sidecarSuffixes) Refuse(full + suffix);
    }

    private static void Refuse(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new IOException("Úložiště má přesměrovanou nebo offline cestu.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private static bool IsSubstitute(string drive)
    {
        var buffer = new StringBuilder(1024);
        if (QueryDosDevice(drive, buffer, buffer.Capacity) == 0)
            throw new IOException("Cílovou jednotku nelze ověřit.");
        // SUBST maps a drive letter to a DOS path such as \??\C:\folder.
        return buffer.ToString().StartsWith(@"\??\", StringComparison.Ordinal);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string deviceName, StringBuilder targetPath, int max);
}
