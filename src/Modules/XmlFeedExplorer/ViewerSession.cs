using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class ViewerSection
{
    private delegate Task<ViewerDocument> OpenDocument(ViewerWorkspace viewer, Action<AcquisitionProgress> report,
        WorkerProgress progress, CancellationToken cancellation);
    private string _sourceName = "";
    private WorkingFeed? _workingFeed;

    internal void UseWorkingFeed(WorkingFeed? feed) => _workingFeed = feed;
    private SourceDraft? _registration;

    private void OpenFile(string file)
    {
        var archive = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".zip" => ArchiveKind.Zip, ".gz" or ".gzip" => ArchiveKind.Gzip, _ => ArchiveKind.None
        };
        OpenSource(new(Guid.NewGuid(), SourceKind.File, file, archive), null);
    }

    private void OpenSource(Source source, SourceSecret? secret)
    {
        bool approve;
        try { approve = ViewerWorkspace.NeedsApproval(source); }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException)
        {
            _status.Text = ViewerError(error);
            return;
        }
        if (approve && MessageBox.Show(this, "Povolit tento přístup jen pro otevření dokumentu?\n\n" +
            FeedText.Location(source) + $"\nPrivátní síť: {(source.TrustNetwork ? "povolena" : "podle zvolené cesty")}" +
            $"\nVeřejné HTTP: {(source.PublicHttp ? "povoleno" : "vypnuto")}" +
            $"\nPřesměrování: {string.Join(", ", source.RedirectOrigins ?? [])}" +
            $"\nIP adresy: {string.Join(", ", source.TrustedAddresses ?? [])}" +
            $"\nOvěřování: {source.Auth}",
            "Schválení zdroje", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
            return;
        string label = source.Kind == SourceKind.Http ? FeedText.Location(source) : Path.GetFileName(source.Location);
        StartOpen(label, (viewer, report, live, ct) => viewer.OpenSourceAsync(source, approve, secret, report, live, ct),
            registration: new(source, secret));
    }

    private async Task ChooseSnapshot()
    {
        if (_choosingSnapshot || _stopping) return;
        _choosingSnapshot = true;
        try
        {
            var feeds = await _operations.Read(catalog => catalog.ReadLibrary().Feeds
                .Where(feed => feed.Snapshot is not null).OrderBy(feed => feed.Name, StringComparer.CurrentCultureIgnoreCase).ToArray());
            if (_stopping || IsDisposed || !Visible) return;
            if (await PickSnapshot(feeds) is { } selected && !_stopping)
                StartOpen(selected.Label, (viewer, report, live, ct) => viewer.OpenSnapshotAsync(selected.Feed, selected.Hash, report, live, ct));
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException error) { if (!_stopping && !IsDisposed) _status.Text = error.Message; }
        finally { _choosingSnapshot = false; }
    }

    private sealed record SnapshotChoice(Guid Feed, string Hash, string Label)
    {
        public override string ToString() => Label;
    }

    private Task<SnapshotChoice?> PickSnapshot(LibraryFeed[] feeds)
    {
        if (feeds.Length == 0)
        {
            _status.Text = "V katalogu zatím není dostupný snapshot.";
            return Task.FromResult<SnapshotChoice?>(null);
        }
        using var dialog = ExplorerUi.Dialog(this, "Otevřít snapshot", new(620, 360));
        dialog.Name = "ViewerSnapshotPicker";
        var feed = ViewerChoice("ViewerSnapshotFeed", "Registrovaný feed");
        var history = ViewerChoice("ViewerSnapshotHistory", "Dostupný snapshot");
        var message = ExplorerUi.Label("");
        var open = ExplorerUi.Button("Otevřít snapshot", "ViewerUseSnapshot", 142, primary: true);
        var cancel = ExplorerUi.Button("Zavřít", "ViewerCloseSnapshots", 84);
        var previous = ExplorerUi.Button("Novější", "ViewerNewerSnapshots", 86);
        var next = ExplorerUi.Button("Starší", "ViewerOlderSnapshots", 78);
        open.DialogResult = DialogResult.OK;
        cancel.DialogResult = DialogResult.Cancel;
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Feed", feed);
        ExplorerUi.Field(fields, "Snapshot", history);
        var actions = ExplorerUi.Actions();
        actions.Controls.AddRange([open, previous, next, cancel]);
        dialog.Controls.Add(ExplorerUi.Rows((fields, false), (message, false), (actions, false)));
        dialog.AcceptButton = open;
        dialog.CancelButton = cancel;
        feed.DisplayMember = nameof(LibraryFeed.Name);
        feed.Items.AddRange(feeds);
        const int size = 50;
        int offset = 0;
        long revision = 0;
        feed.SelectedIndexChanged += async (_, _) => { offset = 0; await Load(); };
        previous.Click += async (_, _) => { offset -= size; await Load(); };
        next.Click += async (_, _) => { offset += size; await Load(); };
        history.SelectedIndexChanged += (_, _) => open.Enabled = history.SelectedItem is SnapshotChoice;
        // Výchozí je pracovní feed z Knihovny, jinak první feed se snapshotem.
        dialog.Shown += (_, _) => feed.SelectedIndex = Math.Max(0, Array.FindIndex(feeds, item => item.Id == _workingFeed?.Id));
        open.Enabled = previous.Enabled = next.Enabled = false;
        ExplorerUi.Theme(dialog, _dark);
        return Task.FromResult(dialog.ShowDialog(this) == DialogResult.OK ? history.SelectedItem as SnapshotChoice : null);

        async Task Load()
        {
            if (feed.SelectedItem is not LibraryFeed selected) return;
            int skip = offset;
            long version = ++revision;
            history.Items.Clear();
            open.Enabled = next.Enabled = previous.Enabled = false;
            message.Text = "Načítám dostupné snapshoty…";
            try
            {
                var page = await _operations.Read(catalog => catalog.ViewerSnapshots(selected.Id, skip, size + 1));
                if (!Current()) return;
                history.Items.AddRange(page.Take(size).Select(entry => new SnapshotChoice(selected.Id, entry.Hash,
                    $"{selected.Name} · {FeedText.Date(entry.Acquired)} · {FeedText.Bytes(entry.Bytes)}")).ToArray());
                if (history.Items.Count != 0) history.SelectedIndex = 0;
                message.Text = page.Count == 0 ? "Feed nemá v tomto rozsahu dostupný snapshot." : $"Dostupné snapshoty {skip + 1:N0}–{skip + history.Items.Count:N0}";
                previous.Enabled = skip > 0;
                next.Enabled = page.Count > size;
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException error) { if (Current()) message.Text = error.Message; }
            bool Current() => !dialog.IsDisposed && !_stopping && revision == version;
        }
    }

    internal void OpenSearchRecord(GenerationIdentity identity,string path,long occurrence)
    {
        StartOpen("Snapshot "+identity.Hash[..12],(viewer,report,live,token)=>
            viewer.OpenSnapshotAsync(identity.FeedId,identity.Hash,report,live,token),()=>
        {
            if(_stats.TryGetValue(path,out var stats) && occurrence<=stats.Occurrences)
            {
                SetRecord(stats);
                GoToRecord(occurrence);
            }
        });
    }

    private void StartOpen(string name, OpenDocument operation, Action? selectRecord = null, SourceDraft? registration = null)
    {
        if (_stopping || _lifetime.IsCancellationRequested) return;
        if (_operations.Scheduler is null) { _status.Text = "Modul se ještě inicializuje."; return; }
        Task previous = ReleaseDocument();
        long generation = _generation;
        _sourceName = name;
        ResetDocument();
        _document.Text = ViewerPresentation.Short(name, 160);
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _openCancel = cancellation;
        _workerProgress = new();
        _transferProgress = null;
        _status.Text = "Otevírám dokument…";
        EnableNavigation();
        _opening = OpenAfter(previous, generation, cancellation, _workerProgress, operation, selectRecord, registration);
    }

    private async Task OpenAfter(Task pending, long generation, CancellationTokenSource cancellation,
        WorkerProgress live, OpenDocument operation, Action? selectRecord, SourceDraft? registration)
    {
        bool Current() => !_stopping && !IsDisposed && _generation == generation;
        ViewerDocument? document = null;
        try
        {
            await pending;
            cancellation.Token.ThrowIfCancellationRequested();
            document = await _operations.Run("otevření a analýza XML", (scheduler, token) =>
                operation(scheduler.CreateViewer(), progress =>
                {
                    if (Volatile.Read(ref _generation) == generation) Volatile.Write(ref _transferProgress, progress);
                }, live, token), cancellation.Token, ViewerError);
            if (!Current() || cancellation.IsCancellationRequested) return;
            _current = document;
            _registration = registration;
            _register.Visible = registration != null;
            document = null;
            PresentDocument(_current);
            selectRecord?.Invoke();
            _status.Text = $"Analýza dokončena · {FeedText.Bytes(_current.Profile.Bytes)} · {_current.Duration.TotalSeconds:N1} s";
        }
        catch (OperationCanceledException) { if (Current()) _status.Text = "Otevírání dokumentu bylo zrušeno."; }
        catch (InvalidOperationException error) { if (Current()) _status.Text = error.Message; }
        catch (Exception error) { if (Current()) _status.Text = ViewerError(error); }
        finally
        {
            if (document is not null) await Task.Run(document.Dispose);
            if (ReferenceEquals(_openCancel, cancellation)) _openCancel = null;
            cancellation.Dispose();
            if (Current()) EnableNavigation();
        }
    }

    private async Task CloseDocument()
    {
        if (_stopping) return;
        var closing = ReleaseDocument();
        _opening = closing; // A new open also waits for this release.
        long generation = _generation;
        _sourceName = "";
        ResetDocument();
        _tabs.SelectedIndex = 0;
        _document.Text = "Otevřete soubor, zdroj nebo snapshot.";
        _status.Text = "Zavírám dokument…";
        EnableNavigation();
        try
        {
            await closing;
            if (Current()) _status.Text = "";
        }
        catch (Exception error) { if (Current()) _status.Text = ViewerError(error); }

        bool Current() => !_stopping && !IsDisposed && generation == _generation;
    }

    private Task ReleaseDocument()
    {
        _generation++;
        _registration = null;
        _register.Visible = false;
        _openCancel?.Cancel();
        _readCancel?.Cancel();
        _xmlCancel?.Cancel();
        _sampleCancel?.Cancel();
        _xmlTree.Cancel();
        _openCancel = _readCancel = null;
        _workerProgress = null;
        _transferProgress = null;
        var old = _current;
        _current = null;
        return ReleaseAfter(Task.WhenAll(_opening, _reading, _xmlReading, _sampleReading, _xmlTree.Pending), old);

        static async Task ReleaseAfter(Task pending, ViewerDocument? document)
        {
            try { await pending.ConfigureAwait(false); }
            finally { if (document is not null) await Task.Run(document.Dispose).ConfigureAwait(false); }
        }
    }

    private void ShowProgress()
    {
        var progress = Volatile.Read(ref _transferProgress);
        _status.Text = progress?.Stage switch
        {
            "Copying" or "Downloading" => $"Přenáším zdroj · {FeedText.Bytes(progress.Bytes)}",
            "Archive" => "Rozbaluji a ověřuji archiv…",
            "Snapshot" => "Ověřuji identitu snapshotu…",
            "Analyze" => $"Analyzuji strukturu · {FeedText.Bytes(_workerProgress?.ParsedBytes)} z {FeedText.Bytes(progress.Bytes)}",
            _ => "Otevírám dokument…"
        };
    }

    internal static string ViewerError(Exception error) => error.Message switch
    {
        "ViewerInvalidXml" or "WorkerRejected" => "XML je neplatné nebo má nepodporované kódování.",
        "ViewerLimit" or "XmlBytes" or "ByteLimit" => "Dokument překročil limit XML prohlížeče.",
        "OutputBudget" or "TransferDiskBudget" or "ViewerStorageBudget" => "Dočasná relace překročila diskový rozpočet. Zkontrolujte volné místo.",
        "WorkerMemory" => "Izolovaný XML worker překročil paměťový limit.",
        "ArchiveInvalid" or "ZipDirectory" => "Archiv je neplatný nebo neobsahuje jednoznačnou položku XML.",
        "ApprovalRequired" or "NetworkTrust" or "CannotPinNetworkShare" => "Přístup ke zdroji vyžaduje schválenou síťovou cestu.",
        "SecretRequired" => "Zdroj vyžaduje přihlašovací údaje.",
        "RedirectedPath" => "Cesta je přesměrovaná nebo soubor není dostupný místně.",
        "SourceChanged" or "SnapshotCorrupt" => "Obsah zdroje nebo snapshotu se změnil během ověřování.",
        "UnknownSnapshot" => "Snapshot už není dostupný.",
        "SourceMissing" => "Zdrojový soubor už není dostupný.",
        _ when error is FileNotFoundException or DirectoryNotFoundException => "Zdrojový soubor už není dostupný.",
        _ when error is TimeoutException => "Připojení nebo analýza překročily časový limit.",
        _ when error is HttpRequestException => "Ke zdroji URL se nepodařilo bezpečně připojit.",
        _ when error is UnauthorizedAccessException => "RadimNexus nemá přístup ke zdroji.",
        _ => "Dokument se nepodařilo otevřít nebo ověřit v izolovaném workeru."
    };

    public async Task StopAsync()
    {
        _stopping = true;
        _poll.Stop();
        await _exportWork;
        await ReleaseDocument();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _poll.Dispose();
        base.Dispose(disposing);
    }
}
