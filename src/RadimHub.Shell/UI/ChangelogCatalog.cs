using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>One released version of one component, read from its bundled CHANGELOG.md (SET-11).</summary>
internal sealed record ChangelogEntry(string Component, string Version, DateOnly? Date, string Title, IReadOnlyList<string> Lines)
{
    internal Version Number => System.Version.Parse(Version);
}

/// <summary>A system component of RadimNexus shown in O aplikaci (SET-10).</summary>
internal sealed record SystemComponent(string Name, string Description, HubIcon Icon, string Version);

/// <summary>
/// SET-10/11: the components of the application and the change history. The CHANGELOG.md files are embedded in the Shell at
/// build time (resources RadimHub.Changelog.&lt;Component&gt;); nothing is read from disk and no date comes from a file time.
/// </summary>
internal static partial class ChangelogCatalog
{
    internal const string ResourcePrefix = "RadimHub.Changelog.";

    /// <summary>The system components in display order; versions come from the assemblies (XmlWorker from its EXE).</summary>
    internal static IReadOnlyList<SystemComponent> Components() =>
    [
        new("Shell", "Hlavní okno, Domů, Nastavení a propojení modulů.", HubIcon.Hub, ComponentVersion.Of(typeof(MainForm))),
        new("Core", "Hostitel modulů, úlohy a společné služby.", HubIcon.Settings, ComponentVersion.Of(typeof(Core.ModuleHost))),
        new("Contracts", "Rozhraní mezi Shellem a moduly.", HubIcon.Links, ComponentVersion.Of(typeof(IModule))),
        new("Controls", "Sdílené ovládací prvky a jejich vzhled.", HubIcon.Palette, ComponentVersion.Of(typeof(Controls.FluentToggle))),
        new("Backup", "Tvorba a ověření záloh.", HubIcon.Archive, ComponentVersion.Of(typeof(Backup.AutomaticBackups))),
        new("Restore", "Bezpečná obnova dat ze zálohy.", HubIcon.Restore, ComponentVersion.Of(typeof(Restore.RecoveryRootPermissionsException))),
        new("Integration", "Plánování automatických záloh a zotavení.", HubIcon.Clock, ComponentVersion.Of(typeof(Integration.SchedulePreferences))),
        new("Storage", "Bezpečné ukládání dokumentů modulů.", HubIcon.Storage, ComponentVersion.Of(typeof(Storage.DocumentFile))),
        new("Profiles", "Knihovny profilů modulů.", HubIcon.Cards, ComponentVersion.Of(typeof(Profiles.ProfileFamily<>))),
        new("FileNaming", "Pojmenování výstupních souborů.", HubIcon.Document, ComponentVersion.Of(typeof(FileNaming.FileNameVariable))),
        new("ImageProcessing", "Sdílené zpracování obrázků (Prism, Heritage, Synapse).", HubIcon.Image, ComponentVersion.Of(typeof(ImageProcessing.BatchOutputMode))),
        new("ArchiveProcessing", "Nativní ZIP/ZIP64 engine pro Singularity.", HubIcon.Archive, ComponentVersion.Of(typeof(ArchiveProcessing.ZipSession))),
        new("PdfProcessing", "Převod PDF na obrázky, skládání do PDF a vytažení obrázků pro Scribe.", HubIcon.Document, ComponentVersion.Of(typeof(PdfProcessing.PdfBatch))),
        new("Archivist.Data", "Datová, obrazová a mapová vrstva pro Heritage.", HubIcon.Storage, ComponentVersion.Of(typeof(Archivist.NativeCatalog))),
        new("XmlFeeds", "Načítání a náhled XML feedů.", HubIcon.Document, ComponentVersion.Of(typeof(XmlFeeds.AlternativeSourcePreview))),
        new("XmlProcessing", "Zpracování a porovnání XML pro Synapse.", HubIcon.Details, ComponentVersion.Of(typeof(XmlProcessing.CanonicalXmlPath))),
        new("XmlWorker", "Samostatný proces pro velké XML feedy.", HubIcon.Pulse, WorkerVersion()),
    ];

