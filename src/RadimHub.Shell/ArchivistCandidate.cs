#if ARCHIVIST_CANDIDATE
using System.Reflection;
using RadimHub.Core;
using RadimHub.Restore;

// WindowsFormsApplicationBase uses the assembly GUID to route activations.
[assembly: System.Runtime.InteropServices.Guid("c41f7a9e-2b86-4d53-9e10-7f3ad5c8206b")]

namespace RadimHub.Shell;

internal static class ArchivistCandidate
{
    /// <summary>Appended to the root for the second, independent profile of the candidate: the one a backup is restored into.</summary>
    private const string RestoreProfile = "-obnova";

    private static FileStream? _lease;

    internal static bool Configure()
    {
        var root = Path.GetFullPath(typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "ArchivistCandidateRoot").Value!);
        if (!string.Equals(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "data")), root, StringComparison.OrdinalIgnoreCase)) return false;
        string? wanted = Environment.GetEnvironmentVariable("RADIMHUB_AR07A_ROOT");
        if (string.Equals(wanted, root + RestoreProfile, StringComparison.OrdinalIgnoreCase)) root += RestoreProfile;
        else if (!string.Equals(wanted, root, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            LocalStoragePath.Require(Path.Combine(root, ".candidate.lock"));
            AppContext.SetData(Program.IsolatedDataRoot, new HubPaths(root));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static bool Lock()
    {
        if (AppContext.GetData(Program.IsolatedDataRoot) is not HubPaths paths) return false;
        try
        {
            Directory.CreateDirectory(paths.Root);
            string file = Path.Combine(paths.Root, ".candidate.lock");
            LocalStoragePath.Require(file);
            _lease = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static void Release() => _lease?.Dispose();
}
#endif
