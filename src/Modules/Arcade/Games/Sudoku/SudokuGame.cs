using RadimHub.Modules.Arcade.Data;

namespace RadimHub.Modules.Arcade.Sudoku;

/// <summary>Playable Sudoku session with Undo/Redo, pencil notes, auto-cleanup, hints, conflict tracking and victory state.</summary>
public sealed class SudokuGame
{
    private sealed record Snapshot(int[] Values, ushort[] Notes);

    private readonly Stack<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();

    public SudokuDifficulty Difficulty { get; }
    public DateOnly? DailyDate { get; }
    public int[] Givens { get; }
    public int[] Solution { get; }
    public int[] Values { get; }
    public ushort[] Notes { get; }
    public int ElapsedSeconds { get; set; }
    public int Mistakes { get; private set; }
    public int HintsUsed { get; private set; }
    public bool Completed { get; private set; }
    public bool Paused { get; set; }
    public bool PencilMode { get; set; }
    public int SelectedIndex { get; set; } = -1;

    public bool CanUndo => _undo.Count > 0 && !Completed;
    public bool CanRedo => _redo.Count > 0 && !Completed;

    public SudokuGame(SudokuPuzzle puzzle)
    {
        Difficulty = puzzle.Difficulty;
        DailyDate = puzzle.DailyDate;
        Givens = (int[])puzzle.Givens.Clone();
        Solution = (int[])puzzle.Solution.Clone();
        Values = (int[])puzzle.Givens.Clone();
        Notes = new ushort[SudokuEngine.CellCount];
        SelectedIndex = Array.FindIndex(Givens, v => v == 0);
        if (SelectedIndex < 0) SelectedIndex = 0;
    }

    public SudokuGame(SavedSudokuGame saved)
    {
        Difficulty = saved.Difficulty;
        DailyDate = saved.DailyDate;
        Givens = (int[])saved.Givens.Clone();
        Solution = (int[])saved.Solution.Clone();
        Values = (int[])saved.Values.Clone();
        Notes = (ushort[])saved.Notes.Clone();
        ElapsedSeconds = Math.Max(0, saved.ElapsedSeconds);
        Mistakes = Math.Max(0, saved.Mistakes);
        HintsUsed = Math.Max(0, saved.HintsUsed);
        Completed = SudokuEngine.IsCompleteAndValid(Values);
        SelectedIndex = Array.FindIndex(Values, v => v == 0);
        if (SelectedIndex < 0) SelectedIndex = 0;
    }

    public SavedSudokuGame ToSaved() => new()
    {
        Difficulty = Difficulty,
        DailyDate = DailyDate,
        Givens = (int[])Givens.Clone(),
        Solution = (int[])Solution.Clone(),
        Values = (int[])Values.Clone(),
        Notes = (ushort[])Notes.Clone(),
        ElapsedSeconds = ElapsedSeconds,
        Mistakes = Mistakes,
        HintsUsed = HintsUsed
    };

    public bool IsGiven(int index) => index is >= 0 and < SudokuEngine.CellCount && Givens[index] != 0;

    /// <summary>Enters a digit (1-9) or toggles a pencil mark depending on <paramref name="forceNote"/> / <see cref="PencilMode"/>.</summary>
    /// <returns>True when the board state changed.</returns>
    public bool InputDigit(int index, int digit, bool autoClearNotes, bool forceNote = false)
    {
        if (Completed || Paused || index is < 0 or >= SudokuEngine.CellCount || digit is < 1 or > 9 || IsGiven(index))
            return false;

        if (forceNote || PencilMode)
            return ToggleNote(index, digit);

        if (Values[index] == digit) return false;

        PushUndo();
        Values[index] = digit;
        Notes[index] = 0;

        if (autoClearNotes) ClearPeerNotes(index, digit);
        if (digit != Solution[index]) Mistakes++;
        CheckCompleted();
        return true;
    }

