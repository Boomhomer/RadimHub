using System.Collections.Immutable;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-E5 (RH-070): images from web addresses. The download engine of RadimHub downloads them as tracked work into the managed
// store downloads\ of the Prism data folder; the downloaded originals are then imported as any other files. The list keeps
// for each downloaded source the shown form of its address (never the full address). Retention of the store follows the
// persistent list (IC-E6): a downloaded file stays as long as the saved list refers to it.
internal sealed partial class ConverterWorkspace
{
    private readonly ToolStripMenuItem _addUrls = MenuItem("AddFromUrls", "Stáhnout z adres URL…");
    private readonly Dictionary<string, string> _origins = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _dataDirectory = "";

    /// <summary>Test hook: the engine for the settings of Prism (a test transport instead of the network).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<ImageDownloadSettings, ImageDownloadEngine>? DownloadEngineForTest { get; set; }

    /// <summary>Test hook: called with the URL dialog when it is shown.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<PrismUrlDialog>? UrlDialogShownForTest { get; set; }

    /// <summary>The shown address a downloaded source came from, or null for an external file.</summary>
    internal string? Origin(string path) => _origins.GetValueOrDefault(path);

    /// <summary>The managed store of downloaded sources of this workspace.</summary>
    internal string DownloadStore => PrismUrlImport.Root(_dataDirectory);

    private void InitializeUrls()
    {
        _addUrls.ToolTipText = "Stáhne obrázky z přímých adres (https) do spravované složky Prismu a přidá je do seznamu.";
        _addUrls.Click += (_, _) => OpenUrls();
    }

    internal void OpenUrls()
    {
        if (!CanEdit) return;
        using var dialog = new PrismUrlDialog(StartDownload, AcceptDownload, DownloadStore, _dark, Font, BackColor);
        if (UrlDialogShownForTest is { } test) dialog.Shown += (_, _) => test(dialog);
        dialog.ShowDialog((Control?)FindForm() ?? this);
    }

    private (Task<UrlImportResult> Result, Action Cancel)? StartDownload(IReadOnlyList<string> urls, IProgress<UrlImportProgress> progress, out string? refusal)
    {
        refusal = null;
        if (!CanEdit) { refusal = "Prism právě provádí jinou práci; stahování nelze spustit."; return null; }
        var factory = DownloadEngineForTest ?? (settings => new ImageDownloadEngine(settings));
        string data = _dataDirectory;
        WorkspaceJobs.Job<UrlImportResult> job;
        try
        {
            job = _jobs.Start("Stažení obrázků z adres URL", (token, overall) => PrismUrlImport.DownloadAsync(data, urls, factory,
                new Both(progress, overall), token));
        }
        catch (InvalidOperationException error) { refusal = error.Message; return null; }
        SetStatus($"Stahuji obrázky z {urls.Count:N0} adres…");
        // IC-E6.1: no file of the managed store is removed while files arrive; the downloaded ones are recorded as Prism's own
        // and kept until the import that takes them into the list has finished.
        var hold = _worklist.Gate.Hold();
        async Task<UrlImportResult> Wait()
        {
            try
            {
                await job.Finished.ConfigureAwait(true);
                if (job.HasValue) { var result = job.Take(); AdoptDownload(result); return result; }
                if (job.Error is OperationCanceledException or null) throw new OperationCanceledException();
                throw job.Error;
            }
            finally { hold.Dispose(); _jobs.Release(job); }
        }
        return (Wait(), () => _jobs.Cancel(job));
    }

    /// <summary>The downloaded images go to the list as any other files; the result says what happened.</summary>
    private string AcceptDownload(UrlImportResult result)
    {
        var paths = result.Entries.Where(e => e.Outcome == UrlImportOutcome.Downloaded && e.Path is not null).ToList();
        foreach (var entry in paths) _origins[entry.Path!] = entry.DisplayUrl;
        int added = 0;
        if (paths.Count > 0)
        {
            if (!CanEdit)
            {
                SetStatus("Obrázky jsou stažené, ale seznam teď nelze měnit.");
                return PrismUrlDialog.Summary(result, 0) + " Seznam teď nelze měnit; stažené soubory zůstaly ve spravované složce.";
            }
            Import(paths.Select(e => new ImageBatchInput(e.Path!)));
            added = Importing ? paths.Count : 0;
        }
        else SetStatus("Z adres se nestáhl žádný nový obrázek.");
        return PrismUrlDialog.Summary(result, added);
    }

    /// <summary>
    /// Results never go into the managed store: it is not a place of the user and its content follows the list (IC-E6). A
    /// batch writing beside a downloaded source or into the store is refused.
    /// </summary>
    private string? ManagedOutput(ImageBatchSettings settings, ImmutableArray<ImageSourceItem> sources)
    {
        if (_dataDirectory.Length == 0) return null;
        if (settings.UsesOutputDirectory)
        {
            string output = Path.GetFullPath(settings.OutputDirectory!);
            return string.Equals(output.TrimEnd(Path.DirectorySeparatorChar), DownloadStore, StringComparison.OrdinalIgnoreCase) ||
                PrismUrlImport.IsManaged(_dataDirectory, output)
                ? "Výstupní složka leží ve spravované složce stažených obrázků Prismu. Zvolte jinou výstupní složku." : null;
        }
        return sources.Any(s => PrismUrlImport.IsManaged(_dataDirectory, s.Path))
            ? "Seznam obsahuje obrázky stažené z adres URL; výsledky se vedle nich neukládají. Zvolte výstupní složku." : null;
    }

    private sealed class Both(IProgress<UrlImportProgress> detail, IProgress<double> overall) : IProgress<UrlImportProgress>
    {
        public void Report(UrlImportProgress value)
        {
            detail.Report(value);
            overall.Report(value.Total == 0 ? 1 : (double)value.Finished / value.Total);
        }
    }
}
