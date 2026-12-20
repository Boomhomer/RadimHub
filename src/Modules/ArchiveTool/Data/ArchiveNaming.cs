using System.Globalization;
using System.IO.Compression;
using RadimHub.ArchiveProcessing;

namespace RadimHub.Modules.ArchiveTool.Data;

/// <summary>Naming rules (AT-C-02), real-path Drag &amp; Drop validation, and Czech UI formatting for Singularity.</summary>
public static class ArchiveNaming
{
    public static string ArchiveFileNameForInput(string inputPath)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(inputPath);
        bool isDir = Directory.Exists(trimmed);
        string name = Path.GetFileName(trimmed);
        if (string.IsNullOrEmpty(name)) name = "Archiv";
        if (!isDir)
        {
            string stem = Path.GetFileNameWithoutExtension(name);
            if (!string.IsNullOrEmpty(stem)) name = stem;
        }
        return EnsureZipExtension(name);
    }

    public static string DefaultCombinedName(DateTime localNow) =>
        $"Archiv_{localNow:yyyyMMdd_HHmmss}.zip";

    public static string EnsureZipExtension(string name)
    {
        string clean = name.Trim();
        if (clean.Length == 0) clean = "Archiv";
        while (clean.EndsWith(".zip.zip", StringComparison.OrdinalIgnoreCase))
            clean = clean[..^4];
        return clean.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? clean : clean + ".zip";
    }

    /// <summary>Accepts only real existing local filesystem paths from Drag &amp; Drop; rejects virtual items without temp copies.</summary>
    public static (IReadOnlyList<string> Accepted, IReadOnlyList<string> RejectedReasons) FilterDrop(IDataObject? data)
    {
        var accepted = new List<string>();
        var rejected = new List<string>();
        if (data == null || !data.GetDataPresent(DataFormats.FileDrop))
        {
            rejected.Add("Virtuální položky (např. přílohy e-mailů nebo obsah ZIP složky v Průzkumníku) nelze přidat. Přetáhněte skutečné soubory nebo složky z disku.");
            return (accepted, rejected);
        }
        if (data.GetData(DataFormats.FileDrop) is not string[] raw || raw.Length == 0)
        {
            rejected.Add("Přetažení neobsahuje žádné platné cesty souborového systému.");
            return (accepted, rejected);
        }
        foreach (string item in raw)
        {
            if (string.IsNullOrWhiteSpace(item)) { rejected.Add("Prázdná cesta."); continue; }
            if (item.StartsWith(@"\\", StringComparison.Ordinal))
            {
                rejected.Add($"Síťová cesta není podporována: {item}");
                continue;
            }
            if (!File.Exists(item) && !Directory.Exists(item))
            {
                rejected.Add($"Položka neexistuje jako skutečný soubor/složka na disku: {item}");
                continue;
            }
            accepted.Add(Path.GetFullPath(item));
        }
        return (accepted, rejected);
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "—";
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0
            ? string.Create(CultureInfo.GetCultureInfo("cs-CZ"), $"{bytes:N0} B")
            : string.Create(CultureInfo.GetCultureInfo("cs-CZ"), $"{v:0.##} {units[i]}");
    }

    /// <summary>Compression savings in percent; may be negative when the archive is larger than the input.</summary>
    public static string FormatSavings(long inputBytes, long outputBytes)
    {
        if (inputBytes <= 0) return "0 %";
        double pct = (1.0 - (double)outputBytes / inputBytes) * 100.0;
        return string.Create(CultureInfo.GetCultureInfo("cs-CZ"), $"{pct:+0.#;-0.#;0} %");
    }

    public static string LevelLabel(CompressionLevel level) => level switch
    {
        CompressionLevel.NoCompression => "Bez komprese",
        CompressionLevel.Fastest => "Rychlá",
        CompressionLevel.SmallestSize => "Vysoká",
        _ => "Normální"
    };

    public static string ConflictLabel(Conflict c) => c switch
    {
        Conflict.Skip => "Přeskočit",
        Conflict.Number => "Očíslovat",
        _ => "Nepřepsat (výchozí)"
    };

    public static string PhaseLabel(Phase phase) => phase switch
    {
        Phase.Inspect => "Kontrola struktury",
        Phase.Create => "Komprese",
        Phase.Verify => "Ověřování integrity",
        Phase.Extract => "Rozbalování",
        Phase.Publish => "Zveřejnění výsledku",
        _ => "Zpracování"
    };

    public static string OutcomeLabel(Outcome outcome) => outcome switch
    {
        Outcome.Completed => "Dokončeno",
        Outcome.Skipped => "Přeskočeno",
        Outcome.Rejected => "Odmítnuto",
        Outcome.Partial => "Částečné (vyžaduje zotavení)",
        Outcome.Cancelled => "Zrušeno",
        Outcome.Failed => "Selhalo",
        _ => outcome.ToString()
    };

    public static string ProblemLabel(Problem? problem) => problem switch
    {
        Problem.Corrupt => "Poškozený archiv",
        Problem.Unsupported => "Nepodporovaný formát, metoda nebo svazek",
        Problem.Encrypted => "Šifrovaný archiv (nepodporováno)",
        Problem.EncodingRequired => "Nejednoznačné kódování názvů (vyžaduje volbu)",
        Problem.Conflict => "Konflikt názvu, cesty nebo kolize",
        Problem.Limit => "Překročen bezpečnostní limit archivu",
        Problem.Io => "Chyba vstupu/výstupu nebo nedostatek místa",
        Problem.Cancelled => "Zrušeno uživatelem",
        _ => ""
    };

    public static string EntryTypeFromName(string name, bool directory)
    {
        if (directory) return "Složka";
        string ext = Path.GetExtension(name);
        return string.IsNullOrEmpty(ext) ? "Soubor" : $"Soubor {ext.TrimStart('.').ToUpperInvariant()}";
    }
}
