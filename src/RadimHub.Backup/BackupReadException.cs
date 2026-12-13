namespace RadimHub.Backup;

internal enum BackupReadIssue { UnknownFormat, Unsupported, Structure, Limit, Integrity, Domain }

internal sealed class BackupReadException(BackupReadIssue issue, string message) : IOException(message)
{
    internal BackupReadIssue Issue { get; } = issue;
}
