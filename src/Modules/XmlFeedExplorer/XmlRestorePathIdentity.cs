using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>Local metadata only. Every ancestor is opened without reparse traversal, held against rename and
/// inspected before opening its child. A path from a reparse point starts a new walk through the same checks.</summary>
internal sealed class XmlRestorePathIdentity(CancellationToken token, Func<string, string?>? deviceOverride = null)
{
    private const string Disk = @"\Device\HarddiskVolume";
    private const string NtPrefix = @"\??\";
    private const string VolumePrefix = @"\\?\Volume{";
    private const uint Symlink = 0xa000000c, MountPoint = 0xa0000003;
    private const uint OpenReparseDirectory = 0x02300000;
    private readonly Dictionary<string, string?> _shares = new(StringComparer.OrdinalIgnoreCase);
    private readonly long _started = Stopwatch.GetTimestamp();

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct FileIdentity(ulong Volume, ulong Low, ulong High);

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTag
    {
        internal FileAttributes Attributes;
        internal uint Tag;
    }

    internal sealed record Resolved(string Path, ImmutableArray<FileIdentity> Ancestors, bool Present, bool Directory);

    internal static void Verify(XmlBackupCatalog? before, XmlCatalogProjection projection,
        IReadOnlyCollection<WindowsAbsolutePath> protectedRoots, CancellationToken token)
    {
        if (projection.Candidate is not { } result) return;
        if (!XmlRestorePaths.Check(result, before, protectedRoots).IsEmpty) throw Conflict();

        var verifier = new XmlRestorePathIdentity(token);
        var roots = protectedRoots.Select(verifier.Resolve).OfType<Resolved>().ToArray();
        var originals = (before?.Feeds ?? []).SelectMany(feed => feed.Sources).ToDictionary(source => source.Id);
        var pending = projection.Requirements.Where(row => row.Kind == XmlLocalRequirementKind.SourceCompletion)
            .Select(row => row.Item.Id).ToHashSet();
        foreach (var feed in result.Feeds)
        {
            var seen = new Dictionary<(FileIdentity, SourceKind, ArchiveKind, string?, string?), bool>();
            foreach (var source in feed.Sources)
            {
                token.ThrowIfCancellationRequested();
                if (source.Kind == SourceKind.Http) continue;
                bool changed = !originals.TryGetValue(source.Id, out var original) || source != original;
                var location = source.Location is { } text ? verifier.Resolve(new(text)) : null;
                if (location is not null && roots.Any(root => Protected(location, root, source))) throw Conflict();
                // A verified path is not a local approval. An unavailable path likewise cannot activate a new configuration.
                if (changed && !pending.Contains(source.Id)) throw new InvalidDataException("XmlRestoreSourceApprovalRequired");
                if (location is not { Present: true } || location.Directory != (source.Kind == SourceKind.Folder)) continue;
                var key = (location.Ancestors[^1], source.Kind, source.Archive, source.Entry,
                    source.Kind == SourceKind.Folder ? source.Pattern.ToUpperInvariant() : null);
                if (!seen.TryAdd(key, changed) && (changed || seen[key])) throw Conflict();
            }
        }
    }

    private static bool Protected(Resolved location, Resolved root, XmlBackupSource source)
    {
        string path = location.Path.TrimEnd('\\'), owned = root.Path.TrimEnd('\\');
        if (root.Present && location.Ancestors.Contains(root.Ancestors[^1]) ||
            path.Equals(owned, StringComparison.OrdinalIgnoreCase) || path.StartsWith(owned + "\\", StringComparison.OrdinalIgnoreCase))
            return true;
        int separator = owned.LastIndexOf('\\');
        return source.Kind == SourceKind.Folder && separator >= 0 &&
            path.Equals(owned[..separator], StringComparison.OrdinalIgnoreCase) &&
            (source.Pattern.Contains('~') || FileSystemName.MatchesWin32Expression(source.Pattern, owned.AsSpan(separator + 1), ignoreCase: true));
    }

    internal Resolved? Resolve(WindowsAbsolutePath path)
    {
        int budget = 512;
        return ResolveDos(path.Value, ref budget);
    }

