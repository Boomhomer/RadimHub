namespace RadimHub.Storage;

/// <summary>
/// Bounded retry for a rename or replace that a foreign file system filter can obstruct for a
/// few milliseconds after a file was written, for example a real-time scanner. Windows then
/// reports ERROR_ACCESS_DENIED or a sharing violation although no cooperating writer holds the
/// file. The optional check runs before every attempt, so a retry never skips a revision check.
/// </summary>
public static class TransientFileSystem
{
    private const int AccessDenied = unchecked((int)0x80070005);
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);
    private static readonly int[] Delays = [5, 10, 20, 40, 80, 160];

    public static void Run(Action operation, Action? check = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        for (int attempt = 0; ; attempt++)
        {
            check?.Invoke();
            try
            {
                operation();
                return;
            }
            catch (Exception error) when (attempt < Delays.Length && IsTransient(error))
            {
                Thread.Sleep(Delays[attempt]);
            }
        }
    }

    public static bool IsTransient(Exception error) => error switch
    {
        UnauthorizedAccessException { HResult: AccessDenied } => true,
        IOException { HResult: SharingViolation or LockViolation } => true,
        _ => false
    };
}
