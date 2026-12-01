using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record FeedDetails(FeedEditorData Editor, FeedUpdateStatus Status, IReadOnlyList<UpdateAttempt> Attempts,
    IReadOnlyList<GenerationStatus> Generations, IReadOnlyList<FeedAcquisitionEntry> Acquisitions, FeedStorage Storage,
    GenerationStatus? Active);

internal static class FeedDetail
{
    private const int HistoryLimit = 80;
    private const int HistoryPageSize = 25;
    private sealed record SourceRow(Source Source, int Priority, UpdateAttempt? Attempt);

    public static FeedDetails Load(FeedCatalog catalog, Guid id)
    {
        var state = catalog.Load(id);
        var status = catalog.UpdateStatus(id);
        var history = catalog.GenerationHistory(id, limit: HistoryLimit);
        var active = status.ActiveGeneration is Guid generation ? catalog.ReadGeneration(id, generation) : null;
        return new(new(state, catalog.GetUpdatePolicy(id), catalog.LoadGroups(), catalog.Revisions(id)), status,
            catalog.UpdateHistory(id, HistoryLimit), history, catalog.AcquisitionHistory(id, HistoryLimit), catalog.ReadStorage(id), active);
    }

    public static FeedEdit? Show(Control owner, ExplorerOperations operations, FeedDetails initial, bool dark, string? initialTab = null)
    {
        var data = initial;
        FeedState State() => data.Editor.State!;
        Feed Feed() => State().Definition;
        using var dialog = ExplorerUi.Dialog(owner, "Detail XML feedu · " + Feed().Name, new(864, 595));
        dialog.Name = "FeedDetails";
        var tabs = new FluentTabControl { Dock = DockStyle.Fill, Name = "FeedDetailTabs", AccessibleName = "Detail feedu" };
        var status = ExplorerUi.Label("");
        var actions = ExplorerUi.Actions();
        var edit = ExplorerUi.Button("Upravit feed", "EditFeed", 110, primary: true);
        var remove = ExplorerUi.Button("Odstranit registraci", "RemoveFeed", 155);
        var refresh = ExplorerUi.Button("Obnovit", "ReloadFeedDetail", 84);
        var close = ExplorerUi.Button("Zavřít", "CloseFeedDetail", 85);
        close.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([edit, remove, refresh, close]);
        dialog.Controls.Add(ExplorerUi.Rows((tabs, true), (actions, false), (status, false)));
        dialog.CancelButton = close;
        bool busy = false;
        Guid? selectedSource = null;
        FeedEdit? result = null;
        edit.Click += (_, _) =>
        {
            result = FeedEditor.Show(dialog, data.Editor, dark, operations);
            if (result is not null) dialog.DialogResult = DialogResult.OK;
        };
        refresh.Click += async (_, _) => await Change(() => Task.FromResult("Detail byl obnoven."));
        remove.Click += async (_, _) =>
        {
            var feed = Feed();
            long revision = State().Revision;
            if (!Confirm("Odstranit registraci", "Registrace, členství ve skupinách a historie feedu se odstraní. Zdrojové soubory zůstanou na místě. Nepoužívané snapshoty může později odebrat úklid.")) return;
            await Change(async () =>
            {
                await operations.Change("odstranění registrace", scheduler => scheduler.RemoveRegistration(feed.Id, revision));
                if (CanPresent()) dialog.DialogResult = DialogResult.Cancel;
                return "Registrace byla odstraněna.";
            }, reload: false);
        };
        dialog.FormClosing += (_, e) => { if (busy && e.CloseReason == CloseReason.UserClosing && dialog.DialogResult != DialogResult.Cancel) e.Cancel = true; };

        bool Confirm(string title, string message) => MessageBox.Show(dialog, message, title, MessageBoxButtons.OKCancel,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;

        async Task Change(Func<Task<string>> run, bool reload = true)
        {
            if (busy || !CanPresent()) return;
            int selected = Math.Max(0, tabs.SelectedIndex);
            busy = true;
            tabs.Enabled = edit.Enabled = remove.Enabled = refresh.Enabled = false;
            try
            {
                string message = await run();
                if (reload && CanPresent())
                {
                    Guid id = Feed().Id;
                    var next = await operations.Read(catalog => Load(catalog, id));
                    if (CanPresent()) { data = next; Present(); }
                }
                if (CanPresent()) status.Text = message;
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException error) { if (CanPresent()) status.Text = error.Message; }
            finally
            {
                busy = false;
                if (CanPresent())
                {
                    Enable();
                    if (selected < tabs.TabCount) tabs.SelectedIndex = selected;
                }
            }
        }

        bool CanPresent() => !dialog.IsDisposed && !operations.IsStopping;

        void Enable()
        {
            tabs.Enabled = edit.Enabled = refresh.Enabled = !busy;
            remove.Enabled = !busy && data.Storage.Generations == 0;
        }

        TabPage Values(string title, params (string Caption, string? Value)[] values)
        {
            var fields = ExplorerUi.FormFields();
            foreach (var (caption, value) in values)
            {
                var label = ExplorerUi.Label(string.IsNullOrWhiteSpace(value) ? FeedText.Unknown : value);
                fields.SizeChanged += (_, _) => label.MaximumSize = new(Math.Max(80, fields.ClientSize.Width - 207), 0);
                ExplorerUi.Field(fields, caption, label);
            }
            return ExplorerUi.Tab(title, fields, scroll: true);
        }

        void Present()
        {
            foreach (var page in tabs.TabPages.Cast<TabPage>().ToArray()) page.Dispose();
            var feed = Feed();
            var policy = data.Editor.Policy;
            var status = data.Status;
            var current = data.Active;
            var retention = policy.Retention ?? new();
            var definition = policy.Definition;
            string? membership = string.Join(", ", data.Editor.Groups.Where(group => feed.Groups.Contains(group.Id)).Select(group => group.Name));
            string currentLabel = current is null ? "Bez aktivní generace" : current.Identity.GenerationId.ToString();
            var general = Values("Obecné", ("Název", feed.Name), ("Popis", feed.Description),
                ("Identita feedu", feed.Id.ToString()), ("Skupiny", membership.Length == 0 ? "Bez skupiny" : membership),
                ("Stav", FeedText.State(status.LastAttempt is null && status.LastAcquisition is null ? null : status.State)),
                ("Aktivní generace", currentLabel),
                ("Dostupnost dat", current is null ? "K dispozici je konfigurace feedu."
                    : "Aktivní generace zůstává dostupná i při chybě nebo čekajícím review."),
                ("Poslední kontrola", FeedText.Date(status.LastChecked)), ("Poslední aktivace", FeedText.Date(status.LastActivated)));
            var indexing = Values("Indexace", ("Režim", definition.Mode.ToString()), ("Zpracování", FeedText.ModeHint(definition.Mode)),
                ("Revize mapování", definition.RevisionId?.ToString() ??
                    (definition.Mode == IndexMode.Semantic ? "Chybí potvrzené mapování." : "Mapování se nepoužívá.")),
                ("Vybrané cesty", definition.Paths?.Length.ToString("N0") ??
                    (definition.Mode == IndexMode.Selective ? "Chybí výběr kanonických cest." : "Výběr cest se nepoužívá.")),
                ("Aktivní generace", currentLabel), ("Záznamů", current?.Records.ToString("N0") ?? FeedText.Unavailable),
                ("Cest", current?.Paths.ToString("N0") ?? FeedText.Unavailable), ("Hodnot", current?.Values.ToString("N0") ?? FeedText.Unavailable),
                ("Hash indexu", AuditDialog.Hash(current?.Identity.Hash)));
            var storage = Values("Úložiště", ("Retence generací", retention.Generations.ToString("N0")), ("Retence ve dnech", retention.Days.ToString("N0")),
                ("Rozpočet mezipaměti", FeedText.Bytes(retention.CacheBytes)), ("Uchovávané generace", data.Storage.Generations.ToString("N0")),
                ("Dostupné snapshoty", data.Storage.Snapshots.ToString("N0")), ("Velikost dostupných XML", FeedText.Bytes(data.Storage.SnapshotBytes)),
                ("Snapshoty bez stavu", data.Storage.UnknownSnapshots.ToString("N0")), ("Připnuté generace", data.Storage.Pinned.ToString("N0")),
                ("Ochrana dat", "Aktivní a připnuté generace chrání katalog. Velikost XML může zahrnovat snapshoty sdílené s jinými feedy."));
            var cleanup = ExplorerUi.Button("Spustit retenční úklid", "RunMaintenance", 178);
            var fields = (TableLayoutPanel)storage.Controls[0];
            ExplorerUi.Field(fields, "Údržba", cleanup);
            cleanup.Click += async (_, _) =>
            {
                Guid id = Feed().Id;
                if (!Confirm("Retenční úklid", "Katalog může odebrat generace a snapshoty mimo retenční limit. Aktivní, chráněná a sdílená data ponechá podle pravidel jejich použití.")) return;
                await Change(async () =>
                {
                    var cleaned = await operations.Run("retenční úklid", (scheduler, token) => scheduler.MaintainFeedAsync(id, token));
                    return $"Úklid dokončen. Generací {cleaned.Generations:N0}, snapshotů {cleaned.Snapshots:N0}, uvolněno {FeedText.Bytes(cleaned.ReleasedCacheBytes)}.";
                });
            };
            tabs.TabPages.AddRange([general, Sources(), Updates(), indexing, History(), storage]);
            ExplorerUi.Theme(dialog, dark);
            Enable();
        }

        TabPage Sources()
        {
            var grid = new ExplorerGrid<SourceRow>("FeedDetailSources", "Zdroje feedu", row => row.Source.Id,
            [
                new("Priorita", 71, row => $"{row.Priority}"),
                new("Typ", 100, row => FeedText.SourceType(row.Source)),
                new("Zdroj", 160, row => FeedText.ShortLocation(row.Source)),
                new("Přístup", 146, row => row.Source.ApprovalRequired ? "Čeká na schválení" : row.Source.Auth == Authentication.None && !row.Source.PrivateQuery
                    ? "Připraven" : row.Source.SecretId is null ? "Chybí přístupové údaje" : "Uložené ověření"),
                new("Poslední výsledek", 139, row => row.Attempt is null ? FeedText.Never : FeedText.State(row.Attempt.State)),
                new("Čas", 145, row => FeedText.Date(row.Attempt?.Ended))
            ]) { MultiSelect = false };
            foreach (DataGridViewColumn column in grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.CellToolTipTextNeeded += (_, e) =>
            {
                if (e.ColumnIndex == 2 && grid.TryItemAt(e.RowIndex, out var item)) e.ToolTipText = FeedText.Location(item.Source);
            };
            grid.SetRows(Feed().Sources.Select((source, index) => new SourceRow(source, index + 1,
                data.Attempts.FirstOrDefault(attempt => attempt.Source == source.Id && attempt.Ended is not null))).ToArray());
            if (selectedSource is Guid selected) grid.SelectId(selected);
            var hint = ExplorerUi.Label("Zdroje jsou alternativní umístění stejných dat. " +
                (Feed().Fallback ? "Po selhání se zkoušejí podle priority." : "Náhradní zdroje jsou vypnuté."));
            var approve = ExplorerUi.Button("Schválit přístup", "ApproveSource", 144, primary: true);
            var info = ExplorerUi.Button("Podrobnosti zdroje", "SourceDetails", 155);
            var compare = ExplorerUi.Button("Porovnat s primárním…", "CompareSavedSource", 164);
            var up = ExplorerUi.Button("↑", "DetailSourceUp", 38);
            var down = ExplorerUi.Button("↓", "DetailSourceDown", 38);
            up.AccessibleName = "Zvýšit prioritu zdroje";
            down.AccessibleName = "Snížit prioritu zdroje";
            var rowActions = ExplorerUi.Actions();
            rowActions.Controls.AddRange([up, down, approve, info, compare]);
            compare.Click += (_, _) =>
            {
                if (grid.SelectedItems.FirstOrDefault() is { Priority: > 1 } row)
                    SourceComparisonDialog.Show(dialog, operations, Feed().Id, State().Revision, new(Feed().Sources[0]), new(row.Source), dark);
            };
            void Selected()
            {
                var row = grid.SelectedItems.FirstOrDefault();
                approve.Enabled = row?.Source.ApprovalRequired == true;
                info.Enabled = row is not null;
                up.Enabled = row is { Priority: > 1 };
                down.Enabled = row != null && row.Priority < Feed().Sources.Length;
                compare.Enabled = row is { Priority: > 1 };
            }
            Selected();
            grid.SelectionUpdated += (_, _) => Selected();
            up.Click += async (_, _) => await MoveSource(-1);
            down.Click += async (_, _) => await MoveSource(1);
            async Task MoveSource(int delta)
            {
                if (grid.SelectedItems.FirstOrDefault() is not {} row) return;
                var sources = Feed().Sources.ToArray();
                int index = row.Priority - 1, target = index + delta;
                if (target < 0 || target >= sources.Length) return;
                (sources[index], sources[target]) = (sources[target], sources[index]);
                selectedSource = row.Source.Id;
                var feed = Feed() with { Sources = sources };
                var revision = State().Revision;
                var policy = data.Editor.Policy;
                await Change(async () =>
                {
                    await operations.Change("změna priority zdrojů", scheduler => scheduler.Catalog.ConfigureFeed(feed, policy, revision));
                    return "Pořadí zdrojů bylo uloženo.";
                });
            }
            static string YesNo(bool flag) => flag ? "Ano" : "Ne";
            static string Addresses(string[]? items) => items is { Length: > 0 } ? string.Join(", ", items) : "Žádné";
            info.Click += (_, _) =>
            {
                if (grid.SelectedItems.FirstOrDefault() is not { } row) return;
                var source = row.Source;
                AuditDialog.Show(dialog, dark, "Přístup ke zdroji", new Dictionary<string, string?>
                {
                    ["Zdroj"] = FeedText.Location(source), ["Typ"] = FeedText.SourceType(source), ["Priorita"] = row.Priority.ToString(),
                    ["Čeká na schválení"] = YesNo(source.ApprovalRequired), ["Ověřování"] = source.Auth.ToString(),
                    ["Soukromý dotaz"] = YesNo(source.PrivateQuery), ["Povolená privátní síť"] = YesNo(source.TrustNetwork),
                    ["Povolený veřejný HTTP"] = YesNo(source.PublicHttp), ["Povolené cíle přesměrování"] = Addresses(source.RedirectOrigins),
                    ["Schválené IP adresy"] = Addresses(source.TrustedAddresses), ["Poslední výsledek"] = FeedText.Diagnostic(row.Attempt?.Diagnostic)
                });
            };
            approve.Click += async (_, _) =>
            {
                if (grid.SelectedItems.FirstOrDefault()?.Source is not { ApprovalRequired: true } source) return;
                Guid feed = Feed().Id;
                long revision = State().Revision;
                string intent = $"Schválit požadovanou konfiguraci pro {FeedText.Location(source)}?\n\n" +
                    $"Privátní síť: {YesNo(source.TrustNetwork)}\nVeřejný HTTP: {YesNo(source.PublicHttp)}\n" +
                    $"Přesměrování: {Addresses(source.RedirectOrigins)}\nPevné IP: {Addresses(source.TrustedAddresses)}\n" +
                    $"Ověřování: {source.Auth}, soukromý dotaz: {YesNo(source.PrivateQuery)}";
                if (!Confirm("Schválení zdroje", intent)) return;
                await Change(async () =>
                {
                    await operations.Change("schválení zdroje", scheduler => scheduler.Catalog.ApproveSource(feed, source.Id, revision));
                    return "Konfigurace zdroje byla schválena.";
                });
            };
            return ExplorerUi.Tab("Zdroje", ExplorerUi.Rows((hint, false), (grid, true), (rowActions, false)));
        }

        TabPage Updates()
        {
            var policy = data.Editor.Policy;
            var latest = data.Status.LastAttempt;
            // A later check can supersede the displayed status while its candidate is still current.
            var review = data.Attempts.FirstOrDefault(attempt => attempt.State == UpdateState.Review && attempt.Revision == State().Revision &&
                attempt.Acquisition == data.Status.LastAcquisition?.AcquisitionId && attempt.Previous == data.Status.ActiveGeneration);
            var page = Values("Aktualizace", ("Automatické aktualizace", policy.Automatic && Feed().Enabled ? "Zapnuté" : "Vypnuté"),
                ("Plánovač", "Běží při spuštěném RadimHubu po inicializaci XML Feed Exploreru."),
                ("Spouštěče", FeedText.Triggers(policy.Triggers)), ("Interval", $"{policy.IntervalMinutes:N0} min"),
                ("Minimální prodleva", $"{policy.MinimumSeconds:N0} s"), ("Opakování při selhání", policy.Retries.ToString("N0")),
                ("Poslední výsledek", latest is null ? FeedText.Never : FeedText.State(latest.State)));
            var fields = (TableLayoutPanel)page.Controls[0];
            if (latest?.Id != review?.Id && FeedText.Diagnostic(latest?.Diagnostic) is string diagnosis)
                ExplorerUi.Field(fields, "Diagnostika", ExplorerUi.Label(diagnosis));
            if (review is null) return page;
            var candidate = data.Generations.FirstOrDefault(generation => generation.Identity.GenerationId == review.Candidate);
            string GenerationInfo(GenerationStatus? generation) => generation is null ? FeedText.Unavailable
                : $"{generation.Identity.GenerationId} · {FeedText.Generation(generation.State)} · {generation.Records:N0} záznamů";
            ExplorerUi.Field(fields, "Review", ExplorerUi.Label(FeedText.Diagnostic(review.Diagnostic) ?? "Kandidát vyžaduje rozhodnutí."));
            ExplorerUi.Field(fields, "Platná generace", ExplorerUi.Label(GenerationInfo(data.Active)));
            ExplorerUi.Field(fields, "Kandidátní generace", ExplorerUi.Label(GenerationInfo(candidate)));
            var buttons = ExplorerUi.Actions();
            var accept = ExplorerUi.Button("Schválit kandidáta", "AcceptReview", 145, primary: true);
            var reject = ExplorerUi.Button("Odmítnout kandidáta", "RejectReview", 155);
            accept.Enabled = candidate?.State == "Ready" && review.Difference == Severity.Review && review.Compatible != false;
            accept.Click += async (_, _) =>
            {
                if (!Confirm("Schválit kandidáta", "Backend ověří kandidátní generaci, snapshot i platnou konfiguraci před aktivací.")) return;
                await Change(async () =>
                {
                    await operations.Run("schválení kandidáta", (scheduler, token) => scheduler.AcceptReviewAsync(review.Id, token));
                    return "Kandidát byl schválen a aktivován.";
                });
            };
            reject.Click += async (_, _) =>
            {
                if (!Confirm("Odmítnout kandidáta", "Kandidát zůstane v historii k retenčnímu úklidu. Dosavadní platná generace zůstane aktivní.")) return;
                await Change(async () =>
                {
                    await operations.Change("odmítnutí kandidáta", scheduler => scheduler.Catalog.RejectReview(review.Id));
                    return "Kandidát byl odmítnut.";
                });
            };
            buttons.Controls.AddRange([accept, reject]);
            ExplorerUi.Field(fields, "Rozhodnutí", buttons);
            return page;
        }

        TabPage History()
        {
            var show = new FluentTabControl { Dock = DockStyle.Fill, Name = "FeedHistoryTabs", AccessibleName = "Druhy historie" };
            var attempts = new ExplorerGrid<UpdateAttempt>("AttemptHistory", "Pokusy o aktualizaci", attempt => attempt.Id,
            [
                new("Výsledek", 126, attempt => FeedText.State(attempt.State)),
                new("Operace", 185, attempt => FeedText.Operation(attempt.Operation)),
                new("Zahájení", 145, attempt => FeedText.Date(attempt.Started), attempt => attempt.Started),
                new("Dokončení", 145, attempt => FeedText.Date(attempt.Ended), attempt => attempt.Ended),
                new("Velikost", 102, attempt => attempt.Hash is null ? FeedText.Unknown : FeedText.Bytes(attempt.Bytes), attempt => attempt.Bytes)
            ], (attempt, dark) => FeedText.StateInk(attempt.State, dark)) { MultiSelect = false };
            attempts.UseTheme(dark);
            var acquisitions = new ExplorerGrid<FeedAcquisitionEntry>("AcquisitionHistory", "Akvizice a snapshoty", entry => entry.Id,
            [
                new("Získáno", 146, entry => FeedText.Date(entry.Acquired), entry => entry.Acquired),
                new("Dostupnost", 106, entry => FeedText.Snapshot(entry.Availability)),
                new("Velikost", 108, entry => FeedText.Bytes(entry.Bytes), entry => entry.Bytes),
                new("SHA-256", 484, entry => AuditDialog.Hash(entry.Hash) ?? FeedText.Unknown)
            ]) { MultiSelect = false };
            var generations = new ExplorerGrid<GenerationStatus>("GenerationHistory", "Generace indexu", item => item.Identity.GenerationId,
            [
                new("Stav", 113, item => FeedText.Generation(item.State)),
                new("Vytvořeno", 145, item => FeedText.Date(item.Created), item => item.Created),
                new("Režim", 90, item => item.Definition.Mode.ToString()),
                new("Záznamů", 92, item => item.Records.ToString("N0"), item => item.Records),
                new("Generace", 281, item => item.Identity.GenerationId.ToString())
            ]) { MultiSelect = false };
            var removeGeneration = ExplorerUi.Button("Odstranit historickou generaci", "DeleteGeneration", 222);
            removeGeneration.Enabled = false;
            generations.SelectionUpdated += (_, _) => removeGeneration.Enabled =
                generations.SelectedItems.FirstOrDefault()?.State is "Retired" or "Failed" or "Canceled";
            removeGeneration.Click += async (_, _) =>
            {
                if (generations.SelectedItems.FirstOrDefault() is not { } item ||
                    !Confirm("Odstranit historickou generaci", "Záznamy této generace se odeberou. Katalog znovu ověří, že generace není aktivní, používaná nebo chráněná.")) return;
                await Change(async () =>
                {
                    await operations.Change("odstranění generace", scheduler => scheduler.Catalog.DeleteGeneration(item.Identity.GenerationId));
                    return "Historická generace byla odstraněna.";
                });
            };
            show.TabPages.AddRange([
                Table("Aktualizace", attempts, data.Attempts, attempt => (attempt.Started, attempt.Id),
                    (catalog, cursor) => cursor is { } key ? catalog.UpdateHistory(Feed().Id, key.Started, key.Id, HistoryPageSize+1) :
                        catalog.UpdateHistory(Feed().Id, HistoryPageSize+1),
                    attempt => AuditDialog.Attempt(dialog, dark, Feed().Name, attempt, Feed().Sources)),
                Table("Akvizice a snapshoty", acquisitions, data.Acquisitions, entry => entry.Sequence,
                    (catalog, cursor) => catalog.AcquisitionHistory(Feed().Id, cursor ?? long.MaxValue, HistoryPageSize+1),
                    entry => AuditDialog.Show(dialog, dark, "Akvizice XML", new Dictionary<string, string?>
                {
                    ["Akvizice"] = entry.Id.ToString(), ["SHA-256"] = AuditDialog.Hash(entry.Hash), ["Získáno"] = FeedText.Date(entry.Acquired),
                    ["Velikost"] = FeedText.Bytes(entry.Bytes), ["Dostupnost"] = FeedText.Snapshot(entry.Availability)
                })),
                Table("Generace indexu", generations, data.Generations, entry => entry.Sequence,
                    (catalog, cursor) => catalog.GenerationHistory(Feed().Id, cursor ?? long.MaxValue, HistoryPageSize+1),
                    item => AuditDialog.Show(dialog, dark, "Generace indexu", new Dictionary<string, string?>
                {
                    ["Generace"] = item.Identity.GenerationId.ToString(), ["Akvizice"] = item.Identity.AcquisitionId?.ToString(),
                    ["Vytvořeno"] = FeedText.Date(item.Created), ["Aktivováno"] = FeedText.Date(item.Activated), ["Dokončeno"] = FeedText.Date(item.Completed),
                    ["SHA-256"] = AuditDialog.Hash(item.Identity.Hash), ["Stav"] = FeedText.Generation(item.State), ["Záznamů"] = item.Records.ToString("N0"),
                    ["Cest"] = item.Paths.ToString("N0"), ["Hodnot"] = item.Values.ToString("N0"), ["Diagnostika"] = FeedText.Diagnostic(item.Diagnostic)
                }), removeGeneration)
            ]);
            return ExplorerUi.Tab("Historie", show);
        }

        TabPage Table<T, TCursor>(string name, ExplorerGrid<T> grid, IReadOnlyList<T> initial,
            Func<T, TCursor> key, Func<FeedCatalog, TCursor?, IReadOnlyList<T>> load, Action<T> open, Control? extra = null)
            where T : class where TCursor : struct
        {
            var actions = ExplorerUi.Actions();
            var detail = ExplorerUi.Button("Podrobnosti", "OpenHistoryEntry", 112);
            var previous = ExplorerUi.Button("‹ Novější", grid.Name+"Previous", 92);
            var next = ExplorerUi.Button("Starší ›", grid.Name+"Next", 87);
            var pageText = ExplorerUi.Label("");
            pageText.Name = grid.Name+"Page";
            var cursors = new List<TCursor?> { null };
            int page = 0;
            bool reading = false;
            IReadOnlyList<T> current = initial;
            detail.Enabled = false;
            actions.Controls.AddRange([previous, next, detail]);
            if (extra is not null) actions.Controls.Add(extra);
            actions.Controls.Add(pageText);
            grid.SelectionUpdated += (_, _) => detail.Enabled = !reading && grid.SelectedRows.Count == 1;
            void Open() { if (grid.SelectedItems.FirstOrDefault() is { } item) open(item); }
            detail.Click += (_, _) => Open();
            grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Open(); };
            previous.Click += async (_, _) => await Read(page - 1);
            next.Click += async (_, _) => await Read(page + 1);
            PresentPage();
            return ExplorerUi.Tab(name, ExplorerUi.Rows((grid, true), (actions, false)));

            async Task Read(int target)
            {
                if (reading || busy || !CanPresent() || target < 0 || target > page && current.Count <= HistoryPageSize) return;
                if (target == cursors.Count) cursors.Add(key(current[HistoryPageSize-1]));
                TCursor? cursor = cursors[target];
                reading = true;
                previous.Enabled = next.Enabled = detail.Enabled = false;
                pageText.Text = "Načítám historii…";
                try
                {
                    var read = await operations.Read(catalog => load(catalog, cursor));
                    if (grid.IsDisposed || !CanPresent()) return;
                    current = read;
                    page = target;
                    if (cursors.Count > page+1) cursors.RemoveRange(page+1, cursors.Count-page-1);
                }
                catch (OperationCanceledException) { }
                catch (InvalidOperationException error) { if (CanPresent()) status.Text = error.Message; }
                finally
                {
                    reading = false;
                    if (!grid.IsDisposed && CanPresent()) PresentPage();
                }
            }

            void PresentPage()
            {
                grid.SetRows(current.Take(HistoryPageSize).ToArray());
                previous.Enabled = page > 0;
                next.Enabled = current.Count > HistoryPageSize;
                detail.Enabled = grid.SelectedRows.Count == 1;
                pageText.Text = current.Count == 0 ? $"Strana {page+1} · Bez záznamů" :
                    $"Strana {page+1} · Zobrazeno {Math.Min(current.Count,HistoryPageSize)}";
            }
        }

        Present();
        if(initialTab!=null && tabs.TabPages.Cast<TabPage>().FirstOrDefault(tab=>tab.Text==initialTab) is { } start)
            tabs.SelectedTab=start;
        return dialog.ShowDialog(owner) == DialogResult.OK ? result : null;
    }
}
