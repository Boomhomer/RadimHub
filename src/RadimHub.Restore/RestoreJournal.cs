using System.Text;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Storage;

namespace RadimHub.Restore;

internal enum JournalState { Prepared, RollingBack, Committed, RolledBack, Blocked }
internal enum StepState { Waiting, ApplyIntent, Applied, RollbackIntent, Reverted, Unpublished }

internal sealed record JournalStep(string TargetId, string StorageIdentity, RestoreRevision Original,
    RestoreRevision Target, string? CopyHash, StepState State = StepState.Waiting)
{
    internal bool CreatesTarget => !Original.Exists && Target.Exists;
}

[SupportedOSPlatform("windows")]
internal sealed record RestoreJournal(int Version, Guid OperationId, string PlanHash, JournalState State, JournalStep[] Steps)
{
    private const int MaxBytes = 1024 * 1024;
    internal const int MaxTargets = 128;
    private static readonly JsonSerializerOptions Json = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static string JournalPath(string directory) => Path.Combine(directory, "journal.json");
    internal static string CopyPath(string directory, int ordinal) => Path.Combine(directory, $"original-{ordinal:D3}.bin");

    internal void Write(string directory)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope(Integrity.Hash(body), body), Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Žurnál obnovy překročil velikostní limit.");
        WriteVerified(JournalPath(directory), bytes);
    }

    internal static RestoreJournal Read(string directory)
    {
        string path = JournalPath(directory);
        if (!RestoreGate.Exists(path)) throw new InvalidDataException("Chybí žurnál rozpracované obnovy.");
        var envelope = JsonSerializer.Deserialize<Envelope>(ReadBytes(path), Json);
        if (envelope?.Body is null || !Integrity.Hash(envelope.Body).Equals(envelope.Hash, StringComparison.Ordinal))
            throw new InvalidDataException("Žurnál obnovy neprošel kontrolou integrity.");
        var journal = JsonSerializer.Deserialize<RestoreJournal>(envelope.Body, Json);
        if (journal is not { Version: 1, Steps.Length: > 0 and <= MaxTargets } || journal.OperationId == Guid.Empty ||
            !Integrity.IsHash(journal.PlanHash) || !Enum.IsDefined(journal.State) ||
            journal.Steps.Any(step => step is null || string.IsNullOrWhiteSpace(step.TargetId) ||
                string.IsNullOrWhiteSpace(step.StorageIdentity) || !RestoreRevision.IsValid(step.Original) || !RestoreRevision.IsValid(step.Target) ||
                (step.Original.Exists ? !Integrity.IsHash(step.CopyHash) : step.CopyHash is not null) || !Enum.IsDefined(step.State) ||
                step.State == StepState.Unpublished && !step.CreatesTarget) ||
            !journal.Steps.Select(step => step.TargetId).SequenceEqual(journal.Steps.Select(step => step.TargetId)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))
            throw new InvalidDataException("Neplatný žurnál obnovy.");
        if (journal.State == JournalState.Prepared && !ValidPrepared(journal.Steps) ||
            journal.State == JournalState.Committed && journal.Steps.Any(step => step.State != StepState.Applied) ||
            journal.State == JournalState.RolledBack && journal.Steps.Any(step => step.State is not (StepState.Reverted or StepState.Unpublished)))
            throw new InvalidDataException("Jednotlivé kroky neodpovídají stavu žurnálu.");
        return journal;
    }

    internal static void WriteMarker(string path, Guid operationId) =>
        WriteVerified(path, Encoding.ASCII.GetBytes(operationId.ToString("N")));

    internal static Guid ReadMarker(string path)
    {
        if (!Guid.TryParseExact(Encoding.ASCII.GetString(ReadBytes(path)), "N", out var id) || id == Guid.Empty)
            throw new InvalidDataException("Neplatný ukazatel probíhající obnovy.");
        return id;
    }

    private static byte[] ReadBytes(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is < 1 or > MaxBytes) throw new InvalidDataException("Neplatná velikost evidence obnovy.");
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Evidence obnovy se během čtení změnila.");
        return bytes;
    }

    private static void WriteVerified(string path, byte[] bytes)
    {
        RestoreGate.Exists(path);
        RestoreGate.Exists(path + ".write.lock");
        var file = new DocumentFile(path);
        var original = file.Read();
        file.Write(original.Revision, bytes);
        if (!ReadBytes(path).AsSpan().SequenceEqual(bytes)) throw new IOException("Zápis evidence obnovy se nepodařilo ověřit.");
    }

    private static bool ValidPrepared(JournalStep[] steps)
    {
        int next = Array.FindIndex(steps, step => step.State != StepState.Applied);
        if (next < 0) return true;
        if (steps[next].State == StepState.ApplyIntent) next++;
        return steps.Skip(next).All(step => step.State == StepState.Waiting);
    }

    private sealed record Envelope(string Hash, byte[] Body);
}