    /// <summary>The version of the bundled XmlWorker read from its file metadata; the EXE is never loaded.</summary>
    internal static string WorkerVersion()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe");
        try
        {
            if (!File.Exists(path)) return "není k dispozici";
            string? version = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion;
            return string.IsNullOrWhiteSpace(version) ? "není k dispozici" : version.Split('+')[0];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "není k dispozici"; }
    }

    /// <summary>The names of the components with a bundled change history.</summary>
    internal static IReadOnlyList<string> Available()
    {
        var assembly = typeof(ChangelogCatalog).Assembly;
        return assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .Select(n => n[ResourcePrefix.Length..]).Order(StringComparer.CurrentCulture).ToArray();
    }

    /// <summary>All released versions of all bundled components, newest first.</summary>
    internal static IReadOnlyList<ChangelogEntry> Load()
    {
        var assembly = typeof(ChangelogCatalog).Assembly;
        var entries = new List<ChangelogEntry>();
        foreach (string component in Available())
        {
            using Stream? stream = assembly.GetManifestResourceStream(ResourcePrefix + component);
            if (stream is null) continue;
            using var reader = new StreamReader(stream);
            entries.AddRange(Parse(component, reader.ReadToEnd()));
        }
        return Sort(entries);
    }

    /// <summary>Newest first: by date, entries without a date after the dated ones; then by version.</summary>
    internal static IReadOnlyList<ChangelogEntry> Sort(IEnumerable<ChangelogEntry> entries) =>
        entries.OrderByDescending(e => e.Date.HasValue).ThenByDescending(e => e.Date)
            .ThenByDescending(e => e.Number).ThenBy(e => e.Component, StringComparer.CurrentCulture).ToArray();

    [GeneratedRegex(@"^##\s+v?(\d+\.\d+\.\d+)(?![\w.-])(.*)$")]
    private static partial Regex Release();
    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}")]
    private static partial Regex IsoDate();
    [GeneratedRegex(@"unreleased|nevydan|nevydáno|připravuje|chystan|wip", RegexOptions.IgnoreCase)]
    private static partial Regex NotReleased();

    /// <summary>
    /// Simple parsing: every "## X.Y.Z …" heading starts a release; its date is the first ISO date in the heading, the rest
    /// is its title. "###" lines are categories. Headings without a version or marked as unreleased are skipped with their
    /// content, so an Unreleased section is never shown as a release.
    /// </summary>
    internal static IReadOnlyList<ChangelogEntry> Parse(string component, string text)
    {
        var entries = new List<ChangelogEntry>();
        string? version = null, title = "";
        DateOnly? date = null;
        var lines = new List<string>();
        void Flush()
        {
            if (version is not null) entries.Add(new(component, version, date, title, Trim(lines)));
            version = null;
            lines = [];
        }
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("## ", StringComparison.Ordinal) || line == "##")
            {
                Flush();
                var match = Release().Match(line);
                if (!match.Success || NotReleased().IsMatch(line)) continue;
                version = match.Groups[1].Value;
                string rest = match.Groups[2].Value;
                var iso = IsoDate().Match(rest);
                date = iso.Success && DateOnly.TryParseExact(iso.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? d : null;
                if (iso.Success) rest = rest.Remove(iso.Index, iso.Length);
                title = rest.Replace("()", "").Trim().Trim('–', '—', '-', ',', '(', ')', ' ').Trim();
                continue;
            }
            if (version is null) continue;
            if (line.StartsWith("### ", StringComparison.Ordinal)) { lines.Add("§" + line[4..].Trim()); continue; }
            if (line.StartsWith("# ", StringComparison.Ordinal)) continue;
            lines.Add(line.Replace("`", "").Replace("**", ""));
        }
        Flush();
        return entries;
    }

    /// <summary>Joins wrapped list items and drops blank lines; a category keeps its "§" marker.</summary>
    private static IReadOnlyList<string> Trim(List<string> lines)
    {
        var result = new List<string>();
        foreach (string line in lines)
        {
            if (line.Trim().Length == 0) continue;
            string text = line.Trim();
            bool item = text.StartsWith("- ", StringComparison.Ordinal) || text.StartsWith("* ", StringComparison.Ordinal);
            if (item) result.Add("•  " + text[2..].Trim());
            else if (text.StartsWith('§') || result.Count == 0 || result[^1].StartsWith('§')) result.Add(text);
            else result[^1] += " " + text;
        }
        return result;
    }

    /// <summary>
    /// SET-R10: a Markdown link reads as its name: „[Provozní postupy](../../docs/X.md)“ becomes „Provozní postupy“. The
    /// targets are documents of the repository that the application does not ship, so nothing is clickable.
    /// </summary>
    internal static string Readable(string line) => MarkdownLink().Replace(line, match => match.Groups[1].Value);

    [System.Text.RegularExpressions.GeneratedRegex(@"\[([^\]\r\n]+)\]\(([^()\s]+)\)")]
    private static partial System.Text.RegularExpressions.Regex MarkdownLink();

    internal static string FormatDate(DateOnly? date) =>
        date is { } d ? d.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ")) : "datum neuvedeno";
}
