using System.Security.Cryptography;
using System.Text;

namespace RadimHub.Modules.Arcade.Sudoku;

public enum SudokuDifficulty { Easy, Medium, Hard, Expert }

public sealed record SudokuPuzzle(SudokuDifficulty Difficulty, int[] Givens, int[] Solution, DateOnly? DailyDate = null);

/// <summary>
/// Fast bitmask-based 9x9 Sudoku solver, exact uniqueness counter and puzzle generator.
/// Every generated puzzle is strictly verified to have exactly one valid solution.
/// </summary>
public static class SudokuEngine
{
    public const int Size = 9;
    public const int CellCount = 81;

    public static string DifficultyLabel(SudokuDifficulty difficulty) => difficulty switch
    {
        SudokuDifficulty.Easy => "Lehká",
        SudokuDifficulty.Medium => "Střední",
        SudokuDifficulty.Hard => "Těžká",
        SudokuDifficulty.Expert => "Expert",
        _ => "Střední"
    };

    public static int TargetClues(SudokuDifficulty difficulty) => difficulty switch
    {
        SudokuDifficulty.Easy => 40,
        SudokuDifficulty.Medium => 33,
        SudokuDifficulty.Hard => 28,
        SudokuDifficulty.Expert => 24,
        _ => 33
    };

