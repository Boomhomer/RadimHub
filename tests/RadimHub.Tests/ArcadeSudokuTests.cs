using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Arcade;
using RadimHub.Modules.Arcade.Common;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Game2048;
using RadimHub.Modules.Arcade.Memory;
using RadimHub.Modules.Arcade.Minesweeper;
using RadimHub.Modules.Arcade.Minesweeper.UI;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.Modules.Arcade.UI;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Memoir;
using RadimHub.Restore;
using RadimHub.Shell;

internal static class ArcadeSudokuTests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint handle, nint hdc, uint flags);

    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("Arcade 0.1.0: Sudoku generátor (4 obtížnosti + Denní výzva) a garance jediného řešení", SudokuEngineAndDaily);
        run("Arcade 0.1.0: Hratelnost Sudoku — poznámky tužkou, auto-čištění, Undo/Redo, nápověda, pauza a výhra", SudokuGameplay);
        run("Arcade 0.6.0: Hledání min, 2048 a Pexeso — herní enginy a nezávislé verzování", NewArcadeGamesEngines);
        run("Arcade 0.1.0: Ukládání arcade.json a Backup V2 (Replace + Merge)", ArcadePersistenceAndBackupV2);
        run("Arcade 0.1.0: UI integrace v Shellu, obnova rozehrané partie a vizuální snímky", () => ArcadeUiAndVisuals(screenshots));
    }

    private static void SudokuEngineAndDaily()
    {
        foreach (SudokuDifficulty diff in Enum.GetValues<SudokuDifficulty>())
        {
            SudokuPuzzle p = SudokuEngine.Generate(diff, seed: 100 + (int)diff);
            Check(SudokuEngine.IsCompleteAndValid(p.Solution), $"Invalid solution for {diff}");
            Check(SudokuEngine.CountSolutions(p.Givens, limit: 2) == 1, $"Puzzle for {diff} does not have a unique solution");
            for (int i = 0; i < 81; i++)
                if (p.Givens[i] != 0) Check(p.Givens[i] == p.Solution[i], $"Given at {i} disagrees with solution");
            int clues = p.Givens.Count(v => v != 0);
            int target = SudokuEngine.TargetClues(diff);
            Check(clues <= target + 4 && clues >= target - 3, $"Unexpected clue count {clues} for {diff} (target {target})");
        }

        DateOnly d1 = new(2027, 1, 1);
        DateOnly d2 = new(2027, 1, 2);
        SudokuPuzzle dailyA = SudokuEngine.GenerateDaily(d1);
        SudokuPuzzle dailyB = SudokuEngine.GenerateDaily(d1);
        SudokuPuzzle dailyNext = SudokuEngine.GenerateDaily(d2);
        Check(dailyA.DailyDate == d1 && dailyA.Givens.SequenceEqual(dailyB.Givens), "Daily Sudoku is not deterministic");
        Check(!dailyA.Givens.SequenceEqual(dailyNext.Givens), "Different days generated identical daily Sudoku");
        Check(SudokuEngine.CountSolutions(dailyA.Givens, 2) == 1, "Daily Sudoku does not have unique solution");

        int[] conflictBoard = new int[81];
        conflictBoard[0] = 5;
        conflictBoard[8] = 5; // same row
        conflictBoard[10] = 3;
        conflictBoard[20] = 3; // same 3x3 box
        bool[] conflicts = SudokuEngine.FindConflicts(conflictBoard);
        Check(conflicts[0] && conflicts[8] && conflicts[10] && conflicts[20] && !conflicts[1], "Conflict detection failed");
    }

    private static void SudokuGameplay()
    {
        SudokuPuzzle puzzle = SudokuEngine.Generate(SudokuDifficulty.Easy, seed: 777);
        var game = new SudokuGame(puzzle);

        int emptyA = Array.FindIndex(game.Givens, v => v == 0);
        int rowA = emptyA / 9;
        // Find another empty cell in the same row to verify auto-clear notes
        int emptyPeer = -1;
        for (int c = 0; c < 9; c++)
        {
            int idx = rowA * 9 + c;
            if (idx != emptyA && game.Givens[idx] == 0) { emptyPeer = idx; break; }
        }
        Check(emptyPeer >= 0, "Expected at least two empty cells in row");

        int correctDigit = game.Solution[emptyA];
        int wrongDigit = correctDigit == 9 ? 1 : correctDigit + 1;

        // Pencil notes on peer cell
        game.PencilMode = true;
        Check(game.InputDigit(emptyPeer, correctDigit, autoClearNotes: true), "Adding pencil note failed");
        Check(game.InputDigit(emptyPeer, wrongDigit, autoClearNotes: true), "Adding second pencil note failed");
        Check((game.Notes[emptyPeer] & (1 << (correctDigit - 1))) != 0, "Expected pencil bit set");

        // Place correct digit in emptyA -> auto-clears correctDigit from peer notes
        game.PencilMode = false;
        Check(game.InputDigit(emptyA, correctDigit, autoClearNotes: true), "Entering digit failed");
        Check(game.Values[emptyA] == correctDigit, "Digit not stored");
        Check((game.Notes[emptyPeer] & (1 << (correctDigit - 1))) == 0, "Peer pencil note was not auto-cleared");
        Check((game.Notes[emptyPeer] & (1 << (wrongDigit - 1))) != 0, "Unrelated pencil note should remain");

        // Undo restores both emptyA and cleared peer note
        Check(game.Undo(), "Undo failed");
        Check(game.Values[emptyA] == 0 && (game.Notes[emptyPeer] & (1 << (correctDigit - 1))) != 0, "Undo did not restore cleared peer note");

        // Redo re-applies it
        Check(game.Redo(), "Redo failed");
        Check(game.Values[emptyA] == correctDigit && (game.Notes[emptyPeer] & (1 << (correctDigit - 1))) == 0, "Redo failed");

        // Wrong digit increments Mistakes
        int beforeMistakes = game.Mistakes;
        Check(game.InputDigit(emptyPeer, game.Solution[emptyPeer] == 9 ? 1 : game.Solution[emptyPeer] + 1, autoClearNotes: false), "Wrong digit entry failed");
        Check(game.Mistakes == beforeMistakes + 1, "Mistake counter did not increment");

        // Pause blocks input
        game.Paused = true;
        Check(!game.ClearCell(emptyPeer), "Paused game allowed cell edit");
        game.Paused = false;

        // Hint solves selected cell
        game.SelectedIndex = emptyPeer;
        Check(game.ApplyHint(autoClearNotes: true), "Hint failed");
        Check(game.Values[emptyPeer] == game.Solution[emptyPeer] && game.HintsUsed == 1, "Hint did not fill correct digit");

        // Restart clears user entries
        Check(game.Restart(), "Restart failed");
        Check(game.Values[emptyA] == 0 && game.Notes[emptyPeer] == 0, "Restart did not clear entries");

        // Complete the entire board
        for (int i = 0; i < 81; i++)
            if (!game.IsGiven(i)) game.InputDigit(i, game.Solution[i], autoClearNotes: false);
        Check(game.Completed, "Game was not marked completed after solving all cells");
    }

    private static void NewArcadeGamesEngines()
    {
        // Independent assemblies and versions for Arcade + all 4 games
        var assemblies = new[]
        {
            typeof(ArcadeModule).Assembly,
            typeof(SudokuInfo).Assembly,
            typeof(MinesweeperInfo).Assembly,
            typeof(Game2048Info).Assembly,
            typeof(MemoryInfo).Assembly
        };
        Check(assemblies.Distinct().Count() == 5, "Arcade and each of the 4 mini-games must live in its own assembly");
        Check(Version.TryParse(MinesweeperInfo.Version, out _) && Version.TryParse(Game2048Info.Version, out _) && Version.TryParse(MemoryInfo.Version, out _),
            "Missing valid independent version on one of the new mini-games");

        // Minesweeper: safe first click, flag toggle, hint and full clear victory
        var mines = new MinesweeperGame(MinesweeperDifficulty.Beginner, seed: 42);
        var firstOpen = mines.Reveal(40); // center of 9x9
        Check(firstOpen.Count >= 1 && !mines.Mines[40] && mines.Adjacent[40] == 0, "Minesweeper first click must open a guaranteed safe 3x3 zone");
        Check(mines.Status == MinesweeperStatus.Playing, "Minesweeper should enter Playing status after first click");
        int mineCell = Array.FindIndex(mines.Mines, m => m);
        Check(mines.ToggleMark(mineCell) && mines.FlagCount == 1, "Flagging mine cell failed");
        for (int i = 0; i < mines.TotalCells; i++)
            if (!mines.Mines[i] && !mines.Revealed[i]) mines.Reveal(i);
        Check(mines.Status == MinesweeperStatus.Won && mines.FlagCount == mines.MineCount, "Minesweeper did not detect victory");

        // 2048: movement, merge score, undo and best-move hint
        var g2048 = new Game2048Session(Game2048Size.Grid4, seed: 7);
        Check(g2048.Cells.Count(v => v > 0) == 2, "2048 must start with 2 tiles");
        bool anyMoved = false;
        for (int k = 0; k < 12; k++)
        {
            MoveDirection dir = g2048.SuggestBestMove() ?? MoveDirection.Left;
            var res = g2048.Move(dir);
            if (res.Moved) anyMoved = true;
        }
        Check(anyMoved && g2048.Moves > 0 && g2048.CanUndo, "2048 moves/undo failed");
        int movesBeforeUndo = g2048.Moves;
        Check(g2048.Undo() && g2048.Moves == movesBeforeUndo - 1, "2048 Undo did not revert previous move");

        // 2048: Undo right after winning 2048 must clear Reached2048 and unlock moves
        var win2048 = new Game2048Session(Game2048Size.Grid4, seed: 3);
        Array.Clear(win2048.Cells);
        win2048.Cells[0] = 1024;
        win2048.Cells[1] = 1024;
        var winRes = win2048.Move(MoveDirection.Left);
        Check(winRes.Moved && winRes.JustReached2048 && win2048.Reached2048 && win2048.MaxTile == 2048, "2048 did not reach 2048");
        Check(win2048.Undo() && !win2048.Reached2048 && !win2048.ContinuingEndless && win2048.MaxTile == 1024,
            "2048 Undo after win did not clear Reached2048 state");
        var winRes2 = win2048.Move(MoveDirection.Left);
        Check(winRes2.Moved && win2048.Reached2048, "2048 remained blocked after Undo from win");

        // Memory (Pexeso): icon filter must exclude mark-progress-* and mark-priority-* across all decks
        foreach (MemoryDeck deck in Enum.GetValues<MemoryDeck>())
        {
            var pool = MemoryGame.SelectPool(deck);
            Check(pool.Length >= 18, $"Memory deck {deck} pool too small ({pool.Length})");
            Check(!pool.Any(i => i.Id.StartsWith("mark-progress-", StringComparison.Ordinal)
                || i.Id.StartsWith("mark-priority-", StringComparison.Ordinal)),
                $"Memory deck {deck} still includes mark-progress or mark-priority icons");
        }

        // Memory (Pexeso): pairs, match streak, mismatch resolution, hint and completion
        var mem = new MemoryGame(MemorySize.Small4x4, MemoryDeck.Mixed, seed: 12);
        Check(mem.TotalCards == 16 && mem.TotalPairs == 8, "Memory 4x4 dimensions mismatch");
        var (ha, hb) = mem.FindHintPair();
        Check(ha >= 0 && hb >= 0 && mem.IconIds[ha] == mem.IconIds[hb], "Memory hint did not find a matching pair");
        Check(mem.FlipCard(ha).Outcome == FlipOutcome.FirstCard, "First card flip failed");
        Check(mem.FlipCard(hb).Outcome == FlipOutcome.Match && mem.MatchedPairs == 1 && mem.CurrentStreak == 1, "Matching pair failed");
        while (!mem.Completed)
        {
            var (a, b) = mem.FindHintPair();
            mem.FlipCard(a);
            mem.FlipCard(b);
        }
        Check(mem.Completed && mem.MatchedPairs == 8, "Memory game did not complete");

        // Fair records: wins with hints count as wins but do not overwrite BestSeconds / BestMoves
        var mStats = new MinesweeperStats().RecordResult(MinesweeperDifficulty.Beginner, won: true, elapsedSeconds: 5, recordBest: false);
        Check(mStats.Beginner.Won == 1 && mStats.Beginner.BestSeconds is null, "Minesweeper win with hints should not set BestSeconds");
        var memStats = new MemoryStats().RecordWin(MemorySize.Small4x4, moves: 8, elapsedSeconds: 10, recordBest: false);
        Check(memStats.Small4x4.Won == 1 && memStats.Small4x4.BestMoves is null && memStats.Small4x4.BestSeconds is null,
            "Memory win with hints should not set BestMoves/BestSeconds");
    }

    private static void ArcadePersistenceAndBackupV2()
    {
        using var tempA = new TempDir();
        using var tempB = new TempDir();

        var storeA = new ArcadeStore(tempA.Root);
        var (doc, err, canSave) = storeA.Load();
        Check(err is null && canSave, "Fresh store load failed: " + err);

        var game = new SudokuGame(SudokuEngine.GenerateDaily(new DateOnly(2027, 1, 1)));
        game.ElapsedSeconds = 142;
        int empty = Array.FindIndex(game.Givens, v => v == 0);
        game.InputDigit(empty, game.Solution[empty], autoClearNotes: true);

        var minesA = new MinesweeperGame(MinesweeperDifficulty.Beginner, seed: 11);
        minesA.Reveal(40);
        minesA.ElapsedSeconds = 53;

        var g2048A = new Game2048Session(Game2048Size.Grid4, seed: 5);
        g2048A.Move(MoveDirection.Left);

        var memA = new MemoryGame(MemorySize.Small4x4, MemoryDeck.Cooking, seed: 9);
        var (ma, mb) = memA.FindHintPair();
        memA.FlipCard(ma);
        memA.FlipCard(mb);
        memA.ElapsedSeconds = 37;

        ArcadeDocument toSave = doc with
        {
            SudokuStats = doc.SudokuStats
                .RecordWin(SudokuDifficulty.Easy, 95, null)
                .RecordWin(SudokuDifficulty.Medium, 210, new DateOnly(2026, 12, 31)),
            ActiveSudoku = game.ToSaved(),
            MinesweeperStats = doc.MinesweeperStats
                .RecordResult(MinesweeperDifficulty.Beginner, won: true, elapsedSeconds: 60)
                .RecordResult(MinesweeperDifficulty.Intermediate, won: true, elapsedSeconds: 185),
            ActiveMinesweeper = minesA.ToSaved(),
            Game2048Stats = doc.Game2048Stats.UpdateBest(Game2048Size.Grid4, score: 4200, maxTile: 512, countGame: true, countWin: false),
            ActiveGame2048 = g2048A.ToSaved(),
            MemoryStats = doc.MemoryStats.RecordWin(MemorySize.Small4x4, moves: 12, elapsedSeconds: 48),
            ActiveMemory = memA.ToSaved()
        };
        Check(storeA.Save(toSave, out string? saveErr), "Save failed: " + saveErr);

        var reloaded = new ArcadeStore(tempA.Root).ReadSnapshot();
        Check(reloaded.SudokuStats.TotalWon == 2 && reloaded.SudokuStats.Easy.BestSeconds == 95, "Sudoku stats round-trip failed");
        Check(reloaded.ActiveSudoku is { ElapsedSeconds: 142 } && reloaded.ActiveSudoku.Values[empty] == game.Solution[empty],
            "Active Sudoku round-trip failed");
        Check(reloaded.MinesweeperStats.TotalWon == 2 && reloaded.MinesweeperStats.Beginner.BestSeconds == 60
            && reloaded.ActiveMinesweeper is { ElapsedSeconds: 53, Generated: true }, "Minesweeper round-trip failed");
        Check(reloaded.Game2048Stats.Grid4.BestScore == 4200 && reloaded.Game2048Stats.Grid4.BestTile == 512
            && reloaded.ActiveGame2048 is { Size: Game2048Size.Grid4 }, "2048 round-trip failed");
        Check(reloaded.MemoryStats.Small4x4.BestMoves == 12 && reloaded.MemoryStats.Small4x4.BestSeconds == 48
            && reloaded.ActiveMemory is { ElapsedSeconds: 37, Deck: MemoryDeck.Cooking }, "Memory round-trip failed");

        // Backward compatibility: older arcade.json containing only Sudoku fields must decode cleanly
        byte[] legacyJson = System.Text.Encoding.UTF8.GetBytes("""{"schemaVersion":1,"preferences":{"highlightSameNumbers":true},"sudokuStats":{"easy":{"played":1,"won":1,"bestSeconds":77,"totalSeconds":77}}}""");
        ArcadeDocument legacy = ArcadeDocument.Decode(legacyJson);
        Check(legacy.SudokuStats.Easy.BestSeconds == 77 && legacy.MinesweeperStats.TotalWon == 0 && legacy.Game2048Stats.BestScoreAny == 0 && legacy.MemoryStats.TotalWon == 0,
            "Legacy arcade.json backward compatibility failed");

        // Corrupted JSON validation: null arrays and non-power-of-two 2048 tiles must throw InvalidDataException (never NullReferenceException)
        string[] corruptPayloads =
        [
            """{"schemaVersion":1,"activeMinesweeper":{"difficulty":"beginner","cols":9,"rows":9,"mineCount":10,"mines":null,"revealed":[],"marks":[]}}""",
            """{"schemaVersion":1,"activeGame2048":{"size":4,"cells":null,"score":0,"moves":0}}""",
            """{"schemaVersion":1,"activeGame2048":{"size":4,"cells":[3,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],"score":0,"moves":0}}""",
            """{"schemaVersion":1,"activeMemory":{"size":"small4x4","deck":"mixed","iconIds":null,"matched":[]}}"""
        ];
        foreach (string bad in corruptPayloads)
        {
            bool threwInvalid = false;
            try { ArcadeDocument.Decode(System.Text.Encoding.UTF8.GetBytes(bad)); }
            catch (InvalidDataException) { threwInvalid = true; }
            Check(threwInvalid, "Corrupted arcade.json did not throw InvalidDataException: " + bad);
        }

        // Backup V2 capture + Merge & Replace restore into tempB that has different local records across all 4 games
        var storeB = new ArcadeStore(tempB.Root);
        storeB.Load();
        ArcadeDocument localB = ArcadeDocument.Empty with
        {
            SudokuStats = ArcadeDocument.Empty.SudokuStats
                .RecordWin(SudokuDifficulty.Easy, 80, null)
                .RecordWin(SudokuDifficulty.Hard, 350, new DateOnly(2027, 1, 1)),
            MinesweeperStats = ArcadeDocument.Empty.MinesweeperStats
                .RecordResult(MinesweeperDifficulty.Beginner, won: true, elapsedSeconds: 45),
            Game2048Stats = ArcadeDocument.Empty.Game2048Stats
                .UpdateBest(Game2048Size.Grid4, score: 2500, maxTile: 256, countGame: true, countWin: false)
                .UpdateBest(Game2048Size.Grid5, score: 9900, maxTile: 1024, countGame: true, countWin: false),
            MemoryStats = ArcadeDocument.Empty.MemoryStats
                .RecordWin(MemorySize.Small4x4, moves: 10, elapsedSeconds: 55)
                .RecordWin(MemorySize.Classic6x4, moves: 18, elapsedSeconds: 90)
        };
        Check(storeB.Save(localB, out saveErr), "Local B save failed: " + saveErr);

        BackupAdapter adapter = ArcadeTransfer.Backup(tempA.Root);
        Check(adapter.Id == ArcadeStore.ComponentId && adapter.PayloadVersion == ArcadeTransfer.PayloadVersion, "Adapter metadata mismatch");
        JsonElement payloadEl = JsonSerializer.SerializeToElement(reloaded, ArcadeDocument.Json);
        var component = new BackupComponent(adapter.Id, adapter.PayloadVersion, payloadEl, BackupComponentStatus.Supported);

        IRestoreTarget targetB = ArcadeTransfer.Restore(tempB.Root);
        TargetPreview mergePreview = targetB.Plan(component, RestoreMode.Merge, [], new PathRemapper([]));
        ArcadeDocument merged = ArcadeDocument.Decode(mergePreview.Candidate);
        Check(merged.SudokuStats.Easy.BestSeconds == 80 && merged.SudokuStats.Medium.Won == 1 && merged.SudokuStats.Hard.Won == 1, "Sudoku Merge failed");
        Check(merged.SudokuStats.CompletedDailies.Count == 2 && merged.ActiveSudoku is { ElapsedSeconds: 142 }, "Sudoku daily/active Merge failed");
        Check(merged.MinesweeperStats.Beginner.BestSeconds == 45 && merged.MinesweeperStats.Intermediate.Won == 1 && merged.ActiveMinesweeper is { ElapsedSeconds: 53 },
            "Minesweeper Merge failed");
        Check(merged.Game2048Stats.Grid4.BestScore == 4200 && merged.Game2048Stats.Grid5.BestScore == 9900 && merged.ActiveGame2048 is not null,
            "2048 Merge failed");
        Check(merged.MemoryStats.Small4x4.BestMoves == 10 && merged.MemoryStats.Small4x4.BestSeconds == 48 && merged.MemoryStats.Classic6x4.Won == 1 && merged.ActiveMemory is not null,
            "Memory Merge failed");

        TargetPreview replacePreview = targetB.Plan(component, RestoreMode.Replace, [], new PathRemapper([]));
        ArcadeDocument replaced = ArcadeDocument.Decode(replacePreview.Candidate);
        Check(replaced.SudokuStats.Easy.BestSeconds == 95 && replaced.SudokuStats.Hard.Won == 0, "Sudoku Replace failed");
        Check(replaced.MinesweeperStats.Beginner.BestSeconds == 60 && replaced.Game2048Stats.Grid5.BestScore == 0 && replaced.MemoryStats.Classic6x4.Won == 0,
            "New games Replace failed");
    }

    private static void ArcadeUiAndVisuals(string? screenshots)
    {
        using var temp = new TempDir();
        string dataRoot = temp.Root;
        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2027, 1, 1, 20, 30, 0, TimeSpan.FromHours(1)));

        // Session 1: verify Arcade Home -> Sudoku Setup (no auto-start!) -> manual Start -> Play layout -> Victory -> Daily save
        {
            using var tasks = new TaskService();
            using var arcade = new ArcadeModule(null, fixedTime);
            using var memoir = new MemoirModule(null, (_, _) => false);
            using var kalendar = new KalendarModule();
            using var host = new ModuleHost([kalendar, memoir, arcade], new HubPaths(dataRoot), tasks);
            using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot));
            form.Bounds = new Rectangle(40, 40, 1280, 860);
            form.Show();
            Pump();

            // Verify Home category "Zábava a minihry"
            Check(Descendants(form).OfType<Label>().Any(l => l.Text == "Zábava a minihry"),
                "Home missing 'Zábava a minihry' category");

            // Verify independent versioning of Arcade platform vs Sudoku game assembly
            Check(typeof(SudokuInfo).Assembly != typeof(ArcadeModule).Assembly,
                "Sudoku game must live in its own independently versioned assembly");
            Check(!string.IsNullOrWhiteSpace(SudokuInfo.Version) && Version.TryParse(SudokuInfo.Version, out _),
                "SudokuInfo.Version is missing or invalid: " + SudokuInfo.Version);

            // Open Arcade tab -> must land on Arcade Home with NO game auto-started
            form.OpenModule(ArcadeModule.Id);
            Pump();
            Check(form.ActiveModuleId == ArcadeModule.Id, "Arcade tab did not activate");
            ArcadeWorkspace ws = arcade.Workspace ?? throw new InvalidOperationException("ArcadeWorkspace missing");
            Check(ws.ActiveScreen == ArcadeScreen.Home && ws.CurrentGame is null,
                "Arcade must open on its Home screen without auto-starting Sudoku");

            Capture(form, screenshots, "arcade060-home-dark.png");
            form.SetTheme(HubTheme.Light);
            Pump();
            Capture(form, screenshots, "arcade060-home-light.png");
            form.SetTheme(HubTheme.Dark);
            Pump();

            // Verify Minesweeper Setup + Play + visual captures (Obsidian + Paper)
            FluentButton openMinesBtn = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "ArcadeHomeOpenMines");
            openMinesBtn.PerformClick();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.MinesweeperSetup && ws.CurrentMinesweeper is null, "Opening Minesweeper Setup must not auto-start");
            Control minesVer = Descendants(ws).Single(c => c.Name == "MinesSetupVersion");
            Check(minesVer.Visible && minesVer.Text == "v" + MinesweeperInfo.Version, "Minesweeper setup version badge mismatch");
            ws.StartNewMinesweeper(MinesweeperDifficulty.Intermediate, seed: 42);
            Pump();
            // Point A regression: mouse click -> F (FlagMode ON) -> mouse click places flag -> F again turns FlagMode OFF without turning flag into '?'
            MinesweeperBoardControl mBoard = ws.MinesPlayView.Board;
            mBoard.TestMouseDown(mBoard.CellCenter(119), MouseButtons.Left);
            Pump();
            Check(ws.CurrentMinesweeper!.Revealed[119], "Mouse click did not reveal center cell");
            mBoard.TestKeyDown(Keys.F);
            Check(ws.CurrentMinesweeper.FlagMode, "Pressing F after mouse click should enable FlagMode");
            int unrevA = Array.FindIndex(ws.CurrentMinesweeper.Revealed, r => !r);
            mBoard.TestMouseDown(mBoard.CellCenter(unrevA), MouseButtons.Left);
            Check(ws.CurrentMinesweeper.Marks[unrevA] == (byte)MinesweeperCellMark.Flag, "Click in FlagMode did not place flag");
            mBoard.TestKeyDown(Keys.F);
            Check(!ws.CurrentMinesweeper.FlagMode, "Second F after mouse-placed flag must turn FlagMode OFF");
            Check(ws.CurrentMinesweeper.Marks[unrevA] == (byte)MinesweeperCellMark.Flag, "Second F after mouse-placed flag must NOT change flag into '?'");
            // Keyboard navigation -> F flags focused unrevealed cell without toggling FlagMode
            mBoard.TestKeyDown(Keys.Right);
            int focusAfterRight = (unrevA / ws.CurrentMinesweeper.Cols) * ws.CurrentMinesweeper.Cols + ((unrevA % ws.CurrentMinesweeper.Cols) + 1) % ws.CurrentMinesweeper.Cols;
            if (!ws.CurrentMinesweeper.Revealed[focusAfterRight])
            {
                mBoard.TestKeyDown(Keys.F);
                Check(ws.CurrentMinesweeper.Marks[focusAfterRight] == (byte)MinesweeperCellMark.Flag && !ws.CurrentMinesweeper.FlagMode,
                    "F after keyboard arrow move should flag focused cell without toggling FlagMode");
            }
            ws.CurrentMinesweeper.ElapsedSeconds = 74;
            ws.MinesPlayView.RefreshState();
            Pump();
            Capture(form, screenshots, "arcade060-mines-dark.png");
            ws.MinesPlayView.SelectBoardTheme(ArcadeVisualThemes.PaperId);
            Pump();
            Capture(form, screenshots, "arcade060-mines-paper.png");
            // Point 2: Minesweeper Expert (24x16) smooth paint check + visual capture
            ws.StartNewMinesweeper(MinesweeperDifficulty.Expert, seed: 77);
            Pump();
            ws.MinesPlayView.Board.TestMouseDown(ws.MinesPlayView.Board.CellCenter(180), MouseButtons.Left);
            Pump();
            var swPerf = Stopwatch.StartNew();
            for (int f = 0; f < 25; f++) ws.MinesPlayView.Board.Refresh();
            swPerf.Stop();
            double avgPaintMs = swPerf.Elapsed.TotalMilliseconds / 25.0;
            Console.WriteLine($"  Minesweeper Expert (24x16) avg paint: {avgPaintMs:F2} ms/frame");
            Check(avgPaintMs < 40.0, $"Minesweeper Expert paint too slow: {avgPaintMs:F2} ms");
            Capture(form, screenshots, "wincheck-mines-expert.png");

            // Point 3: Minesweeper keyboard-only cursor visible on revealed cell + full keyboard victory on Beginner
            ws.StartNewMinesweeper(MinesweeperDifficulty.Beginner, seed: 42);
            Pump();
            ws.MinesPlayView.Board.Focus();
            ws.MinesPlayView.Board.TestKeyDown(Keys.Enter); // reveals center (40)
            ws.MinesPlayView.Board.TestKeyDown(Keys.Right); // moves cursor onto revealed neighbor
            Pump();
            Capture(form, screenshots, "wincheck-mines-kbd-cursor.png");
            // Finish entire Beginner game via keyboard navigation only
            int curRow = 4, curCol = 5;
            for (int r = 0; r < 9 && !ws.CurrentMinesweeper!.IsFinished; r++)
            {
                for (int c = 0; c < 9 && !ws.CurrentMinesweeper.IsFinished; c++)
                {
                    int idx = r * 9 + c;
                    if (ws.CurrentMinesweeper.Mines[idx] || ws.CurrentMinesweeper.Revealed[idx]) continue;
                    while (curRow < r) { ws.MinesPlayView.Board.TestKeyDown(Keys.Down); curRow++; }
                    while (curRow > r) { ws.MinesPlayView.Board.TestKeyDown(Keys.Up); curRow--; }
                    while (curCol < c) { ws.MinesPlayView.Board.TestKeyDown(Keys.Right); curCol++; }
                    while (curCol > c) { ws.MinesPlayView.Board.TestKeyDown(Keys.Left); curCol--; }
                    ws.MinesPlayView.Board.TestKeyDown(Keys.Enter);
                }
            }
            Check(ws.CurrentMinesweeper!.Status == MinesweeperStatus.Won, "Keyboard-only Minesweeper game did not finish with victory");

            // Restore an active Minesweeper game for Session 2 persistence check (Point 7) & overwrite prompt check (Point 6)
            ws.StartNewMinesweeper(MinesweeperDifficulty.Intermediate, seed: 42);
            Pump();
            ws.MinesPlayView.Board.TestMouseDown(ws.MinesPlayView.Board.CellCenter(119), MouseButtons.Left);
            Pump();
            bool minesPrompted = false;
            ws.ConfirmOverride = _ => { minesPrompted = true; return false; };
            ws.ShowMinesweeperSetup();
            Pump();
            Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "MinesStartBtn").PerformClick();
            Pump();
            Check(minesPrompted && ws.ActiveScreen == ArcadeScreen.MinesweeperSetup && ws.Document.ActiveMinesweeper is not null,
                "Minesweeper new-game overwrite prompt 'No' did not preserve active game");
            ws.ConfirmOverride = null;

            // Verify 2048 Setup + Play + Undo-after-win (no double win) + Undo-after-gameover (no double GamesPlayed)
            ws.ShowGame2048Setup();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.Game2048Setup, "2048 setup failed");
            Control g2048Ver = Descendants(ws).Single(c => c.Name == "Game2048SetupVersion");
            Check(g2048Ver.Visible && g2048Ver.Text == "v" + Game2048Info.Version, "2048 setup version badge mismatch");
            ws.StartNewGame2048(Game2048Size.Grid4, seed: 99);
            Array.Clear(ws.CurrentGame2048!.Cells);
            ws.CurrentGame2048.Cells[0] = 1024;
            ws.CurrentGame2048.Cells[1] = 1024;
            ws.Perform2048Move(MoveDirection.Left);
            Check(ws.CurrentGame2048.Reached2048 && ws.Document.Game2048Stats.Grid4.Wins2048 == 1, "2048 win not recorded");
            ws.Perform2048Undo();
            Check(!ws.CurrentGame2048.Reached2048 && ws.CurrentGame2048.MaxTile == 1024 && ws.CurrentGame2048.WinRecorded,
                "2048 Undo after win failed in workspace");
            // Saved game after Undo must persist WinRecorded across restarts
            Check(ws.CurrentGame2048.ToSaved().WinRecorded, "SavedGame2048 did not persist WinRecorded after Undo");
            ws.Perform2048Move(MoveDirection.Left);
            Check(ws.CurrentGame2048.Reached2048 && ws.Document.Game2048Stats.Grid4.Wins2048 == 1, "2048 win must not be double-counted after Undo");

            // Deterministic test: GamesPlayed must NOT increment twice on Undo from Game Over
            // After Left merge of [3,2]=64 and [3,3]=64 -> [3,2]=128, spawn in [3,3] is 2 or 4; neighbors [2,3]=16 and [3,2]=128 -> guaranteed Game Over!
            ws.StartNewGame2048(Game2048Size.Grid4, seed: 101);
            int[] deterministicOver = [2, 4, 8, 16, 4, 8, 16, 32, 8, 16, 32, 16, 16, 32, 64, 64];
            Array.Copy(deterministicOver, ws.CurrentGame2048!.Cells, 16);
            int gamesBefore = ws.Document.Game2048Stats.Grid4.GamesPlayed;
            ws.Perform2048Move(MoveDirection.Left);
            Check(ws.CurrentGame2048.IsGameOver, "Deterministic 2048 board did not reach Game Over");
            Check(ws.Document.Game2048Stats.Grid4.GamesPlayed == gamesBefore + 1, "2048 GamesPlayed did not increment on first Game Over");
            ws.Perform2048Undo();
            Check(!ws.CurrentGame2048.IsGameOver, "2048 Undo from Game Over did not clear IsGameOver");
            ws.Perform2048Move(MoveDirection.Left);
            Check(ws.CurrentGame2048.IsGameOver && ws.Document.Game2048Stats.Grid4.GamesPlayed == gamesBefore + 1,
                "2048 GamesPlayed incremented twice after Undo from Game Over");

            // Point 1 & 9: clicking a theme item from the real Vzhled dropdown keeps keyboard focus on 2048 board and arrows immediately move tiles
            ws.StartNewGame2048(Game2048Size.Grid4, seed: 99);
            Pump();
            ws.Game2048PlayView.TestClickThemeMenuItem(2); // Sapphire via real menu item click
            Pump();
            Check(ws.Game2048PlayView.Board.Focused, "2048 board lost keyboard focus after real Vzhled dropdown click");
            int movesBeforeKey = ws.CurrentGame2048!.Moves;
            ws.Game2048PlayView.Board.TestKeyDown(Keys.Left);
            if (ws.CurrentGame2048.Moves == movesBeforeKey) ws.Game2048PlayView.Board.TestKeyDown(Keys.Up);
            Check(ws.CurrentGame2048.Moves == movesBeforeKey + 1, "Arrow key after Vzhled menu click did not move 2048 tiles");

            // Point 6: overwrite confirmation 'No' keeps active 2048 game intact
            bool prompt2048 = false;
            ws.ConfirmOverride = _ => { prompt2048 = true; return false; };
            ws.ShowGame2048Setup();
            Pump();
            Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "Game2048StartBtn").PerformClick();
            Pump();
            Check(prompt2048 && ws.ActiveScreen == ArcadeScreen.Game2048Setup && ws.Document.ActiveGame2048 is { Moves: > 0 },
                "2048 overwrite prompt 'No' did not preserve active game");
            ws.ConfirmOverride = null;

            ws.Game2048PlayView.SelectBoardTheme(ArcadeVisualThemes.ObsidianId);
            Pump();

            ws.StartNewGame2048(Game2048Size.Grid4, seed: 99);
            int[] demo2048 = [2, 4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4, 2, 8, 16, 0];
            Array.Copy(demo2048, ws.CurrentGame2048!.Cells, 16);
            ws.Game2048PlayView.RefreshState(18420, 128);
            Pump();
            Capture(form, screenshots, "arcade060-2048-dark.png");
            ws.Game2048PlayView.SelectBoardTheme(ArcadeVisualThemes.SapphireId);
            Pump();
            Capture(form, screenshots, "arcade060-2048-sapphire.png");
            ws.Game2048PlayView.SelectBoardTheme(ArcadeVisualThemes.ObsidianId);
            Pump();

            // Verify Pexeso (Memory) Setup + Play + mismatch auto-clear on leave + 6x6 minimum window fit
            ws.ShowMemorySetup();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.MemorySetup, "Memory setup failed");
            Control memVer = Descendants(ws).Single(c => c.Name == "MemorySetupVersion");
            Check(memVer.Visible && memVer.Text == "v" + MemoryInfo.Version, "Memory setup version badge mismatch");
            ws.StartNewMemory(MemorySize.Classic6x4, MemoryDeck.Mixed, seed: 21);
            var mg = ws.CurrentMemory!;
            // Flip a mismatch pair, leave immediately and come back -> mismatch cards must be closed
            int firstCard = 0;
            int mismatchCard = Enumerable.Range(1, mg.TotalCards - 1).First(i => mg.IconIds[i] != mg.IconIds[firstCard]);
            ws.FlipMemoryCard(firstCard);
            ws.FlipMemoryCard(mismatchCard);
            Check(mg.PendingMismatch, "Expected pending mismatch after flipping two different cards");
            ws.ShowMemorySetup();
            Pump();
            ws.ResumeSavedMemory();
            Pump();
            Check(!ws.CurrentMemory!.PendingMismatch && ws.CurrentMemory.FirstOpen == -1 && ws.CurrentMemory.SecondOpen == -1,
                "Pending mismatch cards stayed open after leaving and returning to Memory");

            // Test Pexeso 6x6 fit inside Arcade's minimum 760x520 size
            ws.StartNewMemory(MemorySize.Large6x6, MemoryDeck.Mixed, seed: 31);
            Size prevFormSize = form.Size;
            form.Size = new Size(800, 620); // gives ArcadeWorkspace ~780x520
            Pump();
            Rectangle memFrame = ws.MemoryPlayView.Board.FrameBounds;
            Rectangle memClient = ws.MemoryPlayView.Board.ClientRectangle;
            Check(memFrame.Width > 0 && memClient.Contains(memFrame),
                $"Pexeso 6x6 frame {memFrame} clipped outside board client {memClient} in minimum window");
            Capture(form, screenshots, "arcade060-memory-6x6-min.png");
            form.Size = prevFormSize;
            Pump();

            // Point 3: full Pexeso 4x4 game via keyboard only + visual cursor check on face-up matched card
            ws.StartNewMemory(MemorySize.Small4x4, MemoryDeck.Mixed, seed: 15);
            Pump();
            ws.MemoryPlayView.Board.Focus();
            int memCurR = 0, memCurC = 0;
            void MoveMemCursor(int idx)
            {
                int tr = idx / 4, tc = idx % 4;
                while (memCurR < tr) { ws.MemoryPlayView.Board.TestKeyDown(Keys.Down); memCurR++; }
                while (memCurR > tr) { ws.MemoryPlayView.Board.TestKeyDown(Keys.Up); memCurR--; }
                while (memCurC < tc) { ws.MemoryPlayView.Board.TestKeyDown(Keys.Right); memCurC++; }
                while (memCurC > tc) { ws.MemoryPlayView.Board.TestKeyDown(Keys.Left); memCurC--; }
            }
            bool capturedMemKbd = false;
            while (!ws.CurrentMemory!.Completed)
            {
                var (pa, pb) = ws.CurrentMemory.FindHintPair();
                MoveMemCursor(pa);
                ws.MemoryPlayView.Board.TestKeyDown(Keys.Enter);
                MoveMemCursor(pb);
                ws.MemoryPlayView.Board.TestKeyDown(Keys.Enter);
                if (!capturedMemKbd)
                {
                    capturedMemKbd = true;
                    Pump();
                    Capture(form, screenshots, "wincheck-memory-kbd-cursor.png");
                }
            }
            Check(ws.CurrentMemory.Completed, "Keyboard-only Pexeso game did not complete");

            ws.StartNewMemory(MemorySize.Classic6x4, MemoryDeck.Mixed, seed: 21);
            mg = ws.CurrentMemory!;
            for (int p = 0; p < 4; p++)
            {
                var (pa, pb) = mg.FindHintPair();
                ws.FlipMemoryCard(pa);
                ws.FlipMemoryCard(pb);
            }
            int openCard = Array.FindIndex(mg.Matched, m => !m);
            ws.FlipMemoryCard(openCard);
            mg.ElapsedSeconds = 62;
            ws.MemoryPlayView.RefreshState();
            Pump();
            Capture(form, screenshots, "arcade060-memory-dark.png");
            ws.MemoryPlayView.SelectBoardTheme(ArcadeVisualThemes.EmeraldId);
            Pump();
            Capture(form, screenshots, "arcade060-memory-emerald.png");
            ws.MemoryPlayView.SelectBoardTheme(ArcadeVisualThemes.ObsidianId);
            Pump();

            // Point 6: overwrite confirmation 'No' keeps active Memory game intact
            bool promptMem = false;
            ws.ConfirmOverride = _ => { promptMem = true; return false; };
            ws.ShowMemorySetup();
            Pump();
            Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "MemoryStartBtn").PerformClick();
            Pump();
            Check(promptMem && ws.ActiveScreen == ArcadeScreen.MemorySetup && ws.Document.ActiveMemory is { Moves: > 0 },
                "Memory overwrite prompt 'No' did not preserve active game");
            ws.ConfirmOverride = null;

            // Return to Home and verify Sudoku flow as well
            ws.ShowHome();
            Pump();
            Capture(form, screenshots, "arcade060-home-active-dark.png");

            // Click "Nastavit a hrát" on Arcade Home -> opens Sudoku Setup (still no game started!)
            FluentButton openSetupBtn = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "ArcadeHomeOpenSudoku");
            openSetupBtn.PerformClick();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.SudokuSetup && ws.CurrentGame is null,
                "Opening Sudoku Setup must not auto-start a game");
            Control setupVer = Descendants(ws).Single(c => c.Name == "SudokuSetupVersion");
            Check(setupVer.Visible && setupVer.Text == "v" + SudokuInfo.Version,
                $"Expected SudokuSetupVersion pill 'v{SudokuInfo.Version}', got '{setupVer.Text}'");

            Capture(form, screenshots, "arcade050-setup-dark.png");
            form.SetTheme(HubTheme.Light);
            Pump();
            Capture(form, screenshots, "arcade050-setup-light.png");
            form.SetTheme(HubTheme.Dark);
            Pump();

            // Manually click "Spustit hru" to start Sudoku
            FluentButton startBtn = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "SudokuStartBtn");
            startBtn.PerformClick();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.SudokuPlay && ws.CurrentGame is not null,
                "Manual Start button did not launch SudokuPlay");

            // Use deterministic seed 42 for consistent visual verification
            ws.StartNewGame(SudokuDifficulty.Medium, seed: 42);
            Pump();

            SudokuGame game = ws.CurrentGame!;
            var empties = Enumerable.Range(0, 81).Where(i => !game.IsGiven(i)).ToArray();
            game.InputDigit(empties[0], game.Solution[empties[0]], autoClearNotes: true);
            game.InputDigit(empties[1], game.Solution[empties[1]], autoClearNotes: true);
            game.InputDigit(empties[2], game.Solution[empties[2]], autoClearNotes: true);
            game.ToggleNote(empties[3], 1);
            game.ToggleNote(empties[3], 4);
            game.ToggleNote(empties[3], 7);
            game.ToggleNote(empties[3], 9);
            game.ToggleNote(empties[4], 2);
            game.ToggleNote(empties[4], 5);

            int row5 = empties[5] / 9;
            int conflictingDigit = Enumerable.Range(0, 9).Select(c => game.Values[row5 * 9 + c]).First(v => v > 0);
            game.InputDigit(empties[5], conflictingDigit, autoClearNotes: false);
            game.SelectedIndex = empties[0];
            game.ElapsedSeconds = 187;
            ws.PlayView.RefreshState();
            Pump();

            // Verify old right-side keypad buttons are gone
            Check(!Descendants(ws).OfType<FluentButton>().Any(b => b.Name.StartsWith("SudokuNum", StringComparison.Ordinal)),
                "Old right-side SudokuNum buttons should no longer exist");

            Capture(form, screenshots, "arcade040-obsidian-dark-1280.png");

            // Open floating MS Sudoku style pointer cell picker on an empty cell and verify non-overlapping placement
            int pickerCell = empties[6];
            ws.PlayView.OpenPickerForCell(pickerCell);
            Pump();
            SudokuCellPicker picker = ws.PlayView.Picker;
            Check(picker.Visible && picker.CellIndex == pickerCell, "Floating cell picker did not open for target cell");
            Rectangle cellRectBoard = ws.Board.CellBounds(pickerCell);
            Rectangle cellRectArena = new(ws.Board.Left + cellRectBoard.Left, ws.Board.Top + cellRectBoard.Top, cellRectBoard.Width, cellRectBoard.Height);
            Check(!picker.Bounds.IntersectsWith(cellRectArena), "Floating cell picker overlapped the clicked cell");
            Check(picker.Parent is not null && picker.Parent.ClientRectangle.Contains(picker.Bounds),
                "Floating cell picker overflowed its container bounds at 1280x860");
            Capture(form, screenshots, "arcade040-picker-obsidian-dark-1280.png");

            // Switch board themes and capture each look (Paper, Sapphire, Emerald)
            ws.PlayView.SelectBoardTheme(SudokuVisualThemes.PaperId);
            Pump();
            ws.PlayView.OpenPickerForCell(pickerCell);
            Pump();
            Check(ws.Document.Preferences.BoardTheme == SudokuVisualThemes.PaperId, "BoardTheme 'paper' was not persisted");
            Capture(form, screenshots, "arcade040-picker-paper-dark-1280.png");

            ws.PlayView.SelectBoardTheme(SudokuVisualThemes.SapphireId);
            Pump();
            ws.PlayView.OpenPickerForCell(pickerCell);
            Pump();
            Capture(form, screenshots, "arcade040-picker-sapphire-dark-1280.png");

            ws.PlayView.SelectBoardTheme(SudokuVisualThemes.EmeraldId);
            Pump();
            ws.PlayView.OpenPickerForCell(pickerCell);
            Pump();
            Capture(form, screenshots, "arcade040-picker-emerald-dark-1280.png");

            // Back to Obsidian + Light Shell theme with floating picker open
            ws.PlayView.SelectBoardTheme(SudokuVisualThemes.ObsidianId);
            form.SetTheme(HubTheme.Light);
            Pump();
            ws.PlayView.OpenPickerForCell(pickerCell);
            Pump();
            Capture(form, screenshots, "arcade040-picker-obsidian-light-1280.png");

            // Switch picker to Pencil mode -> clicking a digit toggles note and keeps picker open
            form.SetTheme(HubTheme.Dark);
            Pump();
            int pencilCell = empties[3]; // already has notes 1,4,7,9
            ws.PlayView.OpenPickerForCell(pencilCell, forcePencil: true);
            Pump();
            Check(picker.Visible && picker.PencilMode, "Picker did not open in Pencil mode");
            picker.TestClickDigit(2);
            Pump();
            Check(picker.Visible, "Picker should stay open after toggling a pencil note");
            Check((game.Notes[pencilCell] & (1 << 1)) != 0, "Picker pencil click did not toggle note 2");
            Capture(form, screenshots, "arcade040-picker-pencil-dark-1280.png");

            // Compact 840x600 window with floating picker open (must stay inside container bounds)
            form.Size = new Size(840, 600);
            Pump();
            ws.PlayView.OpenPickerForCell(empties[6]);
            Pump();
            Check(picker.Visible && picker.Parent is not null && picker.Parent.ClientRectangle.Contains(picker.Bounds),
                "Floating cell picker overflowed its container bounds at 840x600");
            Capture(form, screenshots, "arcade040-picker-dark-840.png");

            // Switch back to Number mode, pick a digit -> enters digit and auto-closes picker; then Clear via picker
            form.Size = new Size(1280, 860);
            Pump();
            ws.PlayView.OpenPickerForCell(pickerCell);
            picker.TestSetMode(false);
            Pump();
            int expectedDigit = game.Solution[pickerCell];
            picker.TestClickDigit(expectedDigit);
            Pump();
            Check(!picker.Visible, "Picker should close automatically after placing a number");
            Check(game.Values[pickerCell] == expectedDigit, "Picker did not enter the selected digit");

            ws.PlayView.OpenPickerForCell(pickerCell);
            Pump();
            picker.TestClickClear();
            Pump();
            Check(!picker.Visible && game.Values[pickerCell] == 0, "Picker clear action did not erase cell and close");

            // Pause visual
            FluentButton pauseBtn = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "SudokuPause");
            pauseBtn.PerformClick();
            Pump();
            Check(game.Paused, "Pause button did not pause game");
            pauseBtn.PerformClick();
            Pump();

            // Complete an Easy game via Hint -> verify Victory + stats
            ws.StartNewGame(SudokuDifficulty.Easy, seed: 99);
            SudokuGame quick = ws.CurrentGame!;
            var quickEmpty = Enumerable.Range(0, 81).Where(i => !quick.IsGiven(i)).ToArray();
            for (int k = 0; k < quickEmpty.Length - 1; k++)
                quick.InputDigit(quickEmpty[k], quick.Solution[quickEmpty[k]], autoClearNotes: false);
            quick.SelectedIndex = quickEmpty[^1];
            quick.ElapsedSeconds = 94;
            ws.PlayView.TriggerHint();
            Pump();
            Check(quick.Completed && ws.Document.SudokuStats.TotalWon == 1, "Victory did not record win in workspace");
            Capture(form, screenshots, "arcade040-victory-dark-1280.png");

            // Go back to Setup, pick Daily Challenge, start manually, enter 1 digit via floating picker, and close Shell
            ws.ShowSudokuSetup();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.SudokuSetup, "Back to Setup failed");
            FluentButton modeDaily = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "SudokuModeDaily");
            modeDaily.PerformClick();
            Pump();
            startBtn.PerformClick();
            Pump();

            SudokuGame daily = ws.CurrentGame!;
            Check(daily.DailyDate == new DateOnly(2027, 1, 1), "Daily Challenge did not start");
            int firstDailyEmpty = Array.FindIndex(daily.Givens, v => v == 0);
            ws.PlayView.OpenPickerForCell(firstDailyEmpty);
            ws.PlayView.Picker.TestSetMode(false);
            ws.PlayView.Picker.TestClickDigit(daily.Solution[firstDailyEmpty]);
            Pump();

            form.Close();
            Pump(() => form.IsDisposed);
        }

        // Session 2: reopen Arcade -> must STILL open on Arcade Home (not auto-start!), show Resume option, and resume saved Daily game
        {
            using var tasks = new TaskService();
            using var arcade = new ArcadeModule(null, fixedTime);
            using var host = new ModuleHost([arcade], new HubPaths(dataRoot), tasks);
            using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot));
            form.Bounds = new Rectangle(40, 40, 1280, 860);
            form.Show();
            form.OpenModule(ArcadeModule.Id);
            Pump();

            ArcadeWorkspace ws = arcade.Workspace!;
            Check(ws.ActiveScreen == ArcadeScreen.Home && ws.CurrentGame is null,
                "Reopening Arcade with a saved game must still land on Home without auto-starting");
            Check(ws.Document.SudokuStats.TotalWon == 1, "Saved win count was not restored");
            // Point 7: all 4 saved games (Sudoku, Minesweeper, 2048, Memory) persist across app close/reopen and resume cleanly
            FluentButton homeResume = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "ArcadeHomeResumeSudoku");
            FluentButton homeResumeMines = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "ArcadeHomeResumeMines");
            FluentButton homeResume2048 = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "ArcadeHomeResume2048");
            FluentButton homeResumeMem = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "ArcadeHomeResumeMemory");
            Check(homeResume.Visible && homeResumeMines.Visible && homeResume2048.Visible && homeResumeMem.Visible,
                "Arcade Home did not show Resume buttons for all 4 saved games after restart");
            Capture(form, screenshots, "arcade020-home-resume-dark.png");

            ws.ResumeSavedMinesweeper();
            Check(ws.ActiveScreen == ArcadeScreen.MinesweeperPlay && ws.CurrentMinesweeper is { Generated: true, RevealedCount: > 0 },
                "Saved Minesweeper did not resume after app restart");
            ws.ResumeSavedGame2048();
            Check(ws.ActiveScreen == ArcadeScreen.Game2048Play && ws.CurrentGame2048 is not null,
                "Saved 2048 did not resume after app restart");
            ws.ResumeSavedMemory();
            Check(ws.ActiveScreen == ArcadeScreen.MemoryPlay && ws.CurrentMemory is { MatchedPairs: 4 },
                "Saved Memory did not resume after app restart");

            // Check Setup also shows Resume Banner Card
            ws.ShowSudokuSetup();
            Pump();
            Capture(form, screenshots, "arcade020-setup-resume-dark.png");
            FluentButton setupResume = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "SudokuResumeBtn");
            Check(setupResume.Visible, "Setup screen did not show Resume button");
            setupResume.PerformClick();
            Pump();

            Check(ws.ActiveScreen == ArcadeScreen.SudokuPlay && ws.CurrentGame is not null, "Resume did not enter SudokuPlay");
            Check(ws.CurrentGame!.DailyDate == new DateOnly(2027, 1, 1), "Saved daily game was not restored on resume");
            int firstDailyEmpty = Array.FindIndex(ws.CurrentGame.Givens, v => v == 0);
            Check(ws.CurrentGame.Values[firstDailyEmpty] == ws.CurrentGame.Solution[firstDailyEmpty],
                "Saved digit in daily game was not restored");

            form.Close();
            Pump(() => form.IsDisposed);
        }

        // Session 3: corrupted arcade.json must display global error banner on Home and inside every new game
        {
            using var corruptDir = new TempDir();
            string arcadeDir = Path.Combine(corruptDir.Root, "Modules", "Arcade");
            Directory.CreateDirectory(arcadeDir);
            File.WriteAllText(Path.Combine(arcadeDir, ArcadeStore.FileName), "{not-valid-json");

            using var tasks = new TaskService();
            using var arcade = new ArcadeModule(null, fixedTime);
            using var host = new ModuleHost([arcade], new HubPaths(corruptDir.Root), tasks);
            using var form = new MainForm(host, tasks, new ShellSettingsStore(corruptDir.Root));
            form.Bounds = new Rectangle(40, 40, 1280, 860);
            form.Show();
            form.OpenModule(ArcadeModule.Id);
            Pump();

            ArcadeWorkspace ws = arcade.Workspace!;
            Control banner = Descendants(ws).Single(c => c.Name == "ArcadeNoticeBanner");
            Check(banner.Visible, "Global save/load error banner must be visible on Arcade Home when arcade.json is corrupt");

            ws.StartNewMinesweeper(MinesweeperDifficulty.Beginner, seed: 1);
            Pump();
            Check(banner.Visible, "Global save/load error banner must remain visible inside Minesweeper");

            ws.StartNewGame2048(Game2048Size.Grid4, seed: 1);
            Pump();
            Check(banner.Visible, "Global save/load error banner must remain visible inside 2048");

            ws.StartNewMemory(MemorySize.Small4x4, MemoryDeck.Mixed, seed: 1);
            Pump();
            Check(banner.Visible, "Global save/load error banner must remain visible inside Memory");
            Capture(form, screenshots, "arcade060-notice-banner.png");

            form.Close();
            Pump(() => form.IsDisposed);
        }
    }

    private static void Capture(Form form, string? folder, string fileName)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        form.Refresh();
        Pump();
        using var bmp = new Bitmap(Math.Max(1, form.Width), Math.Max(1, form.Height), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            nint hdc = g.GetHdc();
            try { PrintWindow(form.Handle, hdc, 2); }
            finally { g.ReleaseHdc(hdc); }
        }
        bmp.Save(Path.Combine(folder, fileName), ImageFormat.Png);
    }

    private static void Pump(Func<bool>? until = null, int timeoutMs = 4000)
    {
        var sw = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            if (until is null || until()) return;
            Thread.Sleep(15);
        } while (sw.ElapsedMilliseconds < timeoutMs);
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control grand in Descendants(child)) yield return grand;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("Fixed", now.Offset, "Fixed", "Fixed");
    }

    private sealed class TempDir : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-arcade-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Root);
        public void Dispose()
        {
            try { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); } catch { }
        }
    }
}
