using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Modules.Arcade.Sudoku;

namespace RadimHub.Modules.Arcade.Data;

public sealed record ArcadePreferences(
    bool HighlightSameNumbers = true,
    bool HighlightConflicts = true,
    bool AutoClearNotes = true,
    bool ShowTimer = true,
    string BoardTheme = "obsidian");

public sealed record DifficultyStats(int Played = 0, int Won = 0, int? BestSeconds = null, long TotalSeconds = 0);

public sealed record SudokuStats
{
    public DifficultyStats Easy { get; init; } = new();
    public DifficultyStats Medium { get; init; } = new();
    public DifficultyStats Hard { get; init; } = new();
    public DifficultyStats Expert { get; init; } = new();
    public List<DateOnly> CompletedDailies { get; init; } = [];

    public DifficultyStats For(SudokuDifficulty difficulty) => difficulty switch
    {
        SudokuDifficulty.Easy => Easy,
        SudokuDifficulty.Medium => Medium,
        SudokuDifficulty.Hard => Hard,
        SudokuDifficulty.Expert => Expert,
        _ => Medium
    };

    public SudokuStats With(SudokuDifficulty difficulty, DifficultyStats stats) => difficulty switch
    {
        SudokuDifficulty.Easy => this with { Easy = stats },
        SudokuDifficulty.Medium => this with { Medium = stats },
        SudokuDifficulty.Hard => this with { Hard = stats },
        SudokuDifficulty.Expert => this with { Expert = stats },
        _ => this with { Medium = stats }
    };

    public int TotalWon => Easy.Won + Medium.Won + Hard.Won + Expert.Won;

    public int CurrentDailyStreak(DateOnly today)
    {
        if (CompletedDailies.Count == 0) return 0;
        var set = CompletedDailies.ToHashSet();
        DateOnly cursor = set.Contains(today) ? today : today.AddDays(-1);
        int streak = 0;
        while (set.Contains(cursor))
        {
            streak++;
            cursor = cursor.AddDays(-1);
        }
        return streak;
    }

    public SudokuStats RecordWin(SudokuDifficulty difficulty, int elapsedSeconds, DateOnly? dailyDate)
    {
        int sec = Math.Max(0, elapsedSeconds);
        DifficultyStats cur = For(difficulty);
        DifficultyStats next = new(
            Played: Math.Max(cur.Played, cur.Won) + 1,
            Won: cur.Won + 1,
            BestSeconds: cur.BestSeconds is { } b ? Math.Min(b, sec) : sec,
            TotalSeconds: cur.TotalSeconds + sec);
        List<DateOnly> dailies = [.. CompletedDailies];
        if (dailyDate is { } d && !dailies.Contains(d))
        {
            dailies.Add(d);
            dailies.Sort();
        }
        return With(difficulty, next) with { CompletedDailies = dailies };
    }

    public static SudokuStats Merge(SudokuStats local, SudokuStats incoming)
    {
        static DifficultyStats MergeDiff(DifficultyStats a, DifficultyStats b) => new(
            Played: Math.Max(a.Played, b.Played),
            Won: Math.Max(a.Won, b.Won),
            BestSeconds: (a.BestSeconds, b.BestSeconds) switch
            {
                (int x, int y) => Math.Min(x, y),
                (int x, null) => x,
                (null, int y) => y,
                _ => null
            },
            TotalSeconds: Math.Max(a.TotalSeconds, b.TotalSeconds));

        var dailies = local.CompletedDailies.Union(incoming.CompletedDailies).Order().ToList();
        return new SudokuStats
        {
            Easy = MergeDiff(local.Easy, incoming.Easy),
            Medium = MergeDiff(local.Medium, incoming.Medium),
            Hard = MergeDiff(local.Hard, incoming.Hard),
            Expert = MergeDiff(local.Expert, incoming.Expert),
            CompletedDailies = dailies
        };
    }
}

public sealed record SavedSudokuGame
{
    public SudokuDifficulty Difficulty { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? DailyDate { get; init; }
    public int[] Givens { get; init; } = [];
    public int[] Solution { get; init; } = [];
    public int[] Values { get; init; } = [];
    public ushort[] Notes { get; init; } = [];
    public int ElapsedSeconds { get; init; }
    public int Mistakes { get; init; }
    public int HintsUsed { get; init; }
}

public sealed record ArcadeDocument
{
    public const int CurrentSchema = 1;
    public int SchemaVersion { get; init; } = CurrentSchema;
    public ArcadePreferences Preferences { get; init; } = new();
    public SudokuStats SudokuStats { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedSudokuGame? ActiveSudoku { get; init; }

    public static ArcadeDocument Empty { get; } = new();

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public byte[] Encode()
    {
        Validate(this);
        return JsonSerializer.SerializeToUtf8Bytes(this, Json);
    }

    public static ArcadeDocument Decode(ReadOnlySpan<byte> bytes)
    {
        ArcadeDocument doc;
        try { doc = JsonSerializer.Deserialize<ArcadeDocument>(bytes, Json) ?? throw new InvalidDataException("Soubor Arcade je prázdný."); }
        catch (JsonException error) { throw new InvalidDataException("Soubor Arcade nelze přečíst.", error); }
        Validate(doc);
        return doc;
    }

    public static void Validate(ArcadeDocument doc)
    {
        if (doc is null) throw new InvalidDataException("Dokument Arcade chybí.");
        if (doc.SchemaVersion != CurrentSchema)
            throw new InvalidDataException($"Nepodporované schéma souboru Arcade ({doc.SchemaVersion}).");
        if (doc.Preferences is null || doc.SudokuStats is null)
            throw new InvalidDataException("Dokument Arcade neobsahuje platná data.");
        if (doc.ActiveSudoku is { } s)
        {
            if (!Enum.IsDefined(s.Difficulty)
                || s.Givens is not { Length: SudokuEngine.CellCount }
                || s.Solution is not { Length: SudokuEngine.CellCount }
                || s.Values is not { Length: SudokuEngine.CellCount }
                || s.Notes is not { Length: SudokuEngine.CellCount }
                || s.ElapsedSeconds < 0 || s.Mistakes < 0 || s.HintsUsed < 0
                || s.Givens.Any(v => v is < 0 or > 9)
                || s.Values.Any(v => v is < 0 or > 9)
                || s.Solution.Any(v => v is < 1 or > 9))
                throw new InvalidDataException("Uložená rozehraná hra Sudoku má neplatný formát.");
        }
    }
}
