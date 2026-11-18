using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.ImageProcessing;

internal static class SafeFiles
{
    internal static string FullPath(string path)
    {
        Validation.Require(!string.IsNullOrWhiteSpace(path), ImageErrorCode.InvalidOptions, "Chybí cesta k souboru.");
        Validation.Require(path.Split('\\', '/').Where(s => s is not ("." or "..")).All(s => !s.EndsWith(' ') && !s.EndsWith('.')),
            ImageErrorCode.InvalidOptions, "Cesta obsahuje normalizovaný název s koncovou tečkou nebo mezerou.");
        string full = Path.GetFullPath(path);
        Validation.Require(!full.StartsWith(@"\\?\", StringComparison.Ordinal) && !full.StartsWith(@"\\.\", StringComparison.Ordinal),
            ImageErrorCode.InvalidOptions, "Speciální cesty zařízení nejsou podporovány.");
        string relative = full[Path.GetPathRoot(full)!.Length..].Trim(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (relative.Length == 0) return full; // A directory/UNC share root; file operations still validate their own target.
        foreach (string segment in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            string stem = segment.Split('.')[0].ToUpperInvariant();
            Validation.Require(segment.Length > 0 && !segment.Contains(':') && !segment.EndsWith('.') && !segment.EndsWith(' ') &&
                stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
                !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                    stem[3] is >= '1' and <= '9' or '¹' or '²' or '³'), ImageErrorCode.InvalidOptions, "Cesta obsahuje nepodporovaný název nebo alternativní datový stream.");
        }
        return full;
    }

    internal static void RejectExistingDestination(string inputPath, FileStream source, string outputPath)
    {
        Validation.Require(!string.Equals(inputPath, outputPath, StringComparison.OrdinalIgnoreCase), ImageErrorCode.SourceDestinationConflict,
            "Výstup nesmí být zdrojovým souborem.");
        if (!File.Exists(outputPath)) return;
        try
        {
            using var target = new FileStream(outputPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (GetFileInformationByHandleEx(source.SafeFileHandle, 18, out var a, 24) &&
                GetFileInformationByHandleEx(target.SafeFileHandle, 18, out var b, 24) && a.Equals(b))
                throw new ProcessingFailure(ImageErrorCode.SourceDestinationConflict, "Výstup je odkazem na zdrojový soubor.");
        }
        catch (IOException) { } // Still refuse the existing destination, even if identity cannot be read.
        catch (UnauthorizedAccessException) { }
        throw new ProcessingFailure(ImageErrorCode.Collision, "Výstup již existuje; nebyl přepsán.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct FileIdentity(ulong Volume, ulong IdLow, ulong IdHigh);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass,
        out FileIdentity information, uint bufferSize);
}
