using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.ArchiveProcessing;

public enum RecoveryKind { UnpublishedStaging, PublishedAclPending, Conflict }

public sealed record RecoveryJournal(
    int Version,
    Guid Operation,
    string State,
    string ArchivePath,
    string StageRoot,
    string TargetPath,
    uint ParentVolume,
    ulong ParentIndex,
    DateTimeOffset CreatedUtc,
    ImmutableArray<StageReceipt> Receipts);

public sealed record RecoveryEntry(string JournalPath, RecoveryJournal Journal, RecoveryKind Kind, string Summary);

public sealed record RecoveryOutcome(bool Resolved, RecoveryKind Kind, string Detail);

/// <summary>
/// Persists versioned, strictly validated local extraction recovery records outside staging,
/// outside published trees, and outside Backup V2 configuration backups (AT-B-RV-01).
/// Startup <see cref="Inspect"/> only detects and classifies pending records without mutating user data;
/// <see cref="Recover"/> runs only on explicit user action and verifies object identity (Volume+Index)
/// for every single node before restoring private owner ACL or removing verified staging.
/// </summary>
public sealed class RecoveryStore
{
    public const int CurrentVersion = 1;
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };
    public string DirectoryPath { get; }

    public RecoveryStore(string directory)
    {
        DirectoryPath = Absolute(directory);
        string root = Path.GetPathRoot(DirectoryPath)!;
        var drive = new DriveInfo(root);
        Require(drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS",
            $"Úložiště zotavení musí ležet na místním pevném disku NTFS ({root}).", Problem.Unsupported);
    }

    internal string PathFor(Guid operation) => Path.Combine(DirectoryPath, $"{operation:N}.recovery.json");

    internal void Save(RecoveryJournal journal)
    {
        Directory.CreateDirectory(DirectoryPath);
        string path = PathFor(journal.Operation);
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(journal, JsonOpts);
        using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(true);
        }
        File.Move(tmp, path, overwrite: true);
    }

    internal void Remove(Guid operation)
    {
        string path = PathFor(operation);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Read-only inspection at startup: classifies pending recovery records without touching any user files.</summary>
    public ImmutableArray<RecoveryEntry> Inspect()
    {
        if (!Directory.Exists(DirectoryPath)) return [];
        var list = ImmutableArray.CreateBuilder<RecoveryEntry>();
        foreach (string file in Directory.EnumerateFiles(DirectoryPath, "*.recovery.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (!TryLoadValid(file, out var journal, out string? error))
            {
                list.Add(new(file, new(0, Guid.Empty, "Invalid", "", "", "", 0, 0, DateTimeOffset.MinValue, []),
                    RecoveryKind.Conflict, $"Neplatný záznam zotavení ({Path.GetFileName(file)}): {error}"));
                continue;
            }
            var (kind, summary) = Classify(journal!);
            list.Add(new(file, journal!, kind, summary));
        }
        return list.ToImmutable();
    }

    /// <summary>Explicit user-triggered recovery. Never deletes or replaces published data and never touches foreign objects.</summary>
    public RecoveryOutcome Recover(RecoveryEntry entry)
    {
        if (!File.Exists(entry.JournalPath))
            return new(false, RecoveryKind.Conflict, "Záznam zotavení už neexistuje.");
        if (!TryLoadValid(entry.JournalPath, out var journal, out string? error) || journal == null)
            return new(false, RecoveryKind.Conflict, $"Záznam zotavení je poškozený: {error}");

        var (kind, summary) = Classify(journal);
        if (kind == RecoveryKind.Conflict)
            return new(false, RecoveryKind.Conflict, summary);

        if (kind == RecoveryKind.PublishedAclPending)
        {
            try
            {
                RestorePublishedAcl(journal);
                File.Delete(entry.JournalPath);
                return new(true, RecoveryKind.PublishedAclPending,
                    $"Přístupová práva k publikované složce „{journal.TargetPath}“ byla bezpečně dokončena.");
            }
            catch (ArchiveError ex)
            {
                return new(false, RecoveryKind.Conflict, $"Nelze bezpečně dokončit práva ({ex.Reason}): {ex.Message}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new(false, RecoveryKind.Conflict, $"Chyba při dokončení práv: {ex.Message}");
            }
        }

        // UnpublishedStaging: remove only identity-verified owned staging nodes
        try
        {
            Stage.Recover(journal.Receipts);
            File.Delete(entry.JournalPath);
            return new(true, RecoveryKind.UnpublishedStaging,
                $"Nepublikovaný dočasný staging „{Path.GetFileName(journal.StageRoot)}“ byl bezpečně uklizen.");
        }
        catch (ArchiveError ex)
        {
            return new(false, RecoveryKind.Conflict, $"Nelze bezpečně uklidit staging ({ex.Reason}): {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, RecoveryKind.Conflict, $"Chyba při úklidu stagingu: {ex.Message}");
        }
    }

    /// <summary>Explicitly dismisses a conflicted record file without touching any user directories or files.</summary>
    public void DismissConflict(RecoveryEntry entry)
    {
        if (File.Exists(entry.JournalPath) && Within(Absolute(entry.JournalPath), DirectoryPath))
            File.Delete(entry.JournalPath);
    }

    private static (RecoveryKind Kind, string Summary) Classify(RecoveryJournal journal)
    {
        var rootReceipt = journal.Receipts[0];

        // 1. Check if the published target exists AND matches the exact root Volume+Index under the expected parent
        if (Directory.Exists(journal.TargetPath))
        {
            if (MatchesObject(journal.TargetPath, rootReceipt, journal.ParentVolume, journal.ParentIndex))
            {
                return (RecoveryKind.PublishedAclPending,
                    $"Rozbalená složka „{journal.TargetPath}“ byla publikována, ale dokončení přístupových práv bylo přerušeno.");
            }
            return (RecoveryKind.Conflict,
                $"Cílová složka „{journal.TargetPath}“ neodpovídá původně publikované identitě (pravděpodobně byla přesunuta nebo nahrazena).");
        }

        // 2. Check if the unpublished staging root still exists AND matches the exact root Volume+Index
        if (Directory.Exists(journal.StageRoot))
        {
            if (MatchesObject(journal.StageRoot, rootReceipt, journal.ParentVolume, journal.ParentIndex))
            {
                return (RecoveryKind.UnpublishedStaging,
                    $"Nepublikovaný dočasný staging pro „{Path.GetFileName(journal.TargetPath)}“ zůstal po přerušení operace.");
            }
            return (RecoveryKind.Conflict,
                $"Dočasná složka „{journal.StageRoot}“ neodpovídá uložené identitě operace.");
        }

        return (RecoveryKind.Conflict,
            $"Publikovaná složka „{journal.TargetPath}“ ani dočasný staging neexistují (složka byla pravděpodobně přesunuta, přejmenována nebo odstraněna).");
    }

    private static bool MatchesObject(string path, StageReceipt expected, uint parentVol, ulong parentIdx)
    {
        try
        {
            using var parent = Native.HoldParent(path, requireNtfs: true);
            if (parent.Id != new Native.Identity(parentVol, parentIdx)) return false;
            using var h = Native.Open(path, 0x81, expected.Directory);
            var actual = Native.Identify(h, path, expected.Directory, !expected.Directory);
            return actual == new Native.Identity(expected.Volume, expected.Index);
        }
        catch { return false; }
    }

    private static void RestorePublishedAcl(RecoveryJournal journal)
    {
        using var parent = Native.HoldParent(journal.TargetPath, requireNtfs: true);
        Require(parent.Id == new Native.Identity(journal.ParentVolume, journal.ParentIndex),
            journal.TargetPath, Problem.Conflict);

        // Phase 1: open and verify identity of EVERY receipt under TargetPath before changing any ACL
        var opened = new List<(SafeFileHandle Handle, StageReceipt Receipt)>(journal.Receipts.Length);
        try
        {
            foreach (var r in journal.Receipts)
            {
                string path = r.Relative.Length == 0 ? journal.TargetPath : Path.Combine(journal.TargetPath, r.Relative);
                var h = Native.Open(path, 0x40081, r.Directory);
                try
                {
                    var actual = Native.Identify(h, path, r.Directory, !r.Directory);
                    Require(actual == new Native.Identity(r.Volume, r.Index), path, Problem.Conflict);
                    opened.Add((h, r));
                }
                catch
                {
                    h.Dispose();
                    throw;
                }
            }

            // Phase 2: restore private owner writable ACL from leaves to root (never archive permissions)
            for (int i = opened.Count - 1; i >= 0; i--)
                Native.Protect(opened[i].Handle, readOnly: false);
        }
        finally
        {
            foreach (var item in opened) item.Handle.Dispose();
        }
    }

    private static bool TryLoadValid(string file, out RecoveryJournal? journal, out string? error)
    {
        journal = null; error = null;
        try
        {
            var data = JsonSerializer.Deserialize<RecoveryJournal>(File.ReadAllBytes(file), JsonOpts);
            if (data == null) { error = "Prázdný JSON."; return false; }
            if (data.Version != CurrentVersion) { error = $"Nepodporovaná verze {data.Version}."; return false; }
            if (data.Operation == Guid.Empty) { error = "Chybí ID operace."; return false; }
            if (data.State is not ("Staging" or "Publishing" or "PublishedAclPending")) { error = $"Neznámý stav '{data.State}'."; return false; }
            if (data.Receipts.IsDefaultOrEmpty) { error = "Chybí seznam účtenek."; return false; }
            string stageRoot = Absolute(data.StageRoot);
            string targetPath = Absolute(data.TargetPath);
            if (Path.GetFileName(stageRoot) != $".singularity-{data.Operation:N}.stage") { error = "Neplatný název stagingu."; return false; }
            var first = data.Receipts[0];
            if (first.Relative != "" || !first.Directory || first.Operation != data.Operation || first.Root != stageRoot)
            { error = "Neplatný kořenový záznam účtenky."; return false; }

            var seen = new HashSet<string>(StringComparer.Ordinal) { "" };
            for (int i = 1; i < data.Receipts.Length; i++)
            {
                var r = data.Receipts[i];
                if (r.Operation != data.Operation || r.Root != stageRoot || string.IsNullOrEmpty(r.Relative) || !seen.Add(r.Relative))
                { error = "Nekonzistentní nebo duplicitní účtenka."; return false; }
                foreach (var part in r.Relative.Split('\\')) Segment(part);
                if (!seen.Contains(Path.GetDirectoryName(r.Relative) ?? ""))
                { error = "Chybí rodičovský uzel účtenky."; return false; }
            }

            journal = data with { StageRoot = stageRoot, TargetPath = targetPath };
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }
}
