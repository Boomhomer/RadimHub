using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup.V2;

namespace RadimHub.Backup;

internal enum ManagedMode { Configuration, Complete, Custom }
// FIN-2: LocalOnly is appended so earlier values keep their numbers; a reader without it rejects the document.
internal enum MirrorState { None, Pending, Copying, Verified, Failed, Cancelled, Uncertain, NeedsDecision, LocalOnly }
// SPB-V2-07B-FIN-2: an explicit decision about a transfer that needs one. Retry opens a new attempt only after the old
// operation is proven not performed or closed unused; KeepLocalOnly ends the request for a copy (settled only with that
// proof); Acknowledge only silences the repeated notice for this very operation and attempt count.
internal enum ExternalDecision { Retry, KeepLocalOnly, Acknowledge }
// Proof: "none" (Acknowledge), "verified", "not-performed", "unused" or "unproven". Revision is the index revision the
// decision was made against; Attempts the attempt count it saw. At is information only, never an order.
internal sealed record MirrorDecision(ExternalDecision Kind, Guid Operation, long Revision, int Attempts, DateTimeOffset At, string Proof)
{
    internal const string None = "none", Verified = "verified", NotPerformed = "not-performed", Unused = "unused", Unproven = "unproven";
}
internal sealed record Mirror(Guid Operation, MirrorState State, int Attempts, DateTimeOffset? RetryUtc,
    LocalBackupIdentity Destination, V2Receipt? Receipt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MirrorDecision? Decision = null,
    // Earlier operations of this copy request closed by Retry, oldest first. Their evidence stays where it is.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid[]? Prior = null)
{
    internal const int PriorLimit = 16;
    /// <summary>KeepLocalOnly with proof that the request's operation never published: protection follows the plan again.</summary>
    internal bool Settled => State == MirrorState.LocalOnly && Decision is { Proof: MirrorDecision.NotPerformed or MirrorDecision.Unused };
    /// <summary>The notice for this exact operation and attempt count was acknowledged.</summary>
    internal bool Acknowledged => State == MirrorState.NeedsDecision &&
        Decision is { Kind: ExternalDecision.Acknowledge } d && d.Operation == Operation && d.Attempts == Attempts;
}
internal sealed record PayloadProof(string Id, int Version, BackupComponentStatus Status);
internal interface IManagedCoverage
{
    bool Covers(ManagedArtifact item);
}
internal sealed record ManagedArtifact(Guid Id, int Format, long Size, string Sha256, LocalBackupIdentity Identity,
    bool Pinned, Guid? Plan, string? Scope, DateTimeOffset? PublishedUtc, V2Receipt? Receipt,
    PayloadProof[] Payloads, Warning[] Warnings, Mirror? External,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Sequence = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CapturedUtc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? HistoricalRevision = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RestoreProof? Qualification = null)
{
    internal bool Complete => Format == 2 && Warnings.Length == 0 && Payloads.All(p => p.Status == BackupComponentStatus.Supported);
    internal string Name => Format == 1 ? $"radimhub-auto-{Id:N}.json" : NameOf(Receipt!.Operation);
    internal static string NameOf(Guid operation) => $"radimhub-auto-{operation:N}.rhbackup";
}

internal sealed record ManagedPlan(Guid Id, long Revision, ManagedMode Mode, string[] Components, bool Enabled,
    int Hours, int Count, long Bytes, bool AllowIncomplete, LocalBackupIdentity? Destination, int[] Versions)
{
    internal string Scope => AutomaticEvidence.Hash(AutomaticEvidence.Encode(new { Mode, Components, Versions }));
    internal long Maximum => Mode == ManagedMode.Configuration ? BackupLimits.DocumentBytes : Budgets.Internal.ArchiveBytes;
}

// HOTFIX-Q04: Sequence is the order in which captures were reserved under automatic.lock, assigned once from the
// index-wide LastSequence and carried unchanged through recovery, Unresolved and Reconcile. It is the only authority
// for "older" and "newer" in retention; PublishedUtc is information for the UI, scheduling and diagnostics only.
// A V2 item without Sequence was reserved before the first numbered reservation; its order is unknown and it is
// protected from automatic removal.
// R13: optional members are omitted while null, so earlier documents keep their canonical digest. A process
// without them rejects a document that carries them (unmapped members are disallowed): fail-closed.
internal sealed record PlanProgress(ManagedPlan Policy, DateTimeOffset? Attempt, DateTimeOffset? Verified,
    DateTimeOffset? Retry, int Failures, bool NeedsDecision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClosedCapture? Interrupted = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BudgetHold? Hold = null);
// HOTFIX-Q04 (SPB-Q04-F01): after the writer actually reached the plan ceiling, no automatic attempt of the unchanged
// plan before Until unless the capture limit has grown above Limit. Count escalates the delay (60 min doubling, at most
// 24 h). Cleared by a plan change or a recorded capture; an explicit run-now is not held back (the ceiling still applies).
internal sealed record BudgetHold(DateTimeOffset Until, long Limit, int Count);
// The last capture of a plan that was proven not to have published, with the reason it was closed.
internal sealed record ClosedCapture(Guid Operation, string Reason, DateTimeOffset At);
internal sealed record ReservedCapture(Guid Operation, Guid Plan, long PolicyRevision, string Scope, DateTimeOffset Started,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Limit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Sequence = null);
internal sealed record Removal(Guid Id, Guid Operation, long Revision, string Reason);
// An operation whose outcome is not proven. It keeps its bytes reserved and blocks its plan until it is either
// proven by fresh evidence or explicitly acknowledged; nothing it refers to is ever removed on its behalf.
internal sealed record UnresolvedOperation(string Kind, Guid Operation, Guid Plan, long PolicyRevision, string Scope,
    DateTimeOffset Since, string Reason, long Reserved, Guid? Artifact, bool Acknowledged,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Sequence = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Bound = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] V2Receipt? Intent = null)
{
    internal const string Capture = "capture", Removal = "removal";
}
internal sealed record ManagedIndex(int Version, Guid Profile, LocalBackupIdentity Root, LocalBackupIdentity Self,
    Guid Migration, long Revision, DateTimeOffset? LastSuccessUtc, ManagedArtifact[] Backups, PlanProgress[] Plans,
    ReservedCapture? Capture, Removal? Deleting,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnresolvedOperation[]? Unresolved = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? LastSequence = null)
{
    internal UnresolvedOperation[] Open => Unresolved ?? [];
    internal ManagedIndex WithOpen(IEnumerable<UnresolvedOperation> open)
    {
        var list = open.ToArray();
        return this with { Unresolved = list.Length == 0 ? null : list };
    }
}

