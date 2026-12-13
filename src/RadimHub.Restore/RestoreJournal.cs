using System.Text;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Storage;
using RadimHub.Backup;

namespace RadimHub.Restore;

internal enum JournalState { Prepared, RollingBack, Committed, RolledBack, Blocked }
internal enum StepState { Waiting, ApplyIntent, Applied, RollbackIntent, Reverted, Unpublished }
internal enum SwapPhase { Ready, ProtectIntent, Protected, PublishIntent, Published, WithdrawIntent, Withdrawn, ReturnIntent, Returned }
internal sealed record V2Claim(Guid Plan, V2SourceSeal Source, LocalBackupIdentity DirectoryId, LocalBackupIdentity RootId,
    bool Incomplete, string? OmittedTarget);
internal sealed record SwapEvidence(LocalBackupIdentity Parent, bool Collection, long Bytes, string InputHash, SwapPhase Phase);

internal sealed record JournalStep(string TargetId, string StorageIdentity, RestoreRevision Original,
    RestoreRevision Target, string? CopyHash, StepState State = StepState.Waiting)
{
    internal bool CreatesTarget => !Original.Exists && Target.Exists;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SwapEvidence? Swap { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LocalBackupIdentity? CopyId { get; init; }
}

[SupportedOSPlatform("windows")]
internal sealed record RestoreJournal(int Version, Guid OperationId, string PlanHash, JournalState State, JournalStep[] Steps)
{
    private const int MaxBytes = 1024 * 1024;
    internal const int MaxTargets = 128;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public V2Claim? Claim { get; init; }
    private static readonly JsonSerializerOptions Json = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static string JournalPath(string directory) => Path.Combine(directory, "journal.json");
    internal static string CopyPath(string directory, int ordinal) => Path.Combine(directory, $"original-{ordinal:D3}.bin");

    internal void Write(string directory, ClaimStaging? owned = null)
    {
        if (Version != 1 || Claim != null) Validate(this);
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope(Integrity.Hash(body), body), Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Žurnál obnovy překročil velikostní limit.");
        if (owned == null) WriteVerified(JournalPath(directory), bytes);
        else
        {
            using var writer = owned.Create(JournalPath(directory) + ".write.lock");
            using var file = owned.Create(JournalPath(directory));
            file.Write(bytes);
            file.Flush(true);
        }
    }

    internal static RestoreJournal Read(string directory)
    {
        string path = JournalPath(directory);
        if (!RestoreGate.Exists(path)) throw new InvalidDataException("Chybí žurnál rozpracované obnovy.");
        var envelope = JsonSerializer.Deserialize<Envelope>(ReadBytes(path), Json);
        if (envelope?.Body is null || !Integrity.Hash(envelope.Body).Equals(envelope.Hash, StringComparison.Ordinal))
            throw new InvalidDataException("Žurnál obnovy neprošel kontrolou integrity.");
        CheckShape(envelope.Body);
        var journal = JsonSerializer.Deserialize<RestoreJournal>(envelope.Body, Json) ?? throw new InvalidDataException();
        Validate(journal);
        return journal;
    }

    // Limit the array before allocating any step objects. V1 historically allowed an
    // omitted optional State parameter. The V2 writer must always persist the phase.
    private static void CheckShape(ReadOnlySpan<byte> body)
    {
        var reader = new Utf8JsonReader(body);
        int count = 0, states = 0, version = 0;
        bool seen = false;
        while (reader.Read())
        {
            if (reader.CurrentDepth != 1 || reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.ValueTextEquals("Version"))
            {
                if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out version) ||
                    version is not (1 or 2)) throw new InvalidDataException("Unknown restore journal version.");
                continue;
            }
            if (!reader.ValueTextEquals("Steps")) continue;
            if (seen || !reader.Read() || reader.TokenType != JsonTokenType.StartArray)
                throw new InvalidDataException("Missing or repeated steps.");
            seen = true;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType != JsonTokenType.StartObject || ++count > MaxTargets)
                    throw new InvalidDataException("Invalid restore step count.");
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    if (reader.ValueTextEquals("State")) states++;
                    reader.Skip();
                }
                if (reader.TokenType != JsonTokenType.EndObject) throw new InvalidDataException("Invalid restore step.");
            }
        }
        if (version == 0 || count == 0 || version == 2 && count != states)
            throw new InvalidDataException("Incomplete restore journal.");
    }

    private static void Validate(RestoreJournal journal)
    {
        if (journal is not { Version: 1 or 2, Steps.Length: > 0 and <= MaxTargets } || journal.OperationId == Guid.Empty ||
            !Integrity.IsHash(journal.PlanHash) || !Enum.IsDefined(journal.State) ||
            journal.Steps.Any(step => step is null || string.IsNullOrWhiteSpace(step.TargetId) ||
                string.IsNullOrWhiteSpace(step.StorageIdentity) || !RestoreRevision.IsValid(step.Original) || !RestoreRevision.IsValid(step.Target) ||
                (step.Original.Exists && step.Swap is null ? !Integrity.IsHash(step.CopyHash) : step.CopyHash is not null) || !Enum.IsDefined(step.State) ||
                step.State == StepState.Unpublished && !step.CreatesTarget) ||
            !journal.Steps.Select(step => step.TargetId).SequenceEqual(journal.Steps.Select(step => step.TargetId)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))
            throw new InvalidDataException("Neplatný žurnál obnovy.");
        if (journal.State == JournalState.Prepared && !ValidPrepared(journal.Steps) ||
            journal.State == JournalState.Committed && journal.Steps.Any(step => step.State != StepState.Applied) ||
            journal.State == JournalState.RolledBack && journal.Steps.Any(step => step.State is not (StepState.Reverted or StepState.Unpublished)))
            throw new InvalidDataException("Jednotlivé kroky neodpovídají stavu žurnálu.");
        if (journal.Version == 1)
        {
            if (journal.Claim != null || journal.Steps.Any(s => s.Swap != null || s.CopyId != null))
                throw new InvalidDataException("V2 evidence in a legacy journal.");
            return;
        }
        if (journal.Claim is not { Source: { Length: > 0, Identity.FileIndex: > 0 }, DirectoryId.FileIndex: > 0, RootId.FileIndex: > 0 } claim ||
            claim.Plan == Guid.Empty || claim.Source.BackupId == Guid.Empty || !Integrity.IsHash(claim.Source.Sha256) ||
            claim.Source.Length > RadimHub.Backup.V2.Budgets.Internal.ArchiveBytes ||
            claim.DirectoryId.Volume != claim.RootId.Volume || claim.DirectoryId == claim.RootId ||
            claim.OmittedTarget is { } omitted && (!claim.Incomplete || omitted != "kalendar.workspace" ||
                journal.Steps.Any(s => s.TargetId == omitted) || !journal.Steps.Any(s => s.TargetId == "kalendar.calendar")))
            throw new InvalidDataException("Invalid ownership evidence.");
        long remaining = DiskRestoreWorkspace.MaxStagingBytes;
        foreach (var step in journal.Steps)
        {
            if ((step.CopyHash != null) != (step.CopyId != null) || step.CopyId is { FileIndex: 0 } ||
                step.CopyId is { } copy && copy.Volume != claim.RootId.Volume)
                throw new InvalidDataException("Invalid recovery copy identity.");
            if (step.Swap is not { } swap) continue;
            if (swap.Parent.FileIndex == 0 || swap.Parent.Volume != claim.RootId.Volume ||
                swap.Bytes < 0 || swap.Bytes > remaining || !Integrity.IsHash(swap.InputHash) ||
                !Integrity.IsHash(step.Target.Stamp) || step.Original.Exists && !Integrity.IsHash(step.Original.Stamp) ||
                !Enum.IsDefined(swap.Phase) || !(step.State switch
                {
                    StepState.Waiting or StepState.Unpublished => swap.Phase == SwapPhase.Ready,
                    StepState.ApplyIntent => swap.Phase <= SwapPhase.Published,
                    StepState.Applied => swap.Phase == SwapPhase.Published,
                    StepState.RollbackIntent => true,
                    StepState.Reverted => swap.Phase is SwapPhase.Ready or SwapPhase.Returned,
                    _ => false
                })) throw new InvalidDataException("Invalid disk evidence.");
            remaining -= swap.Bytes;
        }
        if (journal.State is JournalState.RollingBack or JournalState.Blocked)
        {
            var prefix = journal.Steps.TakeWhile(s => s.State is not (StepState.Reverted or StepState.Unpublished)).ToArray();
            if (journal.Steps.Skip(prefix.Length).Any(s => s.State is not (StepState.Reverted or StepState.Unpublished)) ||
                !ValidPrepared(prefix is [.., { State: StepState.RollbackIntent }] ? prefix[..^1] : prefix))
                throw new InvalidDataException("Invalid rollback order.");
        }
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
