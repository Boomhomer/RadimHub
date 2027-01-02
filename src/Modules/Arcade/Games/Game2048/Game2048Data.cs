using RadimHub.Contracts;

namespace RadimHub.Modules.Arcade.Game2048;

public enum Game2048Size { Grid4 = 4, Grid5 = 5 }
public enum MoveDirection { Left, Right, Up, Down }

public static class Game2048Info
{
    public const string Id = "Game2048";
    public const string Title = "2048";
    public const string Description = "Posouvání a slučování číselných dlaždic až k legendární 2048 a dál.";
    public static string Version => ComponentVersion.Of(typeof(Game2048Info));

    public static string Label(Game2048Size s) => s == Game2048Size.Grid5 ? "5×5" : "4×4";
}

public sealed record Game2048ModeStats(int GamesPlayed = 0, int Wins2048 = 0, int BestScore = 0, int BestTile = 0);

public sealed record Game2048Stats
{
    public Game2048ModeStats Grid4 { get; init; } = new();
    public Game2048ModeStats Grid5 { get; init; } = new();

    public Game2048ModeStats For(Game2048Size s) => s == Game2048Size.Grid5 ? Grid5 : Grid4;
    public Game2048Stats With(Game2048Size s, Game2048ModeStats m) => s == Game2048Size.Grid5 ? this with { Grid5 = m } : this with { Grid4 = m };
    public int TotalWon => Grid4.Wins2048 + Grid5.Wins2048;
    public int BestScoreAny => Math.Max(Grid4.BestScore, Grid5.BestScore);

    public Game2048Stats UpdateBest(Game2048Size size, int score, int maxTile, bool countGame, bool countWin)
    {
        Game2048ModeStats cur = For(size);
        Game2048ModeStats next = new(
            GamesPlayed: cur.GamesPlayed + (countGame ? 1 : 0),
            Wins2048: cur.Wins2048 + (countWin ? 1 : 0),
            BestScore: Math.Max(cur.BestScore, score),
            BestTile: Math.Max(cur.BestTile, maxTile));
        return With(size, next);
    }

    public static Game2048Stats Merge(Game2048Stats a, Game2048Stats b)
    {
        static Game2048ModeStats M(Game2048ModeStats x, Game2048ModeStats y) => new(
            Math.Max(x.GamesPlayed, y.GamesPlayed),
            Math.Max(x.Wins2048, y.Wins2048),
            Math.Max(x.BestScore, y.BestScore),
            Math.Max(x.BestTile, y.BestTile));
        return new Game2048Stats { Grid4 = M(a.Grid4, b.Grid4), Grid5 = M(a.Grid5, b.Grid5) };
    }
}

public sealed record SavedGame2048
{
    public Game2048Size Size { get; init; } = Game2048Size.Grid4;
    public int[] Cells { get; init; } = [];
    public int Score { get; init; }
    public int Moves { get; init; }
    public bool Reached2048 { get; init; }
    public bool ContinuingEndless { get; init; }
    public bool WinRecorded { get; init; }
}
