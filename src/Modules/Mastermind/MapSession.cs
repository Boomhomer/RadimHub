using SkiaSharp;

namespace RadimHub.Mastermind;

/// <summary>
/// Stav jedné otevřené mapy. Editor a renderer jsou společné; relace drží jen to, co se mezi mapami liší.
/// </summary>
internal sealed class MapSession(History history, Source? source, string recovery)
{
    public History History { get; set; } = history;
    public Map Document => History.Current;
    public Source? Source { get; set; } = source;

    /// <summary>Naposledy zapsaná zotavovací kopie a mapa, ze které vznikla.</summary>
    public Source? Draft { get; set; }
    public Map? Drafted { get; set; }
    public string Recovery { get; set; } = recovery;

    // Stav editoru uložený při odchodu z mapy.
    public Guid[] Selected { get; set; } = [history.Current.RootId];
    public Relation? Relation { get; set; }
    public Guid? Graphic { get; set; }
    public bool AutoFit { get; set; } = true;
    public float Scale { get; set; } = 1;
    public SKPoint Center { get; set; }

    /// <summary>Nová mapa, do které uživatel ještě nesáhl; otevření souboru ji nahradí.</summary>
    public bool Untouched => Source == null && Draft == null && !History.Dirty && !History.CanUndo && !History.CanRedo
        && Document.Others.Length == 0 && Document.Nodes.Length == 1;

    public string FileName => Source == null ? "Nová mapa" : Path.GetFileName(Source.Path);
}

/// <summary>Pojmenování zotavovacích kopií: recovery.mmind (shodně s 0.6.2) a recovery-2.mmind a další.</summary>
internal static class RecoveryFiles
{
    private const string First = "recovery.mmind", Prefix = "recovery-", Suffix = ".mmind";
    private const int Highest = 99;

    private static string Name(int slot) => slot == 1 ? First : $"{Prefix}{slot}{Suffix}";

    private static int Slot(string name)
    {
        if (name.Equals(First, StringComparison.OrdinalIgnoreCase)) return 1;
        for (int slot = 2; slot <= Highest; slot++)
            if (name.Equals(Name(slot), StringComparison.OrdinalIgnoreCase)) return slot;
        return 0;
    }

    public static bool Is(string directory, string path) => Slot(Path.GetFileName(path)) > 0
        && string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(directory).TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase);

    public static string[] Existing(string directory) => !Directory.Exists(directory) ? []
        : Directory.EnumerateFiles(directory, "recovery*.mmind").Where(p => Slot(Path.GetFileName(p)) > 0)
            .OrderBy(p => Slot(Path.GetFileName(p))).ToArray();

    public static string Free(string directory, IEnumerable<string> used)
    {
        var taken = used.ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int slot = 1; slot <= Highest; slot++)
        {
            string path = Path.Combine(directory, Name(slot));
            if (!taken.Contains(path) && !File.Exists(path)) return path;
        }
        throw new IOException("Ve složce Mastermindu je příliš mnoho zotavovacích kopií.");
    }
}
