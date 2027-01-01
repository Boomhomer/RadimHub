using System.Text.Json;
using System.Text.Json.Serialization;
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
