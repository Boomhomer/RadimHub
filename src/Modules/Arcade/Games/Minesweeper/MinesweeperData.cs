using System.Text.Json.Serialization;
using RadimHub.Contracts;

namespace RadimHub.Modules.Arcade.Minesweeper;

public enum MinesweeperDifficulty { Beginner, Intermediate, Expert }
public enum MinesweeperCellMark : byte { None = 0, Flag = 1, Question = 2 }
public enum MinesweeperStatus { Ready, Playing, Won, Lost }

public static class MinesweeperInfo
{
    public const string Id = "Minesweeper";
    public const string Title = "Hledání min";
    public const string Description = "Klasická logická hra s bezpečným prvním klikem, vlaječkami a vlnou odkrývání.";
    public static string Version => ComponentVersion.Of(typeof(MinesweeperInfo));

    public static (int Cols, int Rows, int Mines, string Label, string Subtitle) Spec(MinesweeperDifficulty d) => d switch
    {
        MinesweeperDifficulty.Beginner => (9, 9, 10, "Začátečník", "9×9 polí · 10 min · rychlý start"),
        MinesweeperDifficulty.Intermediate => (16, 16, 40, "Pokročilý", "16×16 polí · 40 min · vyvážená výzva"),
        MinesweeperDifficulty.Expert => (24, 16, 80, "Expert", "24×16 polí · 80 min · pro ostřílené"),
        _ => (9, 9, 10, "Začátečník", "9×9 polí · 10 min")
    };
}

public sealed record MinesweeperDiffStats(int Played = 0, int Won = 0, int? BestSeconds = null);

public sealed record MinesweeperStats
{
    public MinesweeperDiffStats Beginner { get; init; } = new();
    public MinesweeperDiffStats Intermediate { get; init; } = new();
    public MinesweeperDiffStats Expert { get; init; } = new();

    public MinesweeperDiffStats For(MinesweeperDifficulty d) => d switch
    {
        MinesweeperDifficulty.Beginner => Beginner,
        MinesweeperDifficulty.Intermediate => Intermediate,
        MinesweeperDifficulty.Expert => Expert,
        _ => Beginner
    };

    public MinesweeperStats With(MinesweeperDifficulty d, MinesweeperDiffStats s) => d switch
    {
        MinesweeperDifficulty.Beginner => this with { Beginner = s },
        MinesweeperDifficulty.Intermediate => this with { Intermediate = s },
        MinesweeperDifficulty.Expert => this with { Expert = s },
        _ => this with { Beginner = s }
    };

    public int TotalWon => Beginner.Won + Intermediate.Won + Expert.Won;

    public MinesweeperStats RecordResult(MinesweeperDifficulty d, bool won, int elapsedSeconds, bool recordBest = true)
    {
        MinesweeperDiffStats cur = For(d);
        int sec = Math.Max(0, elapsedSeconds);
        MinesweeperDiffStats next = new(
            Played: Math.Max(cur.Played, cur.Won) + 1,
            Won: cur.Won + (won ? 1 : 0),
            BestSeconds: won && recordBest ? (cur.BestSeconds is { } b ? Math.Min(b, sec) : sec) : cur.BestSeconds);
        return With(d, next);
    }

    public static MinesweeperStats Merge(MinesweeperStats a, MinesweeperStats b)
    {
        static MinesweeperDiffStats M(MinesweeperDiffStats x, MinesweeperDiffStats y) => new(
            Math.Max(x.Played, y.Played),
            Math.Max(x.Won, y.Won),
            (x.BestSeconds, y.BestSeconds) switch
            {
                (int p, int q) => Math.Min(p, q),
                (int p, null) => p,
                (null, int q) => q,
                _ => null
            });
        return new MinesweeperStats
        {
            Beginner = M(a.Beginner, b.Beginner),
            Intermediate = M(a.Intermediate, b.Intermediate),
            Expert = M(a.Expert, b.Expert)
        };
    }
}

public sealed record SavedMinesweeperGame
{
    public MinesweeperDifficulty Difficulty { get; init; }
    public int Cols { get; init; }
    public int Rows { get; init; }
    public int MineCount { get; init; }
    public bool Generated { get; init; }
    public bool[] Mines { get; init; } = [];
    public bool[] Revealed { get; init; } = [];
    public byte[] Marks { get; init; } = [];
    public int ElapsedSeconds { get; init; }
    public int HintsUsed { get; init; }

    [JsonIgnore]
    public int RevealedCount => Revealed.Count(r => r);
    [JsonIgnore]
    public int SafeTotal => Math.Max(1, Cols * Rows - MineCount);
}