    public bool ToggleNote(int index, int digit)
    {
        if (Completed || Paused || index is < 0 or >= SudokuEngine.CellCount || digit is < 1 or > 9 || IsGiven(index))
            return false;
        if (Values[index] != 0) return false;

        PushUndo();
        ushort bit = (ushort)(1 << (digit - 1));
        Notes[index] ^= bit;
        return true;
    }

    public bool ClearCell(int index)
    {
        if (Completed || Paused || index is < 0 or >= SudokuEngine.CellCount || IsGiven(index))
            return false;
        if (Values[index] == 0 && Notes[index] == 0) return false;

        PushUndo();
        Values[index] = 0;
        Notes[index] = 0;
        return true;
    }

    /// <summary>Fills the selected empty/wrong cell (or first unsolved cell) with its verified solution digit.</summary>
    public bool ApplyHint(bool autoClearNotes)
    {
        if (Completed || Paused) return false;
        int target = SelectedIndex is >= 0 and < SudokuEngine.CellCount && !IsGiven(SelectedIndex) && Values[SelectedIndex] != Solution[SelectedIndex]
            ? SelectedIndex
            : FindFirstUnsolved();
        if (target < 0) return false;

        PushUndo();
        int digit = Solution[target];
        Values[target] = digit;
        Notes[target] = 0;
        SelectedIndex = target;
        HintsUsed++;
        if (autoClearNotes) ClearPeerNotes(target, digit);
        CheckCompleted();
        return true;
    }

    public bool Undo()
    {
        if (!CanUndo || Paused) return false;
        _redo.Push(Capture());
        Restore(_undo.Pop());
        return true;
    }

    public bool Redo()
    {
        if (!CanRedo || Paused) return false;
        _undo.Push(Capture());
        Restore(_redo.Pop());
        CheckCompleted();
        return true;
    }

    /// <summary>Clears all user entries and notes while keeping the same puzzle.</summary>
    public bool Restart()
    {
        if (Completed) return false;
        bool anyChange = false;
        for (int i = 0; i < SudokuEngine.CellCount; i++)
            if (Values[i] != Givens[i] || Notes[i] != 0) { anyChange = true; break; }
        if (!anyChange) return false;

        PushUndo();
        Array.Copy(Givens, Values, SudokuEngine.CellCount);
        Array.Clear(Notes);
        return true;
    }

    public int RemainingCount(int digit)
    {
        if (digit is < 1 or > 9) return 0;
        int placed = 0;
        for (int i = 0; i < SudokuEngine.CellCount; i++)
            if (Values[i] == digit) placed++;
        return Math.Max(0, 9 - placed);
    }

    public bool[] GetConflicts() => SudokuEngine.FindConflicts(Values);

    private int FindFirstUnsolved()
    {
        for (int i = 0; i < SudokuEngine.CellCount; i++)
            if (!IsGiven(i) && Values[i] != Solution[i]) return i;
        return -1;
    }

    private void ClearPeerNotes(int index, int digit)
    {
        ushort mask = (ushort)~(1 << (digit - 1));
        int r = index / 9, c = index % 9;
        int br = (r / 3) * 3, bc = (c / 3) * 3;
        for (int k = 0; k < 9; k++)
        {
            Notes[r * 9 + k] &= mask;
            Notes[k * 9 + c] &= mask;
            Notes[(br + k / 3) * 9 + (bc + k % 3)] &= mask;
        }
    }

    private void CheckCompleted()
    {
        if (SudokuEngine.IsCompleteAndValid(Values))
            Completed = true;
    }

    private Snapshot Capture() => new((int[])Values.Clone(), (ushort[])Notes.Clone());

    private void PushUndo()
    {
        _undo.Push(Capture());
        _redo.Clear();
    }

    private void Restore(Snapshot snap)
    {
        Array.Copy(snap.Values, Values, SudokuEngine.CellCount);
        Array.Copy(snap.Notes, Notes, SudokuEngine.CellCount);
    }
}
