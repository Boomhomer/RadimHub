using System.Runtime.Versioning;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using RadimHub.Backup;

namespace RadimHub.Restore;

// Flat, bounded, domain-named members. Merge is a disjoint union, never an implicit overwrite.
internal interface ICollectionTransactionTarget : IDiskTransactionTarget
{
    string MemberName(string logicalId);
    void ValidateMembers(IReadOnlyCollection<string> members);
}

[SupportedOSPlatform("windows")]
internal sealed record CollectionSnapshot(RestoreRevision Revision, IReadOnlyList<CollectionSnapshot.Member> Members)
{
    internal sealed record Member(string Name, LocalBackupIdentity Identity, long Length, string Digest);
    internal long Bytes => Members.Sum(m => m.Length);

    internal static CollectionSnapshot Read(ICollectionTransactionTarget? domain, string path,
        CancellationToken token = default, SafeFileHandle? moving = null)
    {
        if (!RestoreGate.Exists(path)) return new(RestoreRevision.Missing, []);
        using var pinned = moving == null ? LocalBackupFile.HoldDirectory(path) : null;
        var id = LocalBackupFile.Identify(moving ?? pinned!, path, true);
        RequireMainStream(path);
        var names = Names(path);
        domain?.ValidateMembers(names);
        var members = new List<Member>();
        long remaining = DiskRestoreWorkspace.MaxStagingBytes;
        foreach (string name in names)
        {
            token.ThrowIfCancellationRequested();
            string file = Path.Combine(path, name);
            LocalStoragePath.Require(file);
            using var input = BackupContentReader.OpenStableFile(file);
            RequireMainStream(file);
            if (input.Length > remaining) throw new InvalidDataException("Collection is too large.");
            remaining -= input.Length;
            members.Add(new(name, LocalBackupFile.Identify(input.SafeFileHandle, file), input.Length, DiskTransaction.Hash(input, token)));
        }
        if (!names.SequenceEqual(Names(path))) throw new RestorePlanChangedException();
        return new(new(true, Integrity.Hash(JsonSerializer.SerializeToUtf8Bytes(new { id, members }))), members);
    }

    private static string[] Names(string path)
    {
        var entries = new DirectoryInfo(path).EnumerateFileSystemInfos().Take(65).ToArray();
        if (entries.Length > 64 || entries.Any(e => (e.Attributes & (FileAttributes.Directory | FileAttributes.Offline |
            FileAttributes.ReparsePoint | FileAttributes.Device)) != 0))
            throw new InvalidDataException("Invalid collection member.");
        var names = entries.Select(e => e.Name).Order(StringComparer.Ordinal).ToArray();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length || names.Any(n => !ValidMember(n)))
            throw new InvalidDataException("Ambiguous collection names.");
        return names;
    }

    internal static bool ValidMember(string name) => name is { Length: > 0 and <= 96 } && !name.EndsWith('.') &&
        !BinaryBackupSnapshot.Reserved(name) && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StreamInfo
    {
        internal long Length;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] internal string Name;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstStreamW(string path, int level, out StreamInfo data, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool FindNextStreamW(IntPtr search, out StreamInfo data);
    [DllImport("kernel32.dll")]
    private static extern bool FindClose(IntPtr search);

    internal static void RequireMainStream(string path)
    {
        const int endOfStreams = 38;
        var search = FindFirstStreamW(path, 0, out var stream, 0);
        if (search == new IntPtr(-1))
        {
            if (Marshal.GetLastWin32Error() == endOfStreams) return;
            throw new IOException("Cannot verify collection streams.", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
        }
        try
        {
            if (stream.Name != "::$DATA" || FindNextStreamW(search, out _) || Marshal.GetLastWin32Error() != endOfStreams)
                throw new InvalidDataException("Alternate streams are outside the collection profile.");
        }
        finally { FindClose(search); }
    }

    internal static long Size(ICollectionTransactionTarget domain, DiskPreviewStep step, RestoreMode mode, CancellationToken token)
    {
        var current = Read(domain, domain.LivePath, token);
        if (step.Original != current.Revision) throw new RestorePlanChangedException();
        long bytes = checked(step.Candidates.Sum(c => c.Seal.Length) + (mode == RestoreMode.Merge ? current.Bytes : 0));
        if (bytes > DiskRestoreWorkspace.MaxStagingBytes) throw new InvalidDataException("Collection is too large.");
        return bytes;
    }

    internal static CollectionSnapshot Materialize(ICollectionTransactionTarget domain, DiskPreviewStep step,
        RestoreMode mode, string path, CancellationToken token, ClaimStaging owned)
    {
        var local = Read(domain, domain.LivePath, token);
        if (local.Revision != step.Original || RestoreGate.Exists(path)) throw new RestorePlanChangedException();
        var preserved = mode == RestoreMode.Merge ? local.Members : [];
        var inputs = step.Candidates.Select(c => (Name: domain.MemberName(c.Seal.LogicalId), File: c)).ToArray();
        var names = inputs.Select(i => i.Name).Concat(preserved.Select(m => m.Name)).Order(StringComparer.Ordinal).ToArray();
        if (names.Length > 64 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length ||
            names.Any(n => !ValidMember(n)))
            throw new InvalidDataException("Unsupported name or unresolved collection collision.");
        domain.ValidateMembers(names);
        owned.Directory(path);
        using var pin = new PrivateBackupDirectory(path);
        var created = new Dictionary<string, LocalBackupIdentity>(StringComparer.Ordinal);
        foreach (var member in preserved)
        {
            string from = Path.Combine(domain.LivePath, member.Name);
            using var input = BackupContentReader.OpenStableFile(from);
            using var output = owned.Create(Path.Combine(path, member.Name));
            if (LocalBackupFile.Identify(input.SafeFileHandle, from) != member.Identity ||
                input.Length != member.Length || DiskTransaction.Hash(input, token, output) != member.Digest)
                throw new RestorePlanChangedException();
            output.Flush(true);
            created.Add(member.Name, LocalBackupFile.Identify(output.SafeFileHandle, Path.Combine(path, member.Name)));
        }
        foreach (var item in inputs) created.Add(item.Name, DiskTransaction.Copy(item.File, Path.Combine(path, item.Name), token, owned));
        var result = Read(domain, path, token);
        if (!result.Members.Select(m => m.Name).SequenceEqual(names) ||
            result.Members.Any(m => m.Identity != created[m.Name]) ||
            inputs.Any(item => !result.Members.Any(m => m.Name == item.Name && m.Length == item.File.Seal.Length &&
                m.Digest == item.File.Seal.Sha256)) ||
            preserved.Any(item => !result.Members.Any(m => m.Name == item.Name && m.Length == item.Length && m.Digest == item.Digest)))
            throw new RestoreEvidenceMismatchException("Incomplete collection.");
        return result;
    }
}
