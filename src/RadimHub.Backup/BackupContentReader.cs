using RadimHub.Backup.V2;

namespace RadimHub.Backup;

internal sealed class BackupContentReader(BackupRegistry registry)
{
    public async Task<VerifiedBackup> ReadAsync(string path, string? selectPayload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var input = OpenStableFile(path);
        return await ReadStableAsync(input, selectPayload, token).ConfigureAwait(false);
    }

    internal static FileStream OpenStableFile(string path)
    {
        // Internal qualification is restricted to fixed local NTFS. Hold the same file against writes/replacement
        // from detection through validation. Path and identity are checked under the opened handle.
        string fullPath = Path.GetFullPath(path);
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Internal backup reading requires Windows.");
        var drive = new DriveInfo(Path.GetPathRoot(fullPath)!);
        if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS")
            throw new IOException("Internal backup reading requires local NTFS.");
        var input = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
        try { _ = LocalBackupFile.Identify(input.SafeFileHandle, fullPath); return input; }
        catch { input.Dispose(); throw; }
    }

    // Used with an exclusively owned verified candidate as well as a stable read handle.
    internal async Task<VerifiedBackup> ReadStableAsync(Stream input, string? selectPayload, CancellationToken token)
    {
        if (!input.CanRead || !input.CanSeek)
            throw new ArgumentException("Expected a readable seekable backup source.", nameof(input));
        if (await IsZipAsync(input, token).ConfigureAwait(false))
            return await new V2Reader(registry).VerifyAsync(input, selectPayload, token).ConfigureAwait(false);

        if (input.Length > BackupLimits.DocumentBytes)
            throw new BackupReadException(BackupReadIssue.Limit, "V1 backup exceeds its byte budget.");
        input.Position = 0;
        byte[] bytes = new byte[(int)input.Length];
        await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (input.ReadByte() != -1)
            throw new IOException("Backup changed during the read.");
        token.ThrowIfCancellationRequested();
        BackupDocument v1;
        try { v1 = new BackupFormat(registry).Read(bytes, internalDiagnostics: true); }
        catch (InvalidDataException)
        {
            throw new BackupReadException(BackupReadIssue.Structure, "Invalid V1 backup.");
        }
        return new(v1.BackupId, v1.CreatedUtc, v1.Kind, 1, Array.AsReadOnly(v1.Components
            .Select(c => new VerifiedComponent(c.Id, c.PayloadVersion, c.Status, null, [])).ToArray()), [], [],
            v1.Components.FirstOrDefault(c => c.Id.Equals(selectPayload, StringComparison.OrdinalIgnoreCase)));
    }

    private static async Task<bool> IsZipAsync(Stream input, CancellationToken token)
    {
        input.Position = 0;
        byte[] probe = new byte[4096];
        int read = await input.ReadAtLeastAsync(probe.AsMemory(0, 4), 4, throwOnEndOfStream: false, token)
            .ConfigureAwait(false);
        if (read == 4 && probe.AsSpan(0, 4).SequenceEqual("PK\x03\x04"u8))
            return true;
        int offset = read >= 3 && probe.AsSpan(0, 3).SequenceEqual(new byte[] { 0xef, 0xbb, 0xbf }) ? 3 : 0;
        while (true)
        {
            for (int i = offset; i < read; i++)
            {
                if (probe[i] == '{')
                    return false;
                if (probe[i] is not ((byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t'))
                    throw new BackupReadException(BackupReadIssue.UnknownFormat, "Unknown backup format.");
            }
            if (input.Position >= BackupLimits.DocumentBytes || read == 0)
                break;
            offset = 0;
            int request = (int)Math.Min(probe.Length, BackupLimits.DocumentBytes - input.Position);
            read = await input.ReadAsync(probe.AsMemory(0, request), token).ConfigureAwait(false);
        }
        if (input.Length > BackupLimits.DocumentBytes)
            throw new BackupReadException(BackupReadIssue.Limit, "Backup signature search reached the V1 byte budget.");
        throw new BackupReadException(BackupReadIssue.UnknownFormat, "Missing backup signature.");
    }
}
