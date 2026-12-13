using System.Runtime.Versioning;
using RadimHub.Backup;
using RadimHub.Core;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SPB-V2-07B-INT-1: the only way into the internal V2 composition. It names an existing private parent on a fixed local
/// NTFS volume chosen by an explicit test entry; <see cref="V2Context.Create"/> then creates a new private root below it.
/// No command line, environment, configuration, registry entry, key, build flag or folder name leads here, and no production
/// type of the Shell refers to this namespace (the boundary audit of RadimHub.Tests checks the IL of the Shell). Being
/// <c>internal</c> is not the boundary. The checks refuse aliases, live data roots and shared or redirected folders before
/// any side effect; they cooperate with honest processes and do not claim protection against an attacker with the same rights.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class V2Grant
{
    private V2Grant(string parent, bool fixtures)
    {
        Parent = parent;
        Fixtures = fixtures;
    }

    /// <summary>The verified parent of every root created under this grant.</summary>
    internal string Parent { get; }

    /// <summary>Presentation fixtures (simulated lock, sample evidence) may be shown; never true outside the test entry.</summary>
    internal bool Fixtures { get; }

    /// <param name="parent">An existing, private directory created by the test entry; never a picker or a live path.</param>
    /// <param name="fixtures">Only the test entry passes true.</param>
    internal static V2Grant ForSyntheticParent(string parent, bool fixtures = false)
    {
        Validate(parent);
        return new(parent, fixtures);
    }

    internal static void Validate(string parent)
    {
        if (string.IsNullOrWhiteSpace(parent) || !Path.IsPathFullyQualified(parent) || parent.StartsWith(@"\\", StringComparison.Ordinal) ||
            parent != Path.GetFullPath(parent) || parent != Path.TrimEndingDirectorySeparator(parent) || parent.AsSpan(2).Contains(':'))
            throw new InvalidDataException("Kořen interní kompozice musí být přesná místní cesta.");
        foreach (string live in LiveRoots())
            if (Overlaps(parent, live))
                throw new InvalidDataException("Kořen interní kompozice nesmí ležet v živých datech ani je obsahovat.");
        // Fixed NTFS, every ancestor held, owned by the current user with a protected ACL; throws before anything is created.
        using var anchor = new PrivateBackupDirectory(parent);
        if (anchor.Path != parent) throw new InvalidDataException("Kořen interní kompozice se změnil.");
    }

    /// <summary>The RadimHub data root and the original Rozcestník store of this user: never inside a synthetic profile.</summary>
    internal static string[] LiveRoots() => HubComponents.ProtectedRoots(new HubPaths());

    internal static bool Overlaps(string a, string b)
    {
        a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a));
        b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));
        return a.Equals(b, StringComparison.OrdinalIgnoreCase) ||
            a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            b.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
