namespace RadimHub.Archivist;

/// <summary>A refusal with a stable code. The message never contains catalogue values, names or paths.</summary>
public sealed class MigrationException(string code, string message, Exception? inner = null) : Exception(message, inner)
{
    public string Code { get; } = code;
}

/// <summary>Conflict: importable, but needs a later decision. Warning: kept as is, worth a look. Info: for the record.
/// A hard error is never a finding, it is a <see cref="MigrationException"/> and nothing is imported.</summary>
public enum Severity { Conflict, Warning, Info }

/// <param name="Pointer">JSON Pointer into the source. Private: it can contain unknown property names.</param>
public sealed record Finding(Severity Severity, string Code, string Pointer);

/// <summary>Input = Active + Quarantined + Rejected. Conflicted counts active items again and never enters the sum.</summary>
public sealed record SectionCount(string Section, int Input, int Active, int Quarantined, int Rejected, int Conflicted)
{
    public bool Balanced => Input == Active + Quarantined + Rejected && Conflicted <= Active;
}
