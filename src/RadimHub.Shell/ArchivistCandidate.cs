#if ARCHIVIST_CANDIDATE
using System.Reflection;
using RadimHub.Core;
using RadimHub.Restore;

// WindowsFormsApplicationBase uses the assembly GUID to route activations.
[assembly: System.Runtime.InteropServices.Guid("8c0b7a52-4f1e-4d6b-9a37-d1e2c65b90f4")]

namespace RadimHub.Shell;

internal static class ArchivistCandidate
{
    private static FileStream? _lease;

    internal static bool Configure()
    {
        var root = Path.GetFullPath(typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "ArchivistCandidateRoot").Value!);
        if (!string.Equals(Environment.GetEnvironmentVariable("RADIMHUB_AR05B_ROOT"), root, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "data")), root, StringComparison.OrdinalIgnoreCase))
            return false;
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
