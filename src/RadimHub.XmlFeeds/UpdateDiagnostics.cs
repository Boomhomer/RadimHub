namespace RadimHub.XmlFeeds;

public static class UpdateDiagnostics
{
    // Exceptions and persisted reports can contain source addresses or user text.
    // Only application-defined codes and numeric SQLite/HTTP statuses are shareable.
    public static string? SafeCode(string? code) => code switch
    {
        "Review" or "Incompatible" or "IncompatibleMapping" or "ReviewAccepted" or "ReviewRejected" or
        "NoSnapshot" or "UnknownSnapshot" or "SourceMissing" or "ApprovalRequired" or "SourceApprovalRequired" or
        "SecretRequired" or "SecretUnavailable" or "AccessDenied" or "Incomplete" or "InvalidData" or
        "Timeout" or "XmlRejected" or "WorkerRejected" or "WorkerMemory" or "IndexProtocol" or "MappingProtocol" or
        "UpdateConflict" or "ActivationConflict" or "BaseChanged" or "DefinitionChanged" or "GenerationOwner" or
        "CanceledOrDeadline" or "Interrupted" or "WriterBusy" or "AuditPending" or "CandidateMissing" or
        "TransferDiskBudget" or "IndexDiskBudget" or "DiskBudget" or "MaintenanceDiskBudget" or "AuditStorageFull" or
        "StorageFull" or "HttpUnavailable" or "IO" or "Inactive" or "NoSource" or "AutomaticDisabled" or
        "MappedRecordLimit" or "MappedValueLimit" or "MappedFieldLimit" or "MappedAttributeLimit" or FeedCatalog.ValuesOmitted or "MappingOverflowPolicy" or
        "SubtreeBudget" or "OutputBudget" or "InputBudget" or "IndexValueLimit" or "IndexRecordLimit" or
        "IndexCountLimit" or "InvalidRecordKey" or "ConfirmedMappingRequired" or "ProductParameterStorageBudget" or
        "SnapshotMismatch" or "SnapshotCorrupt" or "SnapshotOwnershipChanged" or "IndexIntegrity" or
        "MissingIndexBody" or "Unexpected" or "UpdateFailed" or "RestoreSuspended" or "GenerationProtected" => code,
        _ when code is { Length: 7 } && code.StartsWith("HTTP", StringComparison.Ordinal) &&
            code[4] is >= '1' and <= '5' && char.IsAsciiDigit(code[5]) && char.IsAsciiDigit(code[6]) => code,
        _ when code is { Length: >= 7 and <= 9 } && code.StartsWith("Sqlite", StringComparison.Ordinal) &&
            code[6..].All(char.IsAsciiDigit) => code,
        _ => null
    };

    public static string? SafeExceptionType(string? type) =>
        type is { Length: >= 9 and <= 80 } && type.EndsWith("Exception", StringComparison.Ordinal) &&
        type.All(char.IsAsciiLetterOrDigit) ? type : null;

    public static UpdateFailurePhase? Phase(string? code) => SafeCode(code) switch
    {
        "XmlRejected" => UpdateFailurePhase.Xml,
        "IncompatibleMapping" or "ConfirmedMappingRequired" or "InvalidRecordKey" or "MappedRecordLimit" or
        "MappedValueLimit" or "MappedFieldLimit" or "MappedAttributeLimit" or "SubtreeBudget" => UpdateFailurePhase.Mapping,
        _ => null
    };
}
