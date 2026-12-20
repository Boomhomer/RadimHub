using System.Text;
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
    ImmutableArray<StageReceipt> Receipts,
    ImmutableArray<string> UnresolvedIntents = default);

public sealed record RecoveryEntry(string JournalPath, RecoveryJournal Journal, RecoveryKind Kind, string Summary);

public sealed record RecoveryInspection(ImmutableArray<RecoveryEntry> Entries, string? StoreError)
{
    public bool HasError => !string.IsNullOrEmpty(StoreError);
    public bool IsClean => !HasError && Entries.Length == 0;
}

public sealed record RecoveryOutcome(bool Resolved, RecoveryKind Kind, string Detail);

/// <summary>
/// Persists versioned, append-only NDJSON extraction recovery journals outside staging,
/// outside published trees, and outside Backup V2 configuration backups (AT-B-RV-01 / AT-C-RV-01 / AT-C-RV-02).
/// Every staging object is logged incrementally (Intent before create, Node with Volume+Index immediately after create)
/// in O(1) per entry without rewriting the journal. Startup inspection is strictly read-only and never hides store errors.
/// Recovery is repeatable after interruption, verifies object identity (Volume+Index) for every node,
/// never uses unverified recursive deletion, and defers conflicted journals safely without losing their original content.
/// </summary>
public sealed class RecoveryStore
{
    public const int CurrentVersion = 2;
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };
    public string DirectoryPath { get; }
    public string DeferredDirectoryPath => Path.Combine(DirectoryPath, "Deferred");

    public RecoveryStore(string directory)
    {
        DirectoryPath = Absolute(directory);
        string root = Path.GetPathRoot(DirectoryPath)!;
        var drive = new DriveInfo(root);
        Require(drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS",
            $"Úložiště zotavení musí ležet na místním pevném disku NTFS ({root}).", Problem.Unsupported);
    }

    internal string PathFor(Guid operation) => Path.Combine(DirectoryPath, $"{operation:N}.recovery.log");

    internal JournalWriter Begin(Guid operation, string archivePath, string stageRoot, string targetPath, Native.Identity parentId)
    {
        Directory.CreateDirectory(DirectoryPath);
        string path = PathFor(operation);
        return new JournalWriter(path, operation, archivePath, stageRoot, targetPath, parentId);
    }

    internal void Remove(Guid operation)
    {
        string path = PathFor(operation);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Read-only inspection distinguishing clean state, pending recovery, and store inspection errors (AT-C-RV-02).</summary>
    public RecoveryInspection InspectDetailed()
    {
        try
        {
            if (!Directory.Exists(DirectoryPath))
                return new([], null);

            var list = ImmutableArray.CreateBuilder<RecoveryEntry>();
            var files = Directory.EnumerateFiles(DirectoryPath, "*.recovery.log")
                .Concat(Directory.EnumerateFiles(DirectoryPath, "*.recovery.json"))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

            foreach (string file in files)
            {
                if (!TryLoadValid(file, out var journal, out string? error))
                {
                    list.Add(new(file, new(0, Guid.Empty, "Invalid", "", "", "", 0, 0, DateTimeOffset.MinValue, [], []),
                        RecoveryKind.Conflict, $"Neplatný nebo poškozený záznam zotavení ({Path.GetFileName(file)}): {error}"));
                    continue;
                }
                var (kind, summary) = Classify(journal!);
                list.Add(new(file, journal!, kind, summary));
            }
            return new(list.ToImmutable(), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArchiveError)
        {
            return new([], $"Nelze zkontrolovat úložiště zotavení ({DirectoryPath}): {ex.Message}");
        }
    }

    /// <summary>Compatibility read-only inspection returning entries (throws on store error).</summary>
    public ImmutableArray<RecoveryEntry> Inspect()
    {
        var result = InspectDetailed();
        if (result.HasError) throw new IOException(result.StoreError);
        return result.Entries;
    }

    /// <summary>Explicit user-triggered recovery. Repeatable after interruption; never deletes published data or foreign objects.</summary>
    public RecoveryOutcome Recover(RecoveryEntry entry) => RecoverInternal(entry, null);

    internal RecoveryOutcome RecoverInternal(RecoveryEntry entry, Action<string>? hook)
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
                RestorePublishedAcl(journal, hook);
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

        // UnpublishedStaging: mark CleaningStaging durably first so interrupted recovery is safely repeatable.
        try
        {
            bool wasCleaning = journal.State == "CleaningStaging";
            if (!wasCleaning)
                AppendStateLine(entry.JournalPath, "CleaningStaging");

            if (Directory.Exists(journal.StageRoot))
            {
                Stage.Recover(journal.Receipts, allowMissingLeaves: wasCleaning, onBeforeDelete: hook);
            }
            else if (!wasCleaning)
            {
                return new(false, RecoveryKind.Conflict,
                    $"Dočasná složka „{journal.StageRoot}“ před úklidem zmizela; záznam byl zachován jako konflikt.");
            }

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

    /// <summary>
    /// Safely defers a conflicted journal file into <see cref="DeferredDirectoryPath"/> preserving its exact original bytes
    /// without touching any user directories or files (AT-C-RV-02).
    /// </summary>
    public string DeferConflict(RecoveryEntry entry)
    {
        string src = Absolute(entry.JournalPath);
        Require(Within(src, DirectoryPath) && !Within(src, DeferredDirectoryPath),
            "Konfliktní záznam neleží v aktivním úložišti zotavení.", Problem.Conflict);
        Require(File.Exists(src), "Konfliktní záznam už neexistuje.", Problem.Io);

        Directory.CreateDirectory(DeferredDirectoryPath);
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmssfff");
        string name = Path.GetFileName(src);
        string dest = Path.Combine(DeferredDirectoryPath, $"{stamp}_{name}");
        int suffix = 2;
        while (File.Exists(dest))
            dest = Path.Combine(DeferredDirectoryPath, $"{stamp}_{suffix++}_{name}");

        File.Move(src, dest, overwrite: false);
        return dest;
    }

    /// <summary>Explicitly dismisses a conflicted record by deferring it (preserves original content).</summary>
    public void DismissConflict(RecoveryEntry entry)
    {
        if (File.Exists(entry.JournalPath) && Within(Absolute(entry.JournalPath), DirectoryPath))
            DeferConflict(entry);
    }

    private static (RecoveryKind Kind, string Summary) Classify(RecoveryJournal journal)
    {
        var unresolved = journal.UnresolvedIntents.IsDefault ? ImmutableArray<string>.Empty : journal.UnresolvedIntents;

        // If root receipt was never recorded, we cannot prove ownership of any on-disk object.
        if (journal.Receipts.IsDefaultOrEmpty)
        {
            bool exists = Directory.Exists(journal.StageRoot) || Directory.Exists(journal.TargetPath);
            return (RecoveryKind.Conflict, exists
                ? $"Záznam pro „{Path.GetFileName(journal.TargetPath)}“ byl přerušen před zapsáním identity kořenové složky; objekt nelze bezpečně ověřit."
                : $"Záznam pro „{Path.GetFileName(journal.TargetPath)}“ neobsahuje žádné potvrzené identity objektů.");
        }

        var rootReceipt = journal.Receipts[0];

        // 1. Check if the published target exists AND matches the exact root Volume+Index under the expected parent
        if (Directory.Exists(journal.TargetPath))
        {
            if (unresolved.Length > 0)
                return (RecoveryKind.Conflict,
                    $"Záznam pro „{journal.TargetPath}“ obsahuje nepotvrzené objekty ({unresolved.Length}); automatické zotavení bylo zablokováno.");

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
            if (!MatchesObject(journal.StageRoot, rootReceipt, journal.ParentVolume, journal.ParentIndex))
                return (RecoveryKind.Conflict,
                    $"Dočasná složka „{journal.StageRoot}“ neodpovídá uložené identitě operace.");

            // If any unresolved intent exists on disk OR any staging directory contains an unrecorded child -> Conflict!
            foreach (string rel in unresolved)
            {
                string p = rel.Length == 0 ? journal.StageRoot : Path.Combine(journal.StageRoot, rel);
                if (File.Exists(p) || Directory.Exists(p))
                    return (RecoveryKind.Conflict,
                        $"V dočasné složce „{Path.GetFileName(journal.StageRoot)}“ byl nalezen objekt „{rel}“ bez potvrzené identity; složka i záznam zůstávají zachovány.");
            }

            if (HasUnrecordedChildren(journal.StageRoot, journal.Receipts))
                return (RecoveryKind.Conflict,
                    $"Dočasná složka „{Path.GetFileName(journal.StageRoot)}“ obsahuje neevidované položky bez potvrzené identity; automatický úklid byl odmítnut.");

            return (RecoveryKind.UnpublishedStaging,
                journal.State == "CleaningStaging"
                    ? $"Přerušený úklid nepublikovaného stagingu pro „{Path.GetFileName(journal.TargetPath)}“ lze bezpečně dokončit."
                    : $"Nepublikovaný dočasný staging pro „{Path.GetFileName(journal.TargetPath)}“ zůstal po přerušení operace.");
        }

        // 3. If recovery already finished removing staging in CleaningStaging state and crashed before deleting the journal file
        if (journal.State == "CleaningStaging" && unresolved.Length == 0)
        {
            return (RecoveryKind.UnpublishedStaging,
                $"Úklid dočasného stagingu pro „{Path.GetFileName(journal.TargetPath)}“ již byl dokončen, zbývá odstranit záznam zotavení.");
        }

        return (RecoveryKind.Conflict,
            $"Publikovaná složka „{journal.TargetPath}“ ani dočasný staging neexistují (složka byla pravděpodobně přesunuta, přejmenována nebo odstraněna).");
    }

    private static bool HasUnrecordedChildren(string stageRoot, ImmutableArray<StageReceipt> receipts)
    {
        var known = new HashSet<string>(receipts.Select(r => r.Relative), StringComparer.Ordinal);
        foreach (var r in receipts)
        {
            if (!r.Directory) continue;
            string dirPath = r.Relative.Length == 0 ? stageRoot : Path.Combine(stageRoot, r.Relative);
            if (!Directory.Exists(dirPath)) continue;
            try
            {
                foreach (string child in Directory.EnumerateFileSystemEntries(dirPath))
                {
                    string rel = Path.GetRelativePath(stageRoot, child);
                    if (!known.Contains(rel)) return true;
                }
            }
            catch { return true; }
        }
        return false;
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

    private static void RestorePublishedAcl(RecoveryJournal journal, Action<string>? hook)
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

            // Phase 2: restore private owner writable ACL from leaves to root (repeatable / idempotent)
            for (int i = opened.Count - 1; i >= 0; i--)
            {
                hook?.Invoke("acl:" + opened[i].Receipt.Relative);
                Native.Protect(opened[i].Handle, readOnly: false);
            }
        }
        finally
        {
            foreach (var item in opened) item.Handle.Dispose();
        }
    }

    private static void AppendStateLine(string journalPath, string state)
    {
        byte[] line = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new StateRec("S", state), JsonOpts) + "\n");
        using var fs = new FileStream(journalPath, FileMode.Append, FileAccess.Write, FileShare.Read);
        fs.Write(line, 0, line.Length);
        fs.Flush(true);
    }

    private static bool TryLoadValid(string file, out RecoveryJournal? journal, out string? error)
    {
        journal = null; error = null;
        try
        {
            if (file.EndsWith(".recovery.json", StringComparison.OrdinalIgnoreCase))
            {
                error = "Starší formát žurnálu v1 neobsahuje průběžnou evidenci objektů; vyžaduje ruční posouzení.";
                return false;
            }

            byte[] raw = File.ReadAllBytes(file);
            if (raw.Length == 0) { error = "Prázdný žurnál."; return false; }
            if (raw[^1] != (byte)'\n') { error = "Neúplný (zkrácený) konec žurnálu bez zakončení řádku."; return false; }

            string text = Encoding.UTF8.GetString(raw);
            string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) { error = "Žurnál neobsahuje žádné záznamy."; return false; }

            Guid op = Guid.Empty;
            string archivePath = "", stageRoot = "", targetPath = "", state = "Initializing";
            uint parentVol = 0; ulong parentIdx = 0;
            DateTimeOffset createdUtc = DateTimeOffset.MinValue;
            var receipts = ImmutableArray.CreateBuilder<StageReceipt>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var intents = new Dictionary<string, bool>(StringComparer.Ordinal);
            bool hasHeader = false;

            for (int idx = 0; idx < lines.Length; idx++)
            {
                using var doc = JsonDocument.Parse(lines[idx]);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out var tProp) || tProp.ValueKind != JsonValueKind.String)
                { error = $"Neplatný záznam na řádku {idx + 1}."; return false; }

                string kind = tProp.GetString()!;
                if (idx == 0)
                {
                    if (kind != "H") { error = "Chybí hlavička žurnálu."; return false; }
                    int ver = root.GetProperty("v").GetInt32();
                    if (ver != CurrentVersion) { error = $"Nepodporovaná verze žurnálu {ver}."; return false; }
                    op = Guid.Parse(root.GetProperty("op").GetString()!);
                    if (op == Guid.Empty) { error = "Chybí ID operace."; return false; }
                    archivePath = root.GetProperty("archive").GetString() ?? "";
                    stageRoot = Absolute(root.GetProperty("stage").GetString()!);
                    targetPath = Absolute(root.GetProperty("target").GetString()!);
                    if (Path.GetFileName(stageRoot) != $".singularity-{op:N}.stage") { error = "Neplatný název stagingu."; return false; }
                    parentVol = root.GetProperty("pVol").GetUInt32();
                    parentIdx = root.GetProperty("pIdx").GetUInt64();
                    createdUtc = root.GetProperty("utc").GetDateTimeOffset();
                    hasHeader = true;
                }
                else if (kind == "I")
                {
                    string rel = root.GetProperty("rel").GetString()!;
                    bool dir = root.GetProperty("dir").GetBoolean();
                    if (rel.Length > 0) foreach (var part in rel.Split('\\')) Segment(part);
                    intents[rel] = dir;
                }
                else if (kind == "N")
                {
                    string rel = root.GetProperty("rel").GetString()!;
                    bool dir = root.GetProperty("dir").GetBoolean();
                    uint vol = root.GetProperty("vol").GetUInt32();
                    ulong fIdx = root.GetProperty("idx").GetUInt64();
                    if (receipts.Count == 0)
                    {
                        if (rel != "" || !dir) { error = "Neplatný kořenový záznam účtenky."; return false; }
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(rel)) { error = "Prázdná relativní cesta uvnitř žurnálu."; return false; }
                        foreach (var part in rel.Split('\\')) Segment(part);
                        if (!seen.Contains(Path.GetDirectoryName(rel) ?? ""))
                        { error = $"Chybí rodičovský uzel pro „{rel}“."; return false; }
                    }
                    if (!seen.Add(rel)) { error = $"Duplicitní účtenka pro „{rel}“."; return false; }
                    intents.Remove(rel);
                    receipts.Add(new StageReceipt(op, stageRoot, rel, dir, vol, fIdx));
                }
                else if (kind == "S")
                {
                    string nextState = root.GetProperty("state").GetString()!;
                    if (nextState is not ("Staging" or "Publishing" or "PublishedAclPending" or "CleaningStaging"))
                    { error = $"Neznámý stav „{nextState}“."; return false; }
                    state = nextState;
                }
                else
                {
                    error = $"Neznámý typ záznamu „{kind}“ na řádku {idx + 1}.";
                    return false;
                }
            }

            if (!hasHeader) { error = "Chybí hlavička žurnálu."; return false; }

            journal = new RecoveryJournal(
                CurrentVersion, op, state, archivePath, stageRoot, targetPath,
                parentVol, parentIdx, createdUtc, receipts.ToImmutable(), [.. intents.Keys]);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    private sealed record HeaderRec(string t, int v, string op, string archive, string stage, string target, uint pVol, ulong pIdx, DateTimeOffset utc);
    private sealed record IntentRec(string t, string rel, bool dir);
    private sealed record NodeRec(string t, string rel, bool dir, uint vol, ulong idx);
    private sealed record StateRec(string t, string state);

    internal sealed class JournalWriter : IDisposable
    {
        private readonly FileStream _fs;

        public JournalWriter(string path, Guid op, string archivePath, string stageRoot, string targetPath, Native.Identity parentId)
        {
            _fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096);
            WriteLine(new HeaderRec("H", CurrentVersion, op.ToString("N"), archivePath, stageRoot, targetPath, parentId.Volume, parentId.Index, DateTimeOffset.UtcNow), flushToDisk: true);
        }

        public void RecordIntent(string relative, bool directory) =>
            WriteLine(new IntentRec("I", relative, directory), flushToDisk: relative.Length == 0);

        public void RecordNode(StageReceipt receipt) =>
            WriteLine(new NodeRec("N", receipt.Relative, receipt.Directory, receipt.Volume, receipt.Index), flushToDisk: receipt.Relative.Length == 0);

        public void RecordState(string state) =>
            WriteLine(new StateRec("S", state), flushToDisk: true);

        private void WriteLine<T>(T rec, bool flushToDisk)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(rec, JsonOpts) + "\n");
            _fs.Write(bytes, 0, bytes.Length);
            _fs.Flush(flushToDisk);
        }

        public void Dispose() => _fs.Dispose();
    }
}
