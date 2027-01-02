namespace RadimHub.Modules.Arcade.Minesweeper;

/// <summary>
/// Full Minesweeper engine with guaranteed safe 3×3 opening zone on first click,
/// BFS reveal wave distances for smooth animations, chord-reveal, flagging and safe hints.
/// </summary>
public sealed class MinesweeperGame
{
    public MinesweeperDifficulty Difficulty { get; }
    public int Cols { get; }
    public int Rows { get; }
    public int MineCount { get; }
    public int TotalCells => Cols * Rows;
    public int SafeCells => TotalCells - MineCount;

    public bool Generated { get; private set; }
    public bool[] Mines { get; }
    public bool[] Revealed { get; }
    public byte[] Marks { get; }
    public int[] Adjacent { get; }

    public MinesweeperStatus Status { get; private set; } = MinesweeperStatus.Ready;
    public bool Paused { get; set; }
    public bool FlagMode { get; set; }
    public int ElapsedSeconds { get; set; }
    public int HintsUsed { get; private set; }
    public int ExplodedIndex { get; private set; } = -1;

    private readonly int? _seed;

    public MinesweeperGame(MinesweeperDifficulty difficulty, int? seed = null)
    {
        Difficulty = difficulty;
        _seed = seed;
        var spec = MinesweeperInfo.Spec(difficulty);
        Cols = spec.Cols;
        Rows = spec.Rows;
        MineCount = spec.Mines;
        Mines = new bool[TotalCells];
        Revealed = new bool[TotalCells];
        Marks = new byte[TotalCells];
        Adjacent = new int[TotalCells];
    }

    public MinesweeperGame(SavedMinesweeperGame saved)
    {
        Difficulty = saved.Difficulty;
        Cols = saved.Cols;
        Rows = saved.Rows;
        MineCount = saved.MineCount;
        Generated = saved.Generated;
        Mines = [.. saved.Mines];
        Revealed = [.. saved.Revealed];
        Marks = [.. saved.Marks];
        Adjacent = new int[TotalCells];
        ElapsedSeconds = Math.Max(0, saved.ElapsedSeconds);
        HintsUsed = Math.Max(0, saved.HintsUsed);
        if (Generated) RecomputeAdjacent();
        Status = Revealed.Any(r => r) ? MinesweeperStatus.Playing : MinesweeperStatus.Ready;
    }

    public int FlagCount => Marks.Count(m => m == (byte)MinesweeperCellMark.Flag);
    public int RemainingMines => MineCount - FlagCount;
    public int RevealedCount => Revealed.Count(r => r);
    public bool IsFinished => Status is MinesweeperStatus.Won or MinesweeperStatus.Lost;

    public SavedMinesweeperGame ToSaved() => new()
    {
        Difficulty = Difficulty,
        Cols = Cols,
        Rows = Rows,
        MineCount = MineCount,
        Generated = Generated,
        Mines = [.. Mines],
        Revealed = [.. Revealed],
        Marks = [.. Marks],
        ElapsedSeconds = ElapsedSeconds,
        HintsUsed = HintsUsed
    };

    public IEnumerable<int> Neighbors(int index)
    {
        int r = index / Cols, c = index % Cols;
        for (int dr = -1; dr <= 1; dr++)
        {
            int nr = r + dr;
            if (nr < 0 || nr >= Rows) continue;
            for (int dc = -1; dc <= 1; dc++)
            {
                if (dr == 0 && dc == 0) continue;
                int nc = c + dc;
                if (nc >= 0 && nc < Cols) yield return nr * Cols + nc;
            }
        }
    }

    private void PlaceMines(int safeIndex)
    {
        var excluded = new HashSet<int> { safeIndex };
        foreach (int n in Neighbors(safeIndex)) excluded.Add(n);
        if (TotalCells - excluded.Count < MineCount)
        {
            excluded.Clear();
            excluded.Add(safeIndex);
        }

        var candidates = new List<int>(TotalCells);
        for (int i = 0; i < TotalCells; i++)
            if (!excluded.Contains(i)) candidates.Add(i);

        Random rng = _seed is { } s ? new Random(s) : Random.Shared;
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }

        Array.Clear(Mines);
        for (int i = 0; i < Math.Min(MineCount, candidates.Count); i++)
            Mines[candidates[i]] = true;