    /// <summary>Deterministic daily Sudoku puzzle for <paramref name="date"/> (always Medium, unique solution).</summary>
    public static SudokuPuzzle GenerateDaily(DateOnly date)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"RadimNexus.Arcade.Sudoku.Daily.{date:yyyy-MM-dd}"));
        int seed = BitConverter.ToInt32(hash, 0);
        SudokuPuzzle puzzle = Generate(SudokuDifficulty.Medium, seed);
        return puzzle with { DailyDate = date };
    }

    /// <summary>Generates a brand-new 9x9 Sudoku puzzle with a verified unique solution.</summary>
    public static SudokuPuzzle Generate(SudokuDifficulty difficulty, int? seed = null)
    {
        var rng = seed is { } s ? new Random(s) : new Random();
        int[] solution = GenerateFullBoard(rng);
        int[] puzzle = (int[])solution.Clone();
        int targetClues = TargetClues(difficulty);

        // Try symmetric pairs first for balanced visual layout, then remaining singletons if needed.
        int[] halfIndices = Enumerable.Range(0, 41).ToArray();
        Shuffle(rng, halfIndices);

        int clues = CellCount;
        foreach (int idx in halfIndices)
        {
            if (clues <= targetClues) break;
            int mirror = 80 - idx;
            if (puzzle[idx] == 0) continue;

            int savedA = puzzle[idx];
            int savedB = puzzle[mirror];
            int removing = idx == mirror ? 1 : 2;
            if (clues - removing < targetClues - 1) continue;

            puzzle[idx] = 0;
            puzzle[mirror] = 0;

            if (CountSolutions(puzzle, limit: 2) == 1)
            {
                clues -= removing;
            }
            else
            {
                puzzle[idx] = savedA;
                puzzle[mirror] = savedB;
            }
        }

        // If symmetric removal stopped short of targetClues (especially on Hard/Expert), finish with shuffled singletons.
        if (clues > targetClues)
        {
            int[] all = Enumerable.Range(0, CellCount).ToArray();
            Shuffle(rng, all);
            foreach (int idx in all)
            {
                if (clues <= targetClues) break;
                if (puzzle[idx] == 0) continue;
                int saved = puzzle[idx];
                puzzle[idx] = 0;
                if (CountSolutions(puzzle, limit: 2) == 1) clues--;
                else puzzle[idx] = saved;
            }
        }

        return new SudokuPuzzle(difficulty, puzzle, solution);
    }

    /// <summary>Counts solutions up to <paramref name="limit"/> (use limit = 2 to test uniqueness).</summary>
    public static int CountSolutions(ReadOnlySpan<int> board, int limit = 2)
    {
        if (board.Length != CellCount || limit <= 0) return 0;
        Span<int> work = stackalloc int[CellCount];
        Span<int> rows = stackalloc int[Size];
        Span<int> cols = stackalloc int[Size];
        Span<int> boxes = stackalloc int[Size];
        board.CopyTo(work);

        for (int i = 0; i < CellCount; i++)
        {
            int v = work[i];
            if (v == 0) continue;
            if (v is < 1 or > 9) return 0;
            int bit = 1 << (v - 1);
            int r = i / 9, c = i % 9, b = (r / 3) * 3 + (c / 3);
            if (((rows[r] | cols[c] | boxes[b]) & bit) != 0) return 0;
            rows[r] |= bit;
            cols[c] |= bit;
            boxes[b] |= bit;
        }

        int found = 0;
        SolveCount(work, rows, cols, boxes, limit, ref found);
        return found;
    }

    /// <summary>Returns true if <paramref name="board"/> is a completely filled, conflict-free 9x9 Sudoku.</summary>
    public static bool IsCompleteAndValid(ReadOnlySpan<int> board)
    {
        if (board.Length != CellCount) return false;
        Span<int> rows = stackalloc int[Size];
        Span<int> cols = stackalloc int[Size];
        Span<int> boxes = stackalloc int[Size];
        for (int i = 0; i < CellCount; i++)
        {
            int v = board[i];
            if (v is < 1 or > 9) return false;
            int bit = 1 << (v - 1);
            int r = i / 9, c = i % 9, b = (r / 3) * 3 + (c / 3);
            if (((rows[r] | cols[c] | boxes[b]) & bit) != 0) return false;
            rows[r] |= bit;
            cols[c] |= bit;
            boxes[b] |= bit;
        }
        return true;
    }

    /// <summary>Marks every cell index that conflicts with another cell in its row, column, or 3x3 box.</summary>
    public static bool[] FindConflicts(ReadOnlySpan<int> board)
    {
        var conflicts = new bool[CellCount];
        if (board.Length != CellCount) return conflicts;

        for (int i = 0; i < CellCount; i++)
        {
            int v = board[i];
            if (v is < 1 or > 9) continue;
            int r = i / 9, c = i % 9;
            int br = (r / 3) * 3, bc = (c / 3) * 3;
            for (int k = 0; k < 9; k++)
            {
                int rowIdx = r * 9 + k;
                if (rowIdx != i && board[rowIdx] == v) { conflicts[i] = conflicts[rowIdx] = true; }
                int colIdx = k * 9 + c;
                if (colIdx != i && board[colIdx] == v) { conflicts[i] = conflicts[colIdx] = true; }
                int boxIdx = (br + k / 3) * 9 + (bc + k % 3);
                if (boxIdx != i && board[boxIdx] == v) { conflicts[i] = conflicts[boxIdx] = true; }
            }
        }
        return conflicts;
    }

    private static int[] GenerateFullBoard(Random rng)
    {
        int[] board = new int[CellCount];
        int[] rows = new int[Size];
        int[] cols = new int[Size];
        int[] boxes = new int[Size];
        FillRandomized(board, rows, cols, boxes, 0, rng);
        return board;
    }

    private static bool FillRandomized(int[] board, int[] rows, int[] cols, int[] boxes, int index, Random rng)
    {
        if (index == CellCount) return true;
        int r = index / 9, c = index % 9, b = (r / 3) * 3 + (c / 3);
        int used = rows[r] | cols[c] | boxes[b];
        int available = (~used) & 0x1FF;
        if (available == 0) return false;

        Span<int> digits = stackalloc int[9];
        int count = 0;
        for (int d = 1; d <= 9; d++)
            if ((available & (1 << (d - 1))) != 0) digits[count++] = d;
        for (int i = count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (digits[i], digits[j]) = (digits[j], digits[i]);
        }

        for (int i = 0; i < count; i++)
        {
            int d = digits[i];
            int bit = 1 << (d - 1);
            board[index] = d;
            rows[r] |= bit; cols[c] |= bit; boxes[b] |= bit;
            if (FillRandomized(board, rows, cols, boxes, index + 1, rng)) return true;
            board[index] = 0;
            rows[r] &= ~bit; cols[c] &= ~bit; boxes[b] &= ~bit;
        }
        return false;
    }

    private static void SolveCount(Span<int> work, Span<int> rows, Span<int> cols, Span<int> boxes, int limit, ref int found)
    {
        if (found >= limit) return;

        // MRV: pick the empty cell with the fewest legal candidates.
        int bestIdx = -1, bestMask = 0, bestCount = 10;
        for (int i = 0; i < CellCount; i++)
        {
            if (work[i] != 0) continue;
            int r = i / 9, c = i % 9, b = (r / 3) * 3 + (c / 3);
            int avail = (~(rows[r] | cols[c] | boxes[b])) & 0x1FF;
            if (avail == 0) return;
            int cnt = System.Numerics.BitOperations.PopCount((uint)avail);
            if (cnt < bestCount)
            {
                bestCount = cnt;
                bestIdx = i;
                bestMask = avail;
                if (cnt == 1) break;
            }
        }

        if (bestIdx < 0)
        {
            found++;
            return;
        }

        int br = bestIdx / 9, bc = bestIdx % 9, bb = (br / 3) * 3 + (bc / 3);
        int mask = bestMask;
        while (mask != 0 && found < limit)
        {
            int bit = mask & -mask;
            int digit = System.Numerics.BitOperations.TrailingZeroCount((uint)bit) + 1;
            mask ^= bit;

            work[bestIdx] = digit;
            rows[br] |= bit; cols[bc] |= bit; boxes[bb] |= bit;
            SolveCount(work, rows, cols, boxes, limit, ref found);
            work[bestIdx] = 0;
            rows[br] &= ~bit; cols[bc] &= ~bit; boxes[bb] &= ~bit;
        }
    }

    private static void Shuffle(Random rng, int[] array)
    {
        for (int i = array.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (array[i], array[j]) = (array[j], array[i]);
        }
    }
}
