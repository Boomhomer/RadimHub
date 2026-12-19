namespace RadimHub.Archivist;

/// <summary>A refusal with a stable code. The message never contains catalogue values, names or paths.</summary>
public sealed class MigrationException(string code, string message, Exception? inner = null) : Exception(message, inner)
{
    internal const string LeftoverKey = "archivist.leftover";
    public string Code { get; } = code;
    /// <summary>The failure came after the target appeared, so the target exists and the message says what to do with it.</summary>
    public bool Published { get; init; }

    /// <summary>The name of an unfinished folder or file that could not be removed safely. Private: it contains the target name.</summary>
    public static string? Leftover(Exception error) => error.Data[LeftoverKey] as string;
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
