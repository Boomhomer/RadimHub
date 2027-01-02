namespace RadimHub.Modules.Arcade.Game2048;

public sealed record TileSlide(int FromRow, int FromCol, int ToRow, int ToCol, int Value, bool Merged);
public sealed record Move2048Result(bool Moved, int ScoreDelta, IReadOnlyList<TileSlide> Slides, int SpawnRow, int SpawnCol, int SpawnValue, bool JustReached2048);

/// <summary>
/// Full 2048 game engine with exact slide/merge tracking for smooth 60 FPS animations,
/// single-step undo, endless mode after 2048 and heuristic best-move hint.
/// </summary>
public sealed class Game2048Session
{
    public Game2048Size GridSize { get; }
    public int N => (int)GridSize;
    public int[] Cells { get; }
    public int Score { get; private set; }
    public int Moves { get; private set; }
    public bool Reached2048 { get; private set; }
    public bool ContinuingEndless { get; private set; }
    public bool WinRecorded { get; set; }
    public bool IsGameOver { get; private set; }
    public bool CanUndo => _undoCells is not null;
    public int MaxTile => Cells.Length > 0 ? Cells.Max() : 0;

    private int[]? _undoCells;
    private int _undoScore;
    private int _undoMoves;
    private bool _undoReached2048;
    private bool _undoContinuingEndless;
    private readonly Random _rng;

    public Game2048Session(Game2048Size size, int? seed = null)
    {
        GridSize = size;
        _rng = seed is { } s ? new Random(s) : Random.Shared;
        Cells = new int[N * N];
        SpawnTile();
        SpawnTile();
    }

    public Game2048Session(SavedGame2048 saved, int? seed = null)
    {
        GridSize = saved.Size;
        _rng = seed is { } s ? new Random(s) : Random.Shared;
        Cells = saved.Cells.Length == N * N ? [.. saved.Cells] : new int[N * N];
        Score = Math.Max(0, saved.Score);
        Moves = Math.Max(0, saved.Moves);
        Reached2048 = saved.Reached2048;
        ContinuingEndless = saved.ContinuingEndless;
        WinRecorded = saved.WinRecorded || saved.Reached2048;
        IsGameOver = !HasAnyValidMove();
    }

    public SavedGame2048 ToSaved() => new()
    {
        Size = GridSize,
        Cells = [.. Cells],
        Score = Score,
        Moves = Moves,
        Reached2048 = Reached2048,
        ContinuingEndless = ContinuingEndless,
        WinRecorded = WinRecorded
    };

    public void ContinueAfter2048() => ContinuingEndless = true;

    public bool Undo()
    {
        if (_undoCells is null) return false;
        Array.Copy(_undoCells, Cells, Cells.Length);
        Score = _undoScore;
        Moves = _undoMoves;
        Reached2048 = _undoReached2048;
        ContinuingEndless = _undoContinuingEndless;
        _undoCells = null;
        IsGameOver = !HasAnyValidMove();
        return true;
    }

    public Move2048Result Move(MoveDirection dir)
    {
        if (IsGameOver || (Reached2048 && !ContinuingEndless))
            return new(false, 0, [], -1, -1, 0, false);

        int[] snapshot = [.. Cells];
        int prevScore = Score;
        int prevMoves = Moves;
        bool prevReached2048 = Reached2048;
        bool prevContinuing = ContinuingEndless;

        var slides = new List<TileSlide>();
        int delta = 0;
        bool moved = false;
        int[] next = new int[N * N];

        for (int line = 0; line < N; line++)
        {
            // Collect non-zero tiles along this line in movement order
            var entries = new List<(int r, int c, int val)>(N);
            for (int step = 0; step < N; step++)
            {
                (int r, int c) = Coord(dir, line, step);
                int v = Cells[r * N + c];
                if (v > 0) entries.Add((r, c, v));
            }

            int writeStep = 0;
            int idx = 0;
            while (idx < entries.Count)
            {
                var a = entries[idx];
                (int tr, int tc) = Coord(dir, line, writeStep);
                if (idx + 1 < entries.Count && entries[idx + 1].val == a.val)
                {
                    var b = entries[idx + 1];
                    int mergedVal = a.val * 2;
                    next[tr * N + tc] = mergedVal;
                    delta += mergedVal;
                    slides.Add(new(a.r, a.c, tr, tc, a.val, true));
                    slides.Add(new(b.r, b.c, tr, tc, b.val, true));
                    if (a.r != tr || a.c != tc || b.r != tr || b.c != tc) moved = true;
                    idx += 2;
                }
                else
                {
                    next[tr * N + tc] = a.val;
                    slides.Add(new(a.r, a.c, tr, tc, a.val, false));
                    if (a.r != tr || a.c != tc) moved = true;
                    idx++;
                }
                writeStep++;
            }
        }

        if (!moved)
            return new(false, 0, [], -1, -1, 0, false);

        _undoCells = snapshot;
        _undoScore = prevScore;
        _undoMoves = prevMoves;
        _undoReached2048 = prevReached2048;
        _undoContinuingEndless = prevContinuing;

        Array.Copy(next, Cells, Cells.Length);
        Score += delta;
        Moves++;

        var (sr, sc, sv) = SpawnTile();
        bool justWon = false;
        if (!Reached2048 && MaxTile >= 2048)
        {
            Reached2048 = true;
            justWon = true;
        }
        IsGameOver = !HasAnyValidMove();
        return new(true, delta, slides, sr, sc, sv, justWon);
    }

