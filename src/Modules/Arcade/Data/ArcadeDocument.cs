using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Modules.Arcade.Game2048;
using RadimHub.Modules.Arcade.Memory;
using RadimHub.Modules.Arcade.Minesweeper;
using RadimHub.Modules.Arcade.Sudoku;

namespace RadimHub.Modules.Arcade.Data;

public sealed record ArcadeDocument
{
    public const int CurrentSchema = 1;
    public int SchemaVersion { get; init; } = CurrentSchema;
    public ArcadePreferences Preferences { get; init; } = new();

    public SudokuStats SudokuStats { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedSudokuGame? ActiveSudoku { get; init; }

    public MinesweeperStats MinesweeperStats { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedMinesweeperGame? ActiveMinesweeper { get; init; }

    public Game2048Stats Game2048Stats { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedGame2048? ActiveGame2048 { get; init; }

    public MemoryStats MemoryStats { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedMemoryGame? ActiveMemory { get; init; }

    [JsonIgnore]
    public int TotalWonAllGames => SudokuStats.TotalWon + MinesweeperStats.TotalWon + Game2048Stats.TotalWon + MemoryStats.TotalWon;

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
        if (doc.Preferences is null || doc.SudokuStats is null || doc.MinesweeperStats is null || doc.Game2048Stats is null || doc.MemoryStats is null)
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
        if (doc.ActiveMinesweeper is { } m)
        {
            int n = m.Cols * m.Rows;
            if (!Enum.IsDefined(m.Difficulty) || m.Cols <= 0 || m.Rows <= 0
                || m.Mines.Length != n || m.Revealed.Length != n || m.Marks.Length != n)
                throw new InvalidDataException("Uložená rozehraná hra Hledání min má neplatný formát.");
        }
        if (doc.ActiveGame2048 is { } g2)
        {
            int sz = (int)g2.Size;
            if (!Enum.IsDefined(g2.Size) || g2.Cells.Length != sz * sz || g2.Score < 0 || g2.Moves < 0)
                throw new InvalidDataException("Uložená rozehraná hra 2048 má neplatný formát.");
        }
        if (doc.ActiveMemory is { } mem)
        {
            var spec = MemoryInfo.Spec(mem.Size);
            int n = spec.Cols * spec.Rows;
            if (!Enum.IsDefined(mem.Size) || !Enum.IsDefined(mem.Deck) || mem.IconIds.Length != n || mem.Matched.Length != n)
                throw new InvalidDataException("Uložená rozehraná hra Pexeso má neplatný formát.");
        }
    }
}