    private Resolved? ResolveDos(string path, ref int budget)
    {
        token.ThrowIfCancellationRequested();
        if (--budget < 0) return null;
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            string[] parts = path[2..].Split('\\', 3);
            if (!XmlRestorePaths.LocalHost(parts[0])) return null;
            string? directory = LocalShare(parts[1]);
            return directory is null ? null : ResolveChecked(Join(directory, parts.ElementAtOrDefault(2)), ref budget);
        }
        return ResolveDevice(path[..2], path[3..], ref budget);
    }

    private Resolved? ResolveChecked(string path, ref int budget)
    {
        WindowsAbsolutePath checkedPath;
        try { checkedPath = new(path); }
        catch (ArgumentException) { return null; }
        return ResolveDos(checkedPath.Value, ref budget);
    }

    private Resolved? ResolveDevice(string name, string remainder, ref int budget)
    {
        string? device = deviceOverride?.Invoke(name) ?? ReadDevice(name);
        if (device is null) return null;
        if (device.StartsWith(Disk, StringComparison.OrdinalIgnoreCase) && device.Length > Disk.Length &&
            device[Disk.Length..].All(char.IsAsciiDigit))
            return Walk(@"\\?\GLOBALROOT" + device + "\\", Segments(remainder), ref budget);
        if (device.StartsWith(NtPrefix, StringComparison.OrdinalIgnoreCase))
            return ResolveChecked(Join(device[NtPrefix.Length..], remainder), ref budget);

        // QueryDosDevice reads only the local device table. Never ask the redirector to reconnect a mapped drive.
        foreach (string prefix in new[] { @"\Device\Mup\", @"\Device\LanmanRedirector\" })
        {
            if (!device.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string remote = device[prefix.Length..];
            while (remote.StartsWith(';') && remote.IndexOf('\\') is int delimiter && delimiter >= 0)
                remote = remote[(delimiter + 1)..];
            return ResolveChecked(Join(@"\\" + remote, remainder), ref budget);
        }
        return null;
    }

    private static string? ReadDevice(string name)
    {
        var target = new StringBuilder(32768);
        return QueryDosDeviceW(name, target, target.Capacity) == 0 ? null : target.ToString().Split('\0', 2)[0];
    }

    private Resolved? Walk(string nativeRoot, string[] parts, ref int budget)
    {
        var handles = new List<SafeFileHandle>();
        var ancestors = ImmutableArray.CreateBuilder<FileIdentity>();
        bool directory = false;
        try
        {
            for (int i = 0; i <= parts.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (--budget < 0) return null;
                var handle = i == 0
                    ? CreateFileW(nativeRoot, 0x81, (uint)FileShare.Read, IntPtr.Zero, 3, OpenReparseDirectory, IntPtr.Zero)
                    : OpenRelative(handles[^1], parts[i - 1]);
                if (handle.IsInvalid)
                {
                    handle.Dispose();
                    return handles.Count > 0 && directory && FinalPath(handles[^1]) is { } canonical
                        ? new(Join(canonical, string.Join('\\', parts.Skip(i - 1))), ancestors.ToImmutable(), false, false) : null;
                }
                handles.Add(handle);
                if (!GetAttributes(handle, 9, out var info, 8) || info.Attributes.HasFlag(FileAttributes.Offline)) return null;
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (i == 0 || info.Tag is not (Symlink or MountPoint)) return null;
                    return Follow(handle, info.Tag, nativeRoot, parts, i - 1, ref budget);
                }
                if (!GetIdentity(handle, 18, out var identity, 24) || identity is { Low: 0, High: 0 }) return null;
                ancestors.Add(identity);
                directory = info.Attributes.HasFlag(FileAttributes.Directory);
                if (!directory && i < parts.Length) return null;
            }
            return FinalPath(handles[^1]) is { } final ? new(final, ancestors.ToImmutable(), true, directory) : null;
        }
        finally
        {
            for (int i = handles.Count - 1; i >= 0; i--) handles[i].Dispose();
        }
    }

    private static SafeFileHandle OpenRelative(SafeFileHandle directory, string child)
    {
        if (child.Length is 0 or > 255) return new(IntPtr.Zero, ownsHandle: true);
        // A single relative name is interpreted by the file system of this open directory. There is no
        // path prefix to resolve again, and FILE_OPEN_REPARSE_POINT opens the final link itself.
        IntPtr characters = Marshal.StringToCoTaskMemUni(child);
        try
        {
            var name = new UnicodeString
            {
                Length = (ushort)(child.Length * sizeof(char)),
                Capacity = (ushort)((child.Length + 1) * sizeof(char)),
                Buffer = characters
            };
            IntPtr objectName = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
            try
            {
                Marshal.StructureToPtr(name, objectName, fDeleteOld: false);
                var attributes = new ObjectAttributes
                {
                    Length = Marshal.SizeOf<ObjectAttributes>(), Root = directory.DangerousGetHandle(), Name = objectName, Flags = 0x40
                };
                int status = NtCreateFile(out var file, 0x00100081, ref attributes, out _, IntPtr.Zero, 0, (uint)FileShare.Read,
                    1, 0x00600020, IntPtr.Zero, 0);
                GC.KeepAlive(directory);
                if (status >= 0) return file;
                file.Dispose();
                return new(IntPtr.Zero, ownsHandle: true);
            }
            finally { Marshal.FreeHGlobal(objectName); }
        }
        finally { Marshal.FreeCoTaskMem(characters); }
    }

    private Resolved? Follow(SafeFileHandle handle, uint tag, string root, string[] parts, int index, ref int budget)
    {
        byte[] buffer = new byte[16 * 1024];
        int header = tag == Symlink ? 20 : 16;
        if (!DeviceIoControl(handle, 0x000900a8, IntPtr.Zero, 0, buffer, buffer.Length, out int bytes, IntPtr.Zero) || bytes < header)
            return null;
        int offset = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(8, 2));
        int length = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(10, 2));
        if (length == 0 || (offset | length) % 2 != 0 || header + offset + length > bytes) return null;
        string destination = Encoding.Unicode.GetString(buffer, header + offset, length);
        var remaining = parts[(index + 1)..];
        if (tag == Symlink && (BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(16, 4)) & 1) != 0)
        {
            var combined = parts.Take(index).ToList();
            foreach (string part in destination.Replace('/', '\\').Split('\\'))
            {
                if (part == ".") continue;
                if (part == "..")
                {
                    if (combined.Count == 0) return null;
                    combined.RemoveAt(combined.Count - 1);
                }
                else combined.Add(part);
            }
            try { _ = new WindowsAbsolutePath(@"C:\" + string.Join('\\', combined)); }
            catch (ArgumentException) { return null; }
            return Walk(root, [.. combined, .. remaining], ref budget);
        }
        if (!destination.StartsWith(NtPrefix, StringComparison.OrdinalIgnoreCase)) return null;
        destination = destination[NtPrefix.Length..];
        if (destination.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase)) destination = @"\\" + destination[4..];
        if (destination.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase) && destination.IndexOf('\\') is int end && end > 0 &&
            Guid.TryParseExact(destination.AsSpan(6, end - 6), "B", out _))
        {
            string tail = Join(destination[(end + 1)..], string.Join('\\', remaining)).TrimStart('\\');
            try { _ = new WindowsAbsolutePath(@"C:\" + tail); }
            catch (ArgumentException) { return null; }
            return ResolveDevice(destination[..end], tail, ref budget);
        }
        return ResolveChecked(Join(destination, string.Join('\\', remaining)), ref budget);
    }

    private string? LocalShare(string share)
    {
        if (share is [var drive, '$'] && char.IsAsciiLetter(drive)) return drive + @":\";
        if (_shares.TryGetValue(share, out var existing)) return existing;
        var timeLeft = TimeSpan.FromSeconds(2) - Stopwatch.GetElapsedTime(_started);
        if (timeLeft <= TimeSpan.Zero) return null;
        string? result;
        try { result = Task.Run(() => ReadLocalShare(share), token).WaitAsync(timeLeft, token).GetAwaiter().GetResult(); }
        catch (TimeoutException) { result = null; }
        _shares.Add(share, result);
        return result;
    }

    private static string? ReadLocalShare(string share)
    {
        // Null requests metadata from this computer's server service, with no SMB connection to the name from the plan.
        if (NetShareGetInfo(null, share, 2, out IntPtr buffer) != 0) return null;
        try
        {
            var info = Marshal.PtrToStructure<ShareInfo>(buffer);
            return (info.Type & 0xff) == 0 ? Marshal.PtrToStringUni(info.Path) : null;
        }
        finally { _ = NetApiBufferFree(buffer); }
    }

    private static string? FinalPath(SafeFileHandle handle)
    {
        var path = new StringBuilder(32768);
        uint length = GetFinalPathNameByHandleW(handle, path, (uint)path.Capacity, 1);
        return length > 0 && length < path.Capacity && path.ToString().StartsWith(VolumePrefix, StringComparison.OrdinalIgnoreCase)
            ? path.ToString() : null;
    }

    private static string Join(string root, string? tail) => string.IsNullOrEmpty(tail) ? root : root.TrimEnd('\\') + "\\" + tail;
    private static string[] Segments(string tail) => tail.Length == 0 ? [] : tail.Split('\\');
    private static InvalidDataException Conflict() => new("XmlRestorePathConflict");

    [StructLayout(LayoutKind.Sequential)]
    private struct ShareInfo
    {
        internal IntPtr Name;
        internal uint Type;
        internal IntPtr Remark;
        internal uint Permissions, MaximumUses, CurrentUses;
        internal IntPtr Path, Password;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        internal ushort Length, Capacity;
        internal IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        internal int Length;
        internal IntPtr Root, Name;
        internal uint Flags;
        internal IntPtr Security, Quality;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        internal IntPtr Status, Information;
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes,
        out IoStatusBlock io, IntPtr allocationSize, uint fileAttributes, uint share, uint disposition, uint options,
        IntPtr extendedAttributes, uint extendedAttributesLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint QueryDosDeviceW(string name, StringBuilder target, int length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);

    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIdentity(SafeFileHandle handle, int kind, out FileIdentity result, uint length);

    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetAttributes(SafeFileHandle handle, int kind, out AttributeTag result, uint length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint length, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, IntPtr input, int inputLength,
        [Out] byte[] output, int outputLength, out int written, IntPtr overlapped);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int NetShareGetInfo(string? server, string share, int level, out IntPtr buffer);

    [DllImport("netapi32.dll", ExactSpelling = true)]
    private static extern int NetApiBufferFree(IntPtr buffer);
}