    /// <summary>Suggests the best direction using a fast corner-monotonicity + empty-cells heuristic.</summary>
    public MoveDirection? SuggestBestMove()
    {
        MoveDirection? best = null;
        double bestScore = double.NegativeInfinity;
        foreach (MoveDirection dir in Enum.GetValues<MoveDirection>())
        {
            int[] copy = [.. Cells];
            if (!TrySimulate(copy, dir, out int gained)) continue;
            int empties = copy.Count(v => v == 0);
            int maxCorner = Math.Max(Math.Max(copy[0], copy[N - 1]), Math.Max(copy[(N - 1) * N], copy[N * N - 1]));
            double eval = gained * 1.4 + empties * 120.0 + (maxCorner == copy.Max() ? 400.0 : 0.0);
            if (eval > bestScore) { bestScore = eval; best = dir; }
        }
        return best;
    }

    private bool TrySimulate(int[] board, MoveDirection dir, out int gained)
    {
        gained = 0;
        bool moved = false;
        int[] next = new int[N * N];
        for (int line = 0; line < N; line++)
        {
            var vals = new List<(int r, int c, int v)>(N);
            for (int step = 0; step < N; step++)
            {
                var (r, c) = Coord(dir, line, step);
                int v = board[r * N + c];
                if (v > 0) vals.Add((r, c, v));
            }
            int w = 0, i = 0;
            while (i < vals.Count)
            {
                var (tr, tc) = Coord(dir, line, w);
                if (i + 1 < vals.Count && vals[i + 1].v == vals[i].v)
                {
                    int mv = vals[i].v * 2;
                    next[tr * N + tc] = mv;
                    gained += mv;
                    moved = true;
                    i += 2;
                }
                else
                {
                    next[tr * N + tc] = vals[i].v;
                    if (vals[i].r != tr || vals[i].c != tc) moved = true;
                    i++;
                }
                w++;
            }
        }
        if (moved) Array.Copy(next, board, board.Length);
        return moved;
    }

    private (int r, int c) Coord(MoveDirection dir, int line, int step) => dir switch
    {
        MoveDirection.Left => (line, step),
        MoveDirection.Right => (line, N - 1 - step),
        MoveDirection.Up => (step, line),
        MoveDirection.Down => (N - 1 - step, line),
        _ => (line, step)
    };

    private (int row, int col, int val) SpawnTile()
    {
        var empty = new List<int>(N * N);
        for (int i = 0; i < Cells.Length; i++)
            if (Cells[i] == 0) empty.Add(i);
        if (empty.Count == 0) return (-1, -1, 0);
        int idx = empty[_rng.Next(empty.Count)];
        int val = _rng.Next(10) == 0 ? 4 : 2;
        Cells[idx] = val;
        return (idx / N, idx % N, val);
    }

    public bool HasAnyValidMove()
    {
        for (int r = 0; r < N; r++)
        {
            for (int c = 0; c < N; c++)
            {
                int v = Cells[r * N + c];
                if (v == 0) return true;
                if (c + 1 < N && Cells[r * N + c + 1] == v) return true;
                if (r + 1 < N && Cells[(r + 1) * N + c] == v) return true;
            }
        }
        return false;
    }
}
