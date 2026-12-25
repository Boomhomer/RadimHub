using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Integration;
using RadimHub.Restore;
using RadimHub.Shell.BackupV2;

namespace RadimHub.Shell;

internal enum RecoveryStatusKind { Clean, Deferred, Blocked, Unavailable }

/// <summary>
/// PLAT-S-D1: read-only snapshot of the production Recovery state derived strictly from <see cref="RestoreCoordinator.Diagnose"/>
/// and <see cref="RecoveryArtifacts.Inspect"/>. Never runs recovery, acquires editor locks, unlocks Blocked state, or deletes files.
/// </summary>
internal sealed record RecoveryDiagnosticsSnapshot(
    RecoveryStatusKind Status,
    string StatusLabel,
    string Summary,
    string Guidance,
    DateTimeOffset CheckedUtc,
    int RollbackPoints,
    int VerifiedV2Archives,
    int ActiveCount,
    int BlockedCount,
    int StagingCount,
    int UnclassifiedCount,
    Guid? OperationId,
    JournalState? JournalState,
    RecoveryAdvice Advice,
    string ReasonCode,
    string StepsSummary,
    bool CanExportVerifiedJournal);

[SupportedOSPlatform("windows")]
internal static class ShellRecoveryDiagnostics
{
    private static readonly JsonSerializerOptions SafeJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Reads Recovery status off the UI thread. Strictly read-only: never creates <c>restore.lock</c>, never runs recovery,
    /// and never modifies any file or ACL.
    /// </summary>
    internal static RecoveryDiagnosticsSnapshot Read(RecoveryLifecycle lifecycle)
    {
        var now = DateTimeOffset.UtcNow;
        var gate = lifecycle.Gate;
        if (!Directory.Exists(gate.Root) || !File.Exists(Path.Combine(gate.Root, "restore.lock")))
        {
            return new(
                Status: RecoveryStatusKind.Clean,
                StatusLabel: "Čistý (Clean)",
                Summary: "Žádná nedokončená obnova nečeká. Složka obnovy zatím neobsahuje žádnou evidenci.",
                Guidance: CleanGuidance,
                CheckedUtc: now,
                RollbackPoints: 0,
                VerifiedV2Archives: 0,
                ActiveCount: 0,
                BlockedCount: 0,
                StagingCount: 0,
                UnclassifiedCount: 0,
                OperationId: null,
                JournalState: null,
                Advice: RecoveryAdvice.None,
                ReasonCode: "Clean",
                StepsSummary: "",
                CanExportVerifiedJournal: false);
        }

        RecoveryReport? report = null;
        IReadOnlyList<RecoveryArtifact>? artifacts = null;
        bool sharingFailure = false;
        try
        {
            report = lifecycle.Coordinator.Diagnose();
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
        {
            sharingFailure = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or JsonException)
        {
            report = null;
        }

        try
        {
            artifacts = RecoveryArtifacts.Inspect(gate);
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
        {
            sharingFailure = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or JsonException)
        {
            artifacts = null;
        }

        int rollbackPoints = artifacts?.Count(a => a.Kind == RecoveryArtifactKind.Completed) ?? 0;
        int verifiedV2 = artifacts?.Count(a => a.Kind == RecoveryArtifactKind.VerifiedV2Archive) ?? 0;
        int active = artifacts?.Count(a => a.Kind == RecoveryArtifactKind.ActiveEvidence) ?? 0;
        int blocked = artifacts?.Count(a => a.Kind == RecoveryArtifactKind.Blocked) ?? 0;
        int staging = artifacts?.Count(a => a.Kind == RecoveryArtifactKind.Staging) ?? 0;
        int unclassified = artifacts?.Count(a => a.Kind == RecoveryArtifactKind.Unclassified) ?? 0;

        RecoveryStatusKind status;
        if (sharingFailure || report?.Reason == "SharingViolation")
            status = RecoveryStatusKind.Deferred;
        else if (report is null)
            status = RecoveryStatusKind.Unavailable;
        else if (report.Reason == "Clean" && report.Advice == RecoveryAdvice.None && report.Operation is null && blocked == 0 && active == 0)
            status = RecoveryStatusKind.Clean;
        else if (report.State == JournalState.Blocked || report.Advice == RecoveryAdvice.ExpertReview || blocked > 0)
            status = RecoveryStatusKind.Blocked;
        else if (report.Advice == RecoveryAdvice.RetryAfterUnlock || active > 0)
            status = RecoveryStatusKind.Deferred;
        else
            status = RecoveryStatusKind.Unavailable;

        string statusLabel = status switch
        {
            RecoveryStatusKind.Clean => "Čistý (Clean)",
            RecoveryStatusKind.Deferred => "Dočasně odloženo (Deferred)",
            RecoveryStatusKind.Blocked => "Zablokováno (Blocked)",
            _ => "Nedostupné (nelze ověřit)"
        };

        string stepsSummary = report is { Steps.Length: > 0 } ? DiagnosticsPage.Describe(report) : "";
        var summary = new StringBuilder();
        summary.Append("Stav obnovy  •  ").Append(statusLabel);
        summary.AppendLine();
        summary.Append($"Dostupné body návratu  •  {rollbackPoints + verifiedV2} (klasické: {rollbackPoints}, ověřené V2: {verifiedV2})");
        summary.AppendLine();
        summary.Append($"Nedokončené operace  •  aktivní: {active}, blokované: {blocked}, přípravy (staging): {staging}");
        if (unclassified > 0)
        {
            summary.AppendLine();
            summary.Append($"Nezařazené položky ve složce Recovery  •  {unclassified} (zahrnuje zámek restore.lock či neznámé položky; nemažte)");
        }
        if (report is { Operation: Guid op, State: JournalState js })
        {
            summary.AppendLine();
            summary.Append($"Evidovaná operace  •  {op:N} ({js})");
        }
        if (!string.IsNullOrWhiteSpace(stepsSummary) && status != RecoveryStatusKind.Clean)
        {
            summary.AppendLine();
            summary.Append(stepsSummary);
        }

        string guidance = status switch
        {
            RecoveryStatusKind.Clean => CleanGuidance,
            RecoveryStatusKind.Deferred => DeferredGuidance,
            RecoveryStatusKind.Blocked => BlockedGuidance,
            _ => UnavailableGuidance
        };

        bool canExportVerified = report is { Operation: not null, Steps.Length: > 0 };
        return new(
            Status: status,
            StatusLabel: statusLabel,
            Summary: summary.ToString(),
            Guidance: guidance,
            CheckedUtc: now,
            RollbackPoints: rollbackPoints,
            VerifiedV2Archives: verifiedV2,
            ActiveCount: active,
            BlockedCount: blocked,
            StagingCount: staging,
            UnclassifiedCount: unclassified,
            OperationId: report?.Operation,
            JournalState: report?.State,
            Advice: report?.Advice ?? RecoveryAdvice.None,
            ReasonCode: report?.Reason ?? (sharingFailure ? "SharingViolation" : "Unavailable"),
            StepsSummary: stepsSummary,
            CanExportVerifiedJournal: canExportVerified);
    }

    /// <summary>
    /// Safe read-only diagnostic export. When a verified Recovery journal exists, delegates directly to
    /// <see cref="RestoreCoordinator.ExportDiagnostic"/> (exporting only verified fingerprints and status codes).
    /// Otherwise writes a strictly sanitized status-code summary JSON (no paths, no user/machine names, no private payloads).
    /// Refuses exporting into the Recovery folder or any live restore target.
    /// </summary>
    internal static string ExportSafeDiagnostic(RecoveryLifecycle lifecycle, RecoveryDiagnosticsSnapshot snapshot, string destinationFolder)
    {
        if (string.IsNullOrWhiteSpace(destinationFolder) || !Path.IsPathFullyQualified(destinationFolder))
            throw new InvalidDataException("Vyberte platnou cílovou složku na místním disku.");

        string fullDest = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationFolder));
        string fullRecovery = Path.TrimEndingDirectorySeparator(Path.GetFullPath(lifecycle.Gate.Root));
        string? dataRoot = Path.GetDirectoryName(fullRecovery);
        if (Overlaps(fullDest, fullRecovery) || (dataRoot is not null && Overlaps(fullDest, dataRoot)))
            throw new InvalidDataException("Diagnostiku nelze exportovat do složky Recovery ani do datové složky RadimNexusu.");

        string exportDir = Path.Combine(fullDest, "RadimNexus-diagnostika-obnovy");
        RestoreGate.EnsurePrivateRoot(exportDir);

        if (snapshot.CanExportVerifiedJournal)
        {
            return lifecycle.Coordinator.ExportDiagnostic(exportDir);
        }

        var payload = new
        {
            schema = 1,
            exportedUtc = DateTimeOffset.UtcNow,
            checkedUtc = snapshot.CheckedUtc,
            status = snapshot.Status.ToString(),
            reasonCode = snapshot.ReasonCode,
            advice = snapshot.Advice.ToString(),
            operationId = snapshot.OperationId,
            journalState = snapshot.JournalState?.ToString(),
            artifacts = new
            {
                rollbackPoints = snapshot.RollbackPoints,
                verifiedV2Archives = snapshot.VerifiedV2Archives,
                active = snapshot.ActiveCount,
                blocked = snapshot.BlockedCount,
                staging = snapshot.StagingCount,
                unclassified = snapshot.UnclassifiedCount
            },
            note = "Read-only Recovery diagnostic summary without user paths, names, or document contents."
        };
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, SafeJson);
        string file = Path.Combine(exportDir, $"recovery-diagnostic-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..8]}.json");
        using var output = LocalBackupFile.CreateOwned(file);
        output.Write(bytes);
        output.Flush(true);
        return file;
    }

    private static bool Overlaps(string a, string b)
    {
        string na = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a));
        string nb = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));
        return string.Equals(na, nb, StringComparison.OrdinalIgnoreCase)
            || na.StartsWith(nb + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || nb.StartsWith(na + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    internal const string CleanGuidance =
        "Diagnostika je pouze pro čtení: nic neodemyká, nespouští zotavení ani nemaže soubory. " +
        "Stav je čistý, všechna úložiště lze běžně používat. Dokončené body návratu (completed-…) slouží jako ochranná pojistka po obnově.";

    internal const string DeferredGuidance =
        "Stav Deferred: zotavení přerušené obnovy je dočasně blokováno jiným procesem nebo zámkem souboru.\r\n" +
        "1. Zavřete všechny instance RadimNexusu (i v jiných relacích Windows).\r\n" +
        "2. Zavřete programy, které mohou držet otevřené soubory v datové složce (SQLite prohlížeče, synchronizace, náhled).\r\n" +
        "3. Spusťte RadimNexus znovu – zotavení proběhne automaticky. Pokud stav přetrvá i po restartu Windows, postupujte jako u stavu Blocked.";

    internal const string BlockedGuidance =
        "Stav Blocked: přerušenou obnovu nelze bezpečně automaticky dokončit. RadimNexus záměrně blokuje zápisy a neprovádí nucené odemčení.\r\n" +
        "1. Nic ve složce Recovery ani v datech modulů nemažte, nepřesouvejte ani nepřejmenovávejte.\r\n" +
        "2. Exportujte diagnostiku obnovy (obsahuje jen stavové kódy a otisky bez soukromých dat).\r\n" +
        "3. Zavřete RadimNexus, zálohujte celou datovou složku jako pojistku a postupujte podle provozního postupu docs/RECOVERY_OPERATIONS.md.";

    internal const string UnavailableGuidance =
        "Stav složky Recovery se nepodařilo bezpečně ověřit. Zkontrolujte dostupnost místního disku NTFS a oprávnění složky Recovery; " +
        "žádné soubory nemažte a postupujte podle docs/RECOVERY_OPERATIONS.md.";
}
