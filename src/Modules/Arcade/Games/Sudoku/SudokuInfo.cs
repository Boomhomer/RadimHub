using RadimHub.Contracts;

namespace RadimHub.Modules.Arcade.Sudoku;

/// <summary>Independent metadata and authoritative version of the Sudoku mini-game.</summary>
public static class SudokuInfo
{
    public const string Id = "Sudoku";
    public const string ArcadeModuleId = "Arcade";
    public const string Title = "Sudoku";
    public const string Description = "Klasická logická hra 9×9 s garantovaně jediným řešením.";

    /// <summary>Authoritative version read from RadimHub.Arcade.Sudoku.csproj assembly metadata.</summary>
    public static string Version => ComponentVersion.Of(typeof(SudokuInfo));
}
