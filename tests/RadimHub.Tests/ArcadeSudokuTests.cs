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

        // Memory (Pexeso): pairs, match streak, mismatch resolution, hint and completion
        var mem = new MemoryGame(MemorySize.Small4x4, MemoryDeck.Mixed, seed: 12);
        Check(mem.TotalCards == 16 && mem.TotalPairs == 8, "Memory 4x4 dimensions mismatch");
        var (ha, hb) = mem.FindHintPair();
        Check(ha >= 0 && hb >= 0 && mem.IconIds[ha] == mem.IconIds[hb], "Memory hint did not find a matching pair");
        Check(mem.FlipCard(ha).Outcome == FlipOutcome.FirstCard, "First card flip failed");
        Check(mem.FlipCard(hb).Outcome == FlipOutcome.Match && mem.MatchedPairs == 1 && mem.CurrentStreak == 1, "Matching pair failed");
        // Complete all remaining pairs
        while (!mem.Completed)
        {
            var (a, b) = mem.FindHintPair();
            mem.FlipCard(a);
            mem.FlipCard(b);
        }
        Check(mem.Completed && mem.MatchedPairs == 8, "Memory game did not complete");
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

        ArcadeDocument toSave = doc with
        {
            SudokuStats = doc.SudokuStats
                .RecordWin(SudokuDifficulty.Easy, 95, null)
                .RecordWin(SudokuDifficulty.Medium, 210, new DateOnly(2026, 12, 31)),
            ActiveSudoku = game.ToSaved()
        };
        Check(storeA.Save(toSave, out string? saveErr), "Save failed: " + saveErr);

        var reloaded = new ArcadeStore(tempA.Root).ReadSnapshot();
        Check(reloaded.SudokuStats.TotalWon == 2 && reloaded.SudokuStats.Easy.BestSeconds == 95, "Stats round-trip failed");
        Check(reloaded.ActiveSudoku is { ElapsedSeconds: 142 } && reloaded.ActiveSudoku.Values[empty] == game.Solution[empty],
            "Active game round-trip failed");

        // Backup V2 capture + Merge restore into tempB that already has a different win
        var storeB = new ArcadeStore(tempB.Root);
        storeB.Load();
        ArcadeDocument localB = ArcadeDocument.Empty with
        {
            SudokuStats = ArcadeDocument.Empty.SudokuStats
                .RecordWin(SudokuDifficulty.Easy, 80, null)
                .RecordWin(SudokuDifficulty.Hard, 350, new DateOnly(2027, 1, 1))
        };
        Check(storeB.Save(localB, out saveErr), "Local B save failed: " + saveErr);

        BackupAdapter adapter = ArcadeTransfer.Backup(tempA.Root);
        Check(adapter.Id == ArcadeStore.ComponentId && adapter.PayloadVersion == ArcadeTransfer.PayloadVersion, "Adapter metadata mismatch");
        JsonElement payloadEl = JsonSerializer.SerializeToElement(reloaded, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        var component = new BackupComponent(adapter.Id, adapter.PayloadVersion, payloadEl, BackupComponentStatus.Supported);

        IRestoreTarget targetB = ArcadeTransfer.Restore(tempB.Root);
        TargetPreview mergePreview = targetB.Plan(component, RestoreMode.Merge, [], new PathRemapper([]));
        ArcadeDocument merged = ArcadeDocument.Decode(mergePreview.Candidate);
        Check(merged.SudokuStats.Easy.BestSeconds == 80, "Merge did not keep faster Easy best time");
        Check(merged.SudokuStats.Medium.Won == 1 && merged.SudokuStats.Hard.Won == 1, "Merge lost difficulty wins");
        Check(merged.SudokuStats.CompletedDailies.Count == 2, "Merge did not union completed dailies");
        Check(merged.ActiveSudoku is { ElapsedSeconds: 142 }, "Merge did not preserve incoming active game when local had none");

        TargetPreview replacePreview = targetB.Plan(component, RestoreMode.Replace, [], new PathRemapper([]));
        ArcadeDocument replaced = ArcadeDocument.Decode(replacePreview.Candidate);
        Check(replaced.SudokuStats.Easy.BestSeconds == 95 && replaced.SudokuStats.Hard.Won == 0, "Replace did not replace stats");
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
            ws.CurrentMinesweeper!.Reveal(119); // center safe opening
            int mFlag1 = Array.FindIndex(ws.CurrentMinesweeper.Mines, m => m);
            int mFlag2 = Array.FindLastIndex(ws.CurrentMinesweeper.Mines, m => m);
            ws.CurrentMinesweeper.ToggleMark(mFlag1);
            ws.CurrentMinesweeper.ToggleMark(mFlag2);
            ws.CurrentMinesweeper.ElapsedSeconds = 74;
            ws.MinesPlayView.RefreshState();
            Pump();
            Capture(form, screenshots, "arcade060-mines-dark.png");
            ws.MinesPlayView.SelectBoardTheme(ArcadeVisualThemes.PaperId);
            Pump();
            Capture(form, screenshots, "arcade060-mines-paper.png");
            ws.MinesPlayView.SelectBoardTheme(ArcadeVisualThemes.ObsidianId);
            Pump();

            // Verify 2048 Setup + Play + visual captures (Obsidian + Sapphire)
            ws.ShowGame2048Setup();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.Game2048Setup, "2048 setup failed");
            Control g2048Ver = Descendants(ws).Single(c => c.Name == "Game2048SetupVersion");
            Check(g2048Ver.Visible && g2048Ver.Text == "v" + Game2048Info.Version, "2048 setup version badge mismatch");
            ws.StartNewGame2048(Game2048Size.Grid4, seed: 99);
            // Populate realistic mid-game tiles to showcase gradient palette & glow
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

            // Verify Pexeso (Memory) Setup + Play + visual captures (Obsidian + Emerald)
            ws.ShowMemorySetup();
            Pump();
            Check(ws.ActiveScreen == ArcadeScreen.MemorySetup, "Memory setup failed");
            Control memVer = Descendants(ws).Single(c => c.Name == "MemorySetupVersion");
            Check(memVer.Visible && memVer.Text == "v" + MemoryInfo.Version, "Memory setup version badge mismatch");
            ws.StartNewMemory(MemorySize.Classic6x4, MemoryDeck.Mixed, seed: 21);
            var mg = ws.CurrentMemory!;
            for (int p = 0; p < 4; p++)
            {
                var (pa, pb) = mg.FindHintPair();
                mg.FlipCard(pa);
                mg.FlipCard(pb);
            }
            // Leave one card flipped face-up so both matched and active face-up cards are visible
            int openCard = Array.FindIndex(mg.Matched, m => !m);
            mg.FlipCard(openCard);
            mg.ElapsedSeconds = 62;
            ws.MemoryPlayView.RefreshState();
            Pump();
            Capture(form, screenshots, "arcade060-memory-dark.png");
            ws.MemoryPlayView.SelectBoardTheme(ArcadeVisualThemes.EmeraldId);
            Pump();
            Capture(form, screenshots, "arcade060-memory-emerald.png");
            ws.MemoryPlayView.SelectBoardTheme(ArcadeVisualThemes.ObsidianId);
            Pump();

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
            FluentButton homeResume = Descendants(ws).OfType<FluentButton>().Single(b => b.Name == "ArcadeHomeResumeSudoku");
            Check(homeResume.Visible, "Arcade Home did not show Resume button for saved game");
            Capture(form, screenshots, "arcade020-home-resume-dark.png");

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