internal static class AutomaticEvidence
{
    internal const int MaximumBytes = 8 << 20;
    internal const int MaximumItems = 4096;
    internal const long TotalBudget = 32 * Budgets.GiB;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 14,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true, AllowDuplicateProperties = false
    };

    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static byte[] Encode<T>(T value)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        Bounds(bytes);
        return bytes;
    }

    internal static T Decode<T>(byte[] bytes) where T : class
    {
        try
        {
            Bounds(bytes);
            return JsonSerializer.Deserialize<T>(bytes, Json) ?? throw Invalid();
        }
        catch (JsonException error) { throw new InvalidDataException("Invalid managed backup document.", error); }
    }

    // Keep the readable version at the top level. A trailing hash covers the canonical typed body.
    internal sealed record Envelope(int Version, ManagedIndex Index, string Digest);
    internal static byte[] Pack(ManagedIndex index)
    {
        Validate(index);
        return Encode(new Envelope(2, index, Hash(Encode(index))));
    }

    internal static ManagedIndex Unpack(byte[] bytes)
    {
        var envelope = Decode<Envelope>(bytes);
        Require(envelope.Version == 2 && Hash(Encode(envelope.Index)) == envelope.Digest);
        Validate(envelope.Index);
        return envelope.Index;
    }

    internal static void Bounds(ReadOnlySpan<byte> bytes)
    {
        Require(bytes.Length is > 0 and <= MaximumBytes);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 14 });
        Span<int> counts = stackalloc int[16];
        counts.Clear();
        int tokens = 0;
        while (reader.Read())
        {
            Require(++tokens <= 800000 && reader.ValueSpan.Length <= 2048);
            int depth = reader.CurrentDepth;
            if (reader.TokenType == JsonTokenType.StartArray) counts[depth + 1] = 1;
            else if (reader.TokenType == JsonTokenType.EndArray) counts[depth + 1] = 0;
            if (counts[depth] != 0 && reader.TokenType != JsonTokenType.EndObject)
                Require(counts[depth]++ <= MaximumItems);
        }
    }

    internal static void Validate(ManagedIndex state)
    {
        Require(state.Version == 2 && state.Profile != Guid.Empty && state.Migration != Guid.Empty &&
            state.Revision > 0 && state.Root.FileIndex != 0 && state.Self.FileIndex != 0 &&
            state.Root != state.Self && state.Root.Volume == state.Self.Volume && Utc(state.LastSuccessUtc) &&
            state.Backups.Length <= MaximumItems && state.Plans.Length <= 64);
        var ids = new HashSet<Guid>();
        var objects = new HashSet<LocalBackupIdentity> { state.Root, state.Self };
        var operations = new HashSet<Guid> { state.Migration };
        var plans = new HashSet<Guid>();
        foreach (var progress in state.Plans)
        {
            if (progress is null) throw Invalid();
            var plan = progress.Policy;
            ValidatePlan(plan);
            Require(plans.Add(plan.Id) && Utc(progress.Attempt) && Utc(progress.Verified) && Utc(progress.Retry) &&
                progress.Failures is >= 0 and <= 4 && (progress.Failures != 4 || progress.NeedsDecision) &&
                (progress.Verified == null || progress.Attempt != null) &&
                (progress.Retry == null || (progress.Failures is > 0 and < 4 && progress.Attempt != null)) &&
                (progress.Interrupted is not { } closed || (closed.Operation != Guid.Empty && Utc(closed.At) &&
                    closed.Reason is { Length: > 0 and <= 64 })) &&
                (progress.Hold is not { } hold || (Utc(hold.Until) && hold.Limit > 0 && hold.Limit <= Budgets.Internal.ArchiveBytes &&
                    hold.Count is >= 1 and <= 6)));
        }
        long total = 0;
        Require(state.LastSequence is null or > 0);
        var sequences = new HashSet<long>();
        void Numbered(long? sequence)
        {
            if (sequence is { } s) Require(s > 0 && state.LastSequence is { } last && s <= last && sequences.Add(s));
        }
        foreach (var item in state.Backups)
        {
            if (item is null) throw Invalid();
            Require(item.Format == 2 || (item.Sequence == null && item.CapturedUtc == null && item.Qualification == null));
            if (item.HistoricalRevision is { } revision)
                Require(revision > 0 && item.Sequence != null && item.CapturedUtc != null && item.External == null &&
                    state.Plans.Any(p => p.Policy.Id == item.Plan && p.Policy.Revision > revision));
            Require(item.CapturedUtc == null || (Utc(item.CapturedUtc) && item.CapturedUtc != DateTimeOffset.MinValue &&
                item.CapturedUtc <= item.PublishedUtc));
            Numbered(item.Sequence);
            Require(item.Id != Guid.Empty && ids.Add(item.Id) && objects.Add(item.Identity) && item.Identity.FileIndex != 0 &&
                item.Identity.Volume == state.Root.Volume && BackupFiles.IsDigest(item.Sha256) && item.Size > 0 &&
                item.Size <= Budgets.Internal.ArchiveBytes);
            total = checked(total + item.Size);
            if (item.Format == 1)
            {
                Require(item.Size <= BackupLimits.DocumentBytes && item.Plan == null && item.Scope == null &&
                    item.PublishedUtc == null && item.Receipt == null && item.External == null &&
                    item.Payloads.Length == 0 && item.Warnings.Length == 0);
                continue;
            }
            Require(item.Format == 2 && item.Plan is Guid plan && plans.Contains(plan) &&
                BackupFiles.IsDigest(item.Scope) && item.PublishedUtc != null && Utc(item.PublishedUtc) &&
                item.Receipt is { Version: 1, Completed: true } proof && proof.Operation != Guid.Empty &&
                operations.Add(proof.Operation) && proof.FileName == item.Name && proof.Length == item.Size &&
                proof.BackupId == item.Id && proof.Identity == item.Identity && proof.Sha256 == item.Sha256 &&
                item.Payloads.Length is > 0 and <= BackupLimits.ComponentCount && item.Warnings.Length <= 256);
            var components = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in item.Payloads)
                Require(p != null && BackupAdapter.IsComponentId(p.Id) && components.Add(p.Id) && p.Version > 0 && Enum.IsDefined(p.Status));
            foreach (var w in item.Warnings)
                Require(w != null && components.Contains(w.ComponentId) && w.Code.Length is > 0 and <= 128 && w.TargetId?.Length is not > 128);
            if (item.Qualification is { } qualification)
            {
                Require(qualification.Version == 1 && qualification.Method == RestoreProof.Replace && qualification.Profile == state.Profile &&
                    qualification.Root == state.Root && qualification.Revision > 0 && qualification.Revision < state.Revision &&
                    qualification.PolicyRevision > 0 && qualification.Operation != Guid.Empty && operations.Add(qualification.Operation) &&
                    item.Sequence != null && item.HistoricalRevision == null && item.CapturedUtc != null && item.Complete &&
                    Utc(qualification.VerifiedUtc) && qualification.VerifiedUtc >= item.PublishedUtc &&
                    BackupFiles.IsDigest(qualification.Environment) && BackupFiles.IsDigest(qualification.Result) &&
                    qualification.Binding == RestoreProof.Bind(item));
            }
            if (item.External is { } mirror)
            {
                Require(mirror.Operation != Guid.Empty && operations.Add(mirror.Operation) && mirror.Destination.FileIndex != 0 &&
                    Enum.IsDefined(mirror.State) && mirror.State != MirrorState.None && mirror.Attempts is >= 0 and <= 4 &&
                    Utc(mirror.RetryUtc) && (mirror.State == MirrorState.Verified) == (mirror.Receipt != null));
                Require((mirror.State == MirrorState.Pending ? mirror.Attempts == 0 :
                    mirror.Attempts > 0 || mirror.State is MirrorState.NeedsDecision or MirrorState.LocalOnly) &&
                    (mirror.RetryUtc != null) == (mirror.State is MirrorState.Uncertain or MirrorState.Failed or MirrorState.Cancelled) &&
                    (mirror.RetryUtc == null || mirror.Attempts < 4));
                ValidateDecision(state, mirror, operations);
                if (mirror.Receipt is { } receipt)
                    Require(receipt.Version == 1 && receipt.Completed && receipt.Operation == mirror.Operation &&
                        receipt.BackupId == item.Id && receipt.Sha256 == item.Sha256 && receipt.Length == item.Size &&
                        receipt.FileName == item.Name && receipt.Identity.FileIndex != 0 && receipt.Identity != item.Identity &&
                        receipt.Identity.Volume == mirror.Destination.Volume);
            }
        }
        Require(state.Capture == null || state.Deleting == null);
        if (state.Capture is { } capture)
        {
            // The reserved capture is always the latest reservation: numbered exactly at the high-water mark, or, when
            // reserved before numbering began, no number exists anywhere yet.
            Require(capture.Sequence is { } own ? own == state.LastSequence : state.LastSequence == null);
            Numbered(capture.Sequence);
            Require(capture.Operation != Guid.Empty && operations.Add(capture.Operation) && Utc(capture.Started) &&
                (capture.Limit is not { } limit || (limit > 0 && limit <= Budgets.Internal.ArchiveBytes)) &&
                state.Plans.Any(p => p.Policy.Id == capture.Plan && p.Policy.Revision == capture.PolicyRevision &&
                    p.Policy.Scope == capture.Scope && p.Attempt == capture.Started));
        }
        if (state.Unresolved is { } open)
        {
            Require(open.Length is > 0 and <= 64);
            foreach (var u in open)
            {
                if (u is null) throw Invalid();
                Require(u.Kind == UnresolvedOperation.Capture || u.Sequence == null);
                Numbered(u.Sequence);
                Require(u.Bound == null || (u.Kind == UnresolvedOperation.Capture && u.Bound > 0 &&
                    u.Bound <= Budgets.Internal.ArchiveBytes && u.Reserved <= u.Bound));
                if (u.Intent is { } intent)
                    Require(u.Bound != null && intent.Version == 1 && !intent.Completed && intent.Operation == u.Operation &&
                        intent.Length == u.Reserved && intent.FileName == ManagedArtifact.NameOf(u.Operation) &&
                        intent.BackupId != Guid.Empty && intent.Identity.FileIndex != 0 && intent.Identity.Volume == state.Root.Volume &&
                        BackupFiles.IsDigest(intent.Sha256));
                else Require(u.Bound == null || u.Reserved == u.Bound);
                Require(u.Operation != Guid.Empty && operations.Add(u.Operation) && plans.Contains(u.Plan) &&
                    u.PolicyRevision > 0 && BackupFiles.IsDigest(u.Scope) && Utc(u.Since) && u.Reason is { Length: > 0 and <= 64 } &&
                    (u.Kind == UnresolvedOperation.Capture
                        ? u.Artifact == null && u.Reserved > 0 && u.Reserved <= Budgets.Internal.ArchiveBytes
                        : u.Kind == UnresolvedOperation.Removal && u.Reserved == 0 &&
                            state.Backups.Any(b => b.Id == u.Artifact && b.Format == 2 && b.Plan == u.Plan)));
            }
        }
        if (state.Deleting is { } deletion)
            Require(deletion.Operation != Guid.Empty && operations.Add(deletion.Operation) &&
                deletion.Revision == state.Revision - 1 && deletion.Reason is "count" or "bytes" or "total" &&
                state.Backups.Any(b => b.Id == deletion.Id && b.Format == 2 && !b.Pinned));
    }

    // FIN-2: a decision always names the operation it was made about; Prior keeps every operation a Retry closed.
    private static void ValidateDecision(ManagedIndex state, Mirror mirror, HashSet<Guid> operations)
    {
        if (mirror.Prior is { } prior)
        {
            Require(prior.Length is > 0 and <= Mirror.PriorLimit && mirror.Decision != null);
            foreach (var operation in prior) Require(operation != Guid.Empty && operations.Add(operation));
        }
        if (mirror.Decision is not { } d)
        {
            Require(mirror.State != MirrorState.LocalOnly);
            return;
        }
        Require(Enum.IsDefined(d.Kind) && d.Operation != Guid.Empty && d.Revision > 0 && d.Revision < state.Revision &&
            d.Attempts is >= 0 and <= 4 && Utc(d.At) && d.At != DateTimeOffset.MinValue &&
            d.Proof is MirrorDecision.None or MirrorDecision.Verified or MirrorDecision.NotPerformed or MirrorDecision.Unused
                or MirrorDecision.Unproven);
        bool closed = d.Proof is MirrorDecision.NotPerformed or MirrorDecision.Unused;
        Require(d.Kind == ExternalDecision.Retry && closed || d.Attempts == mirror.Attempts);
        bool verified = d.Proof == MirrorDecision.Verified && mirror.State == MirrorState.Verified && d.Operation == mirror.Operation;
        Require(d.Kind switch
        {
            ExternalDecision.Acknowledge => d.Proof == MirrorDecision.None && mirror.State == MirrorState.NeedsDecision &&
                d.Operation == mirror.Operation && d.Attempts == mirror.Attempts,
            ExternalDecision.KeepLocalOnly => verified || (mirror.State == MirrorState.LocalOnly && d.Operation == mirror.Operation &&
                closed) || (d.Proof == MirrorDecision.Unproven && mirror.State == MirrorState.NeedsDecision && d.Operation == mirror.Operation),
            _ => verified || (closed && d.Operation != mirror.Operation && mirror.Prior is { Length: > 0 } p && p[^1] == d.Operation &&
                mirror.State != MirrorState.LocalOnly)
        });
    }

    internal static void ValidatePlan(ManagedPlan plan)
    {
        Require(plan.Id != Guid.Empty && plan.Revision > 0 && Enum.IsDefined(plan.Mode) &&
            plan.Components.Length is > 0 and <= BackupLimits.ComponentCount && plan.Components.All(BackupAdapter.IsComponentId) &&
            plan.Versions.Length == plan.Components.Length && plan.Versions.All(v => v > 0) &&
            plan.Components.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).SequenceEqual(plan.Components) &&
            plan.Hours is >= 1 and <= 8760 && plan.Count is >= 1 and <= MaximumItems &&
            plan.Bytes is > 0 and <= TotalBudget && plan.Destination is not { FileIndex: 0 });
        if (plan.Mode == ManagedMode.Configuration)
            Require(plan.Hours == 24 && plan.Count == 10 && plan.Bytes == Budgets.GiB);
        if (plan.Mode == ManagedMode.Complete)
            Require(plan.Hours == 336 && plan.Count == 3 && plan.Bytes == 30 * Budgets.GiB);
    }

    private static bool Utc(DateTimeOffset? value) => value == null || value.Value.Offset == TimeSpan.Zero;
    internal static void Require(bool condition)
    {
        if (!condition) throw Invalid();
    }
    private static InvalidDataException Invalid() => new("Invalid managed backup evidence. No automatic repair.");
}