        RecomputeAdjacent();
        Generated = true;
    }

    private void RecomputeAdjacent()
    {
        Array.Clear(Adjacent);
        for (int i = 0; i < TotalCells; i++)
        {
            if (Mines[i]) continue;
            int count = 0;
            foreach (int n in Neighbors(i))
                if (Mines[n]) count++;
            Adjacent[i] = count;
        }
    }

    /// <summary>Reveals a cell (and flood-fills zeros). Returns list of (cellIndex, bfsDistance) for wave animation.</summary>
    public List<(int Index, int Distance)> Reveal(int index)
    {
        var opened = new List<(int, int)>();
        if (Paused || IsFinished || index < 0 || index >= TotalCells) return opened;
        if (Revealed[index] || Marks[index] == (byte)MinesweeperCellMark.Flag) return opened;

        if (!Generated) PlaceMines(index);
        if (Status == MinesweeperStatus.Ready) Status = MinesweeperStatus.Playing;

        if (Mines[index])
        {
            Revealed[index] = true;
            ExplodedIndex = index;
            Status = MinesweeperStatus.Lost;
            opened.Add((index, 0));
            return opened;
        }

        var queue = new Queue<(int Idx, int Dist)>();
        Revealed[index] = true;
        Marks[index] = (byte)MinesweeperCellMark.None;
        queue.Enqueue((index, 0));
        opened.Add((index, 0));

        while (queue.Count > 0)
        {
            var (cur, dist) = queue.Dequeue();
            if (Adjacent[cur] != 0) continue;
            foreach (int n in Neighbors(cur))
            {
                if (Revealed[n] || Mines[n] || Marks[n] == (byte)MinesweeperCellMark.Flag) continue;
                Revealed[n] = true;
                Marks[n] = (byte)MinesweeperCellMark.None;
                queue.Enqueue((n, dist + 1));
                opened.Add((n, dist + 1));
            }
        }

        CheckVictory();
        return opened;
    }

    /// <summary>Chord-click on an already revealed numbered cell when surrounding flags match its number.</summary>
    public List<(int Index, int Distance)> ChordReveal(int index)
    {
        var opened = new List<(int, int)>();
        if (Paused || IsFinished || index < 0 || index >= TotalCells) return opened;
        if (!Revealed[index] || Adjacent[index] <= 0) return opened;

        int flags = 0;
        foreach (int n in Neighbors(index))
            if (Marks[n] == (byte)MinesweeperCellMark.Flag) flags++;
        if (flags != Adjacent[index]) return opened;

        foreach (int n in Neighbors(index))
        {
            if (Revealed[n] || Marks[n] == (byte)MinesweeperCellMark.Flag) continue;
            var sub = Reveal(n);
            foreach (var item in sub) opened.Add((item.Index, item.Distance + 1));
            if (Status == MinesweeperStatus.Lost) break;
        }
        return opened;
    }

    public bool ToggleMark(int index)
    {
        if (Paused || IsFinished || index < 0 || index >= TotalCells || Revealed[index]) return false;
        Marks[index] = Marks[index] switch
        {
            (byte)MinesweeperCellMark.None => (byte)MinesweeperCellMark.Flag,
            (byte)MinesweeperCellMark.Flag => (byte)MinesweeperCellMark.Question,
            _ => (byte)MinesweeperCellMark.None
        };
        return true;
    }

    /// <summary>Safe hint: reveals one guaranteed safe frontier cell (or center if board not yet started).</summary>
    public List<(int Index, int Distance)> ApplyHint()
    {
        if (Paused || IsFinished) return [];
        if (!Generated)
        {
            HintsUsed++;
            return Reveal((Rows / 2) * Cols + (Cols / 2));
        }

        // Prefer a safe unrevealed cell next to an already revealed cell; fallback to any safe unrevealed cell.
        int fallback = -1;
        for (int i = 0; i < TotalCells; i++)
        {
            if (Revealed[i] || Mines[i]) continue;
            if (fallback < 0) fallback = i;
            if (Neighbors(i).Any(n => Revealed[n]))
            {
                Marks[i] = (byte)MinesweeperCellMark.None;
                HintsUsed++;
                return Reveal(i);
            }
        }
        if (fallback >= 0)
        {
            Marks[fallback] = (byte)MinesweeperCellMark.None;
            HintsUsed++;
            return Reveal(fallback);
        }
        return [];
    }

    private void CheckVictory()
    {
        if (Status == MinesweeperStatus.Lost) return;
        for (int i = 0; i < TotalCells; i++)
            if (!Mines[i] && !Revealed[i]) return;
        Status = MinesweeperStatus.Won;
        // Auto-flag all mines on victory
        for (int i = 0; i < TotalCells; i++)
            if (Mines[i]) Marks[i] = (byte)MinesweeperCellMark.Flag;
    }
}
