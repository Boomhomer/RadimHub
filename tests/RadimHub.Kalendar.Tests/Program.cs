using System.Text;
using RadimHub.Modules.Kalendar.Data;

// Testy Kalendáře. Používají jen smyšlená data a vlastní dočasné složky; skutečnou
// datovou složku RadimHubu nečtou ani nemění. Bez externích testovacích balíčků.
internal static partial class Program
{
    private static int _passed, _failed;
    private static string[] _only = [];

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is ["--storage-writer-child", var root]) return StorageTests.WriterChild(root);
        // --only "část názvu|další": spustí jen testy, jejichž název obsahuje některou část.
        int only = Array.IndexOf(args, "--only");
        if (only >= 0) _only = args[only + 1].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (args.Contains("--restore"))
        {
            // SPB-07B: záloha a obnova Kalendáře včetně zmrazení skutečného editoru.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            TransferTests.Register(Run);
            int shots = Array.IndexOf(args, "--screenshots");
            UiTests.RegisterRestore(Run, shots >= 0 ? args[shots + 1] : null);
        }
        else if (args.Contains("--dpi"))
        {
            // RH-077 CAL-S4: kvalifikace rozložení při systémovém DPI tohoto přihlášení (snímky do zadané složky).
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            UiTests.RegisterDpi(Run, args[Array.IndexOf(args, "--dpi") + 1]);
        }
        else if (args.Contains("--cal-vis"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shots = Array.IndexOf(args, "--screenshots");
            UiTests.RegisterCalVis(Run, shots >= 0 ? args[shots + 1] : null);
        }
        else if (args.Contains("--ui"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            // Skutečnou schránku Windows testy použijí jen s výslovným přepínačem --clipboard.
            UiTests.Register(Run, index >= 0 ? args[index + 1] : null, args.Contains("--clipboard"));
        }
        else { Run("CAL-EVT model", Events); Run("CAL-EVT review", ReviewEvents); DataTests.Register(Run); }
        Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action action)
    {
        if (_only.Length > 0 && !_only.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase))) return;
        try { action(); _passed++; Console.WriteLine("PASS: " + name); }
        catch (Exception exception) { _failed++; Console.WriteLine("FAIL: " + name + "\n" + exception); }
    }
}

internal static class Assert
{
    public static void True(bool condition, string message = "Assertion failed")
    { if (!condition) throw new InvalidOperationException(message); }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException((message ?? "Values differ") + $": expected <{expected}>, actual <{actual}>");
    }

    public static void SameBytes(byte[] expected, string path) =>
        True(expected.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "File bytes changed");
}

internal sealed class TempFolder : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-kalendar-tests-" + Guid.NewGuid().ToString("N"));
    public string File => Path.Combine(Root, CalendarStore.FileName);
    public TempFolder() => Directory.CreateDirectory(Root);
    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            System.IO.File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(Root, true);
    }
}

internal sealed class ManualTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
    /// <summary>Místní pásmo testu; výchozí UTC, testy změny času nastaví Europe/Prague.</summary>
    public TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Utc;
    public override TimeZoneInfo LocalTimeZone => Zone;
    public void Advance(TimeSpan by) => Now += by;
}
