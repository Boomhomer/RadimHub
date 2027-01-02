using RadimHub.Contracts;

namespace RadimHub.Modules.Arcade.Memory;

public enum MemorySize { Small4x4, Classic6x4, Large6x6 }
public enum MemoryDeck { Mixed, Cooking, Technology, Ideas }

public static class MemoryInfo
{
    public const string Id = "Memory";
    public const string Title = "Pexeso";
    public const string Description = "Trénink paměti se 3D otáčením karet a čistými vektorovými motivy.";
    public static string Version => ComponentVersion.Of(typeof(MemoryInfo));

    public static (int Cols, int Rows, int Pairs, string Label, string Subtitle) Spec(MemorySize s) => s switch
    {
        MemorySize.Small4x4 => (4, 4, 8, "Malé 4×4", "8 párů · rychlá rozcvička"),
        MemorySize.Classic6x4 => (6, 4, 12, "Klasické 6×4", "12 párů · ideální vyvážená hra"),
        MemorySize.Large6x6 => (6, 6, 18, "Velké 6×6", "18 párů · pořádný test paměti"),
        _ => (6, 4, 12, "Klasické 6×4", "12 párů")
    };

    public static string DeckLabel(MemoryDeck d) => d switch
    {
        MemoryDeck.Cooking => "Vaření a potraviny",
        MemoryDeck.Technology => "Technologie a nástroje",
        MemoryDeck.Ideas => "Myšlenky a značky",
        _ => "Mix všeho"
    };
}

public sealed record MemorySizeStats(int Played = 0, int Won = 0, int? BestMoves = null, int? BestSeconds = null);

public sealed record MemoryStats
{
    public MemorySizeStats Small4x4 { get; init; } = new();
    public MemorySizeStats Classic6x4 { get; init; } = new();
    public MemorySizeStats Large6x6 { get; init; } = new();

    public MemorySizeStats For(MemorySize s) => s switch
    {
        MemorySize.Small4x4 => Small4x4,
        MemorySize.Large6x6 => Large6x6,
        _ => Classic6x4
    };

    public MemoryStats With(MemorySize s, MemorySizeStats m) => s switch
    {
        MemorySize.Small4x4 => this with { Small4x4 = m },
        MemorySize.Large6x6 => this with { Large6x6 = m },
        _ => this with { Classic6x4 = m }
    };

    public int TotalWon => Small4x4.Won + Classic6x4.Won + Large6x6.Won;

    public MemoryStats RecordWin(MemorySize s, int moves, int elapsedSeconds, bool recordBest = true)
    {
        MemorySizeStats cur = For(s);
        MemorySizeStats next = new(
            Played: Math.Max(cur.Played, cur.Won) + 1,
            Won: cur.Won + 1,
            BestMoves: recordBest ? (cur.BestMoves is { } bm ? Math.Min(bm, moves) : moves) : cur.BestMoves,
            BestSeconds: recordBest ? (cur.BestSeconds is { } bs ? Math.Min(bs, elapsedSeconds) : elapsedSeconds) : cur.BestSeconds);
        return With(s, next);
    }

    public static MemoryStats Merge(MemoryStats a, MemoryStats b)
    {
        static MemorySizeStats M(MemorySizeStats x, MemorySizeStats y) => new(
            Math.Max(x.Played, y.Played),
            Math.Max(x.Won, y.Won),
            (x.BestMoves, y.BestMoves) switch { (int p, int q) => Math.Min(p, q), (int p, null) => p, (null, int q) => q, _ => null },
            (x.BestSeconds, y.BestSeconds) switch { (int p, int q) => Math.Min(p, q), (int p, null) => p, (null, int q) => q, _ => null });
        return new MemoryStats
        {
            Small4x4 = M(a.Small4x4, b.Small4x4),
            Classic6x4 = M(a.Classic6x4, b.Classic6x4),
            Large6x6 = M(a.Large6x6, b.Large6x6)
        };
    }
}

public sealed record SavedMemoryGame
{
    public MemorySize Size { get; init; } = MemorySize.Classic6x4;
    public MemoryDeck Deck { get; init; } = MemoryDeck.Mixed;
    public string[] IconIds { get; init; } = [];
    public bool[] Matched { get; init; } = [];
    public int Moves { get; init; }
    public int ElapsedSeconds { get; init; }
    public int BestStreak { get; init; }
    public int HintsUsed { get; init; }
}
