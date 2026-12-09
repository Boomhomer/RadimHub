using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RadimHub.Controls;

/// <summary>The state of a local location before a shell action, found without opening the file.</summary>
public enum ShellLocationState { Ready, Missing, NotAFile, Unavailable, Invalid }

/// <summary>What a check found: the state, the folder of a file that is gone (when it still exists) and the reason.</summary>
public sealed record ShellLocationCheck(ShellLocationState State, string? Folder, string? Problem)
{
    public bool Ready => State == ShellLocationState.Ready;
}

/// <summary>
/// Controlled shell actions over local files and folders shared by modules (IC-E7, RH-076): open a file with its
/// associated application, show a file selected in Explorer, open a folder. Every action takes a fully qualified path that
/// it checks first; nothing is passed to a command line, a path never becomes a command or its arguments. Opening a file
/// is allowed only for the types the caller accepts. The checks may block on an unavailable network location: call these
/// methods off the user interface thread.
/// </summary>
public static class ShellLocations
{
    /// <summary>Checks a path of a file (or of a folder with <paramref name="folder"/>) without opening it.</summary>
    public static ShellLocationCheck Check(string? path, bool folder = false)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
            path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            return new(ShellLocationState.Invalid, null, "Cesta není platná úplná cesta k místnímu nebo síťovému umístění.");
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        { return new(ShellLocationState.Invalid, null, "Cesta není platná: " + error.Message); }
        try
        {
            var attributes = File.GetAttributes(full);
            bool directory = (attributes & FileAttributes.Directory) != 0;
            if (directory != folder)
                return new(ShellLocationState.NotAFile, null, folder ? "Cesta nevede na složku." : "Cesta nevede na soubor, ale na složku.");
            return new(ShellLocationState.Ready, folder ? full : Path.GetDirectoryName(full), null);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            string? parent = Path.GetDirectoryName(full);
            bool parentExists = false;
            try { parentExists = parent is not null && Directory.Exists(parent); }
            catch (Exception inner) when (inner is IOException or UnauthorizedAccessException) { }
            return new(ShellLocationState.Missing, parentExists ? parent : null,
                (folder ? "Složka" : "Soubor") + " na tomto místě už není (byl přesunut, přejmenován nebo smazán).");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new(ShellLocationState.Unavailable, null, "Umístění není dostupné: " + error.Message);
        }
    }

    /// <summary>Opens an existing file with the application associated with its type; refuses a type the caller does not accept.</summary>
    /// <returns>Null when the file was handed to its application, otherwise the reason.</returns>
    public static string? OpenFile(string path, Func<string, bool> acceptedType)
    {
        ArgumentNullException.ThrowIfNull(acceptedType);
        var check = Check(path);
        if (!check.Ready) return check.Problem;
        string full = Path.GetFullPath(path);
        if (!acceptedType(full)) return "Tento typ souboru se z Prismu neotevírá.";
        try
        {
            // ShellExecute with the "open" verb of the file's type: the path is the document, never a command line.
            using var process = Process.Start(new ProcessStartInfo(full) { UseShellExecute = true, Verb = "open", ErrorDialog = false });
            return null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        { return "Soubor nelze otevřít: " + error.Message; }
    }

    /// <summary>Opens an existing folder in Explorer.</summary>
    public static string? OpenFolder(string path)
    {
        var check = Check(path, folder: true);
        if (!check.Ready) return check.Problem;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(check.Folder!) { UseShellExecute = true, Verb = "open", ErrorDialog = false });
            return null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        { return "Složku nelze otevřít: " + error.Message; }
    }

    /// <summary>
    /// Shows an existing file selected in its folder in Explorer (through the shell namespace, without a command line).
    /// </summary>
    public static string? ShowInFolder(string path)
    {
        var check = Check(path);
        if (!check.Ready) return check.Problem;
        string full = Path.GetFullPath(path);
        string? problem = null;
        // The shell namespace needs COM; a dedicated single-threaded apartment does not depend on the calling thread.
        var thread = new Thread(() => problem = Select(full)) { IsBackground = true, Name = "RadimHub shell selection" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return problem;
    }

    private static string? Select(string path)
    {
        int initialized = CoInitializeEx(0, 2); // COINIT_APARTMENTTHREADED
        nint item = 0;
        try
        {
            int result = SHParseDisplayName(path, 0, out item, 0, out _);
            if (result < 0 || item == 0) return "Soubor nelze najít v Průzkumníku (0x" + result.ToString("X8") + ").";
            result = SHOpenFolderAndSelectItems(item, 0, null, 0);
            return result < 0 ? "Průzkumník soubor nezobrazil (0x" + result.ToString("X8") + ")." : null;
        }
        finally
        {
            if (item != 0) Marshal.FreeCoTaskMem(item);
            if (initialized >= 0) CoUninitialize();
        }
    }

    [DllImport("ole32.dll")] private static extern int CoInitializeEx(nint reserved, int model);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, nint bindContext, out nint item, uint attributesIn, out uint attributesOut);
    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(nint folder, uint count, nint[]? items, uint flags);
}
