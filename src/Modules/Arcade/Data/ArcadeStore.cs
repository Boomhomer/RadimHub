using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Arcade.Data;

/// <summary>Safe persistent store for Arcade (stats, preferences and active paused game) backed by DocumentFile.</summary>
public sealed class ArcadeStore
{
    public const string ComponentId = "Arcade";
    public const string FileName = "arcade.json";

    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private bool _allowed;

    public static string PathOf(string directory) => Path.Combine(directory, FileName);

    public ArcadeStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        _file = new DocumentFile(PathOf(directory));
        _enterWriter = enterWriter;
    }

    public (ArcadeDocument Document, string? Error, bool CanSave) Load()
    {
        lock (_gate)
        {
            _allowed = false;
            try
            {
                var snapshot = _file.Read();
                if (snapshot.Bytes is not { } bytes)
                {
                    _revision = snapshot.Revision;
                    _allowed = true;
                    return (ArcadeDocument.Empty, null, true);
                }
                ArcadeDocument doc = ArcadeDocument.Decode(bytes);
                _revision = snapshot.Revision;
                _allowed = true;
                return (doc, null, true);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
            {
                return (ArcadeDocument.Empty, "Data modulu Arcade nelze načíst: " + error.Message, false);
            }
        }
    }

    public ArcadeDocument ReadSnapshot()
    {
        var snapshot = _file.Read();
        return snapshot.Bytes is { } bytes ? ArcadeDocument.Decode(bytes) : ArcadeDocument.Empty;
    }

    public bool Save(ArcadeDocument document, out string? error)
    {
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Zápis dat Arcade je zablokován probíhající obnovou.";
            return false;
        }
        using (lease)
        lock (_gate)
        {
            error = null;
            if (!_allowed) { error = "Zápis dat Arcade je zablokován."; return false; }
            try
            {
                _revision = _file.Write(_revision, document.Encode());
                return true;
            }
            catch (DocumentChangedException)
            {
                _allowed = false;
                error = "Soubor Arcade byl změněn mimo aplikaci.";
                return false;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}

/// <summary>Backup V2 adapter and restore target for Arcade stats, preferences and saved game.</summary>
public static class ArcadeTransfer
{
    public const int PayloadVersion = 1;
    public const string TargetId = "arcade.data";

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create<ArcadeDocument>(
        ArcadeStore.ComponentId, PayloadVersion,
        _ => ValueTask.FromResult(new ArcadeStore(directory).ReadSnapshot()),
        ArcadeDocument.Validate);

    public static IRestoreTarget Restore(string directory) => new ArcadeTarget(directory);

    private sealed class ArcadeTarget(string directory)
        : DocumentRestoreTarget(ArcadeStore.ComponentId, ArcadeTransfer.TargetId, ArcadeStore.PathOf(directory))
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
        {
            if (input.PayloadVersion != PayloadVersion)
                throw new InvalidDataException("Nepodporovaná verze zálohy Arcade.");
            ArcadeDocument incoming;
            try
            {
                incoming = input.Payload.Deserialize<ArcadeDocument>(ArcadeDocument.Json)
                    ?? throw new InvalidDataException("Záloha Arcade je prázdná.");
            }
            catch (JsonException error) { throw new InvalidDataException("Zálohu Arcade nelze přečíst.", error); }
            ArcadeDocument.Validate(incoming);

            var (revision, bytes) = ReadCurrent();
            ArcadeDocument local = bytes is null ? ArcadeDocument.Empty : ArcadeDocument.Decode(bytes);
            ArcadeDocument next = mode == RestoreMode.Replace
                ? incoming
                : local with
                {
                    SudokuStats = SudokuStats.Merge(local.SudokuStats, incoming.SudokuStats),
                    ActiveSudoku = local.ActiveSudoku ?? incoming.ActiveSudoku,
                    MinesweeperStats = Minesweeper.MinesweeperStats.Merge(local.MinesweeperStats, incoming.MinesweeperStats),
                    ActiveMinesweeper = local.ActiveMinesweeper ?? incoming.ActiveMinesweeper,
                    Game2048Stats = Game2048.Game2048Stats.Merge(local.Game2048Stats, incoming.Game2048Stats),
                    ActiveGame2048 = local.ActiveGame2048 ?? incoming.ActiveGame2048,
                    MemoryStats = Memory.MemoryStats.Merge(local.MemoryStats, incoming.MemoryStats),
                    ActiveMemory = local.ActiveMemory ?? incoming.ActiveMemory
                };
            ArcadeDocument.Validate(next);
            return new(revision, next.Encode(),
                [new(Guid.Empty, RestoreChangeKind.Changed, $"Vyhrané hry Arcade: {local.TotalWonAllGames}", $"Vyhrané hry Arcade: {next.TotalWonAllGames}")],
                []);
        }

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => ArcadeDocument.Decode(candidate);
    }
}
