#if SINGULARITY_CANDIDATE
using System.Reflection;
using RadimHub.Core;
using RadimHub.Restore;

// WindowsFormsApplicationBase uses the assembly GUID to route activations.
[assembly: System.Runtime.InteropServices.Guid("e1f9a2b7-4c3d-4a8e-9b52-6d0f3a1c8e24")]

namespace RadimHub.Shell;

internal static class SingularityCandidate
{
    private static FileStream? _lease;

    internal static bool Configure()
    {
        var root = Path.GetFullPath(typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "SingularityCandidateRoot").Value!);
        if (!string.Equals(Environment.GetEnvironmentVariable("RADIMHUB_AT_C_ROOT"), root, StringComparison.OrdinalIgnoreCase)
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
