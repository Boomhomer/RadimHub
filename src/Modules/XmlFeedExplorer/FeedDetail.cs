using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record FeedDetails(FeedEditorData Editor, FeedUpdateStatus Status, IReadOnlyList<UpdateAttempt> Attempts,
    IReadOnlyList<GenerationStatus> Generations, IReadOnlyList<FeedAcquisitionEntry> Acquisitions, FeedStorage Storage,
    GenerationStatus? Active, IReadOnlyList<ValueOverflowDiagnostic> ActiveWarnings);

internal static class FeedDetail
{
    private const int HistoryLimit = 80;
    private const int HistoryPageSize = 25;

    public static FeedDetails Load(FeedCatalog catalog, Guid id)
    {
        var state = catalog.Load(id);
        var status = catalog.UpdateStatus(id);
        var history = catalog.GenerationHistory(id, limit: HistoryLimit);
        var active = status.ActiveGeneration is Guid generation ? catalog.ReadGeneration(id, generation) : null;
        return new(new(state, catalog.GetUpdatePolicy(id), catalog.LoadGroups(), catalog.Revisions(id)), status,
            catalog.UpdateHistory(id, HistoryLimit), history, catalog.AcquisitionHistory(id, HistoryLimit), catalog.ReadStorage(id), active,
            active is {HasWarnings:true}?catalog.ReadValueOverflow(active.Identity.GenerationId):[]);
    }

    public static void Show(Control owner, ExplorerOperations operations, FeedDetails initial, bool dark, string? initialTab = null)
    {
        var data = initial;
        FeedState State() => data.Editor.State!;
        Feed Feed() => State().Definition;
        using var dialog = ExplorerUi.Dialog(owner, "Detail XML feedu · " + Feed().Name, new(864, 595));
        dialog.Name = "FeedDetails";
        var tabs = new FluentTabControl { Dock = DockStyle.Fill, Name = "FeedDetailTabs", AccessibleName = "Detail feedu" };
        var status = ExplorerUi.Label("");
        var actions = ExplorerUi.Actions();
        var save = ExplorerUi.Button("Uložit změny", "SaveFeedChanges", 119, primary: true);
        var run = ExplorerUi.Button("Aktualizace…", "FeedDetailOperations", 119);
        using var menu=new ContextMenuStrip();
        var remove = ExplorerUi.Button("Odstranit registraci", "RemoveFeed", 155);
        var refresh = ExplorerUi.Button("Obnovit", "ReloadFeedDetail", 84);
        var close = ExplorerUi.Button("Zavřít", "CloseFeedDetail", 85);
        actions.Controls.AddRange([close, save, run, refresh, remove]);
        dialog.Controls.Add(ExplorerUi.Rows((tabs, true), (actions, false), (status, false)));
        dialog.CancelButton = close;
        close.DialogResult=DialogResult.None;
        close.Click+=(_,_)=>dialog.Close();
        bool busy = false;
        bool removed=false;
        FeedEditorView editor=null!;
        menu.Items.Add("Zkontrolovat zdroj",null,async (_,_)=>await Queue(UpdateOperation.Check));
        menu.Items.Add("Aktualizovat při změně",null,async (_,_)=>await Queue(UpdateOperation.IfChanged));
        run.ContextMenuStrip=menu;
        run.Click += (_,_)=>menu.Show(run,new Point(0,run.Height));
        save.Click += async (_, _) =>
        {
            if (!editor.Dirty()) { status.Text="Žádné změny k uložení."; return; }
            await Change(async () =>
            {
                var change=editor.Read(null);
                await operations.Change("uložení feedu",scheduler=>scheduler.Catalog.ConfigureFeed(
                    change.Feed,change.Policy,change.Revision,change.Secrets));
                return "Změny byly uloženy.";
            },discardEdits:false);
        };
        async Task Queue(UpdateOperation operation)
        {
            if (editor.Dirty()) { status.Text="Před aktualizací uložte změny konfigurace."; return; }
            if (!FeedText.HasUsableSource(Feed().Sources,Feed().Fallback))
            { status.Text="Před aktualizací zkontrolujte přístup a schválení zdroje."; return; }
            await Change(async ()=>await operations.Queue(new([Feed().Id]),operation)>0
                ?"Požadavek byl zařazen. Průběh najdete v Úlohách."
                :"Požadavek se nepodařilo zařadit.",reload:false);
        }
        refresh.Click += async (_, _) => await Change(() => Task.FromResult("Detail byl obnoven."));
        remove.Click += async (_, _) =>
        {
            var feed = Feed();
            long revision = State().Revision;
            if (!Confirm("Odstranit registraci", "Registrace, členství ve skupinách a historie feedu se odstraní. Zdrojové soubory zůstanou na místě. Nepoužívané snapshoty může později odebrat úklid.")) return;
            await Change(async () =>
            {
                await operations.Change("odstranění registrace", scheduler => scheduler.RemoveRegistration(feed.Id, revision));
                removed=true;
                return "Registrace byla odstraněna.";
            }, reload: false,discardEdits:false);
            if (removed) dialog.Close();
        };
        dialog.FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing || removed || operations.IsStopping) return;
            if (busy || (editor.Dirty() && !Confirm("Neuložené změny","Zavřít detail a zahodit neuložené změny?")))
                e.Cancel=true;
        };

        bool Confirm(string title, string message) => MessageBox.Show(dialog, message, title, MessageBoxButtons.OKCancel,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;

        async Task Change(Func<Task<string>> work, bool reload = true, bool discardEdits = true)
        {
            if (busy || !CanPresent()) return;
            if (discardEdits && editor.Dirty() && !Confirm("Neuložené změny","Pokračovat a zahodit neuložené změny konfigurace?"))
                return;
            int selected = Math.Max(0, tabs.SelectedIndex);
            busy = true;
            tabs.Enabled = save.Enabled = run.Enabled = remove.Enabled = refresh.Enabled = false;
            try
            {
                string message = await work();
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
            tabs.Enabled = save.Enabled = run.Enabled = refresh.Enabled = !busy;
            remove.Enabled = !busy && data.Storage.Generations == 0;
        }

        static TableLayoutPanel Fields(TabPage page)=>(TableLayoutPanel)page.Controls[0];

        static void AddValues(TableLayoutPanel fields, params (string Caption, string? Value)[] values)
        {
            foreach (var (caption, value) in values)
            {
                var label = ExplorerUi.Label(string.IsNullOrWhiteSpace(value) ? FeedText.Unknown : value);
                fields.SizeChanged += (_, _) => label.MaximumSize = new(Math.Max(80, fields.ClientSize.Width - 207), 0);
                ExplorerUi.Field(fields, caption, label);
            }
        }

        void Present()
        {
            Guid? selectedSource=editor?.SourceGrid.SelectedItems.FirstOrDefault()?.Source.Id;
            foreach (var page in tabs.TabPages.Cast<TabPage>().ToArray()) page.Dispose();
            editor=FeedEditor.Create(dialog,data.Editor,dark,operations,history:data.Attempts);
            if (selectedSource is Guid sourceId) editor.SourceGrid.SelectId(sourceId);
            var feed = Feed();
            var status = data.Status;
            var current = data.Active;
            string currentLabel = current is null ? "Bez aktivní generace" : current.Identity.GenerationId.ToString();
            if (current?.HasWarnings == true) currentLabel += " · s upozorněním";
            AddValues(Fields(editor.General), ("Identita feedu", feed.Id.ToString()),
                ("Stav", FeedText.State(status.LastAttempt is null && status.LastAcquisition is null ? null : status.State)),
                ("Aktivní generace", currentLabel),
                ("Dostupnost dat", current is null ? "K dispozici je konfigurace feedu."
                    : "Aktivní generace zůstává dostupná i při chybě nebo čekajícím review."),
                ("Poslední kontrola", FeedText.Date(status.LastChecked)), ("Poslední aktivace", FeedText.Date(status.LastActivated)));
            var activeRevision=data.Editor.Revisions.FirstOrDefault(r=>r.RevisionId==current?.Identity.RevisionId);
            AddValues(Fields(editor.Indexing), ("Aktivní generace", currentLabel), ("Režim generace", current is null ? null : FeedText.Index(current.Definition.Mode)),
                ("Revize generace",activeRevision==null?current?.Identity.RevisionId?.ToString():$"r{activeRevision.Number}"),
                ("Záznamů", current?.Records.ToString("N0") ?? FeedText.Unavailable),
                ("Cest", current?.Paths.ToString("N0") ?? FeedText.Unavailable), ("Hodnot", current?.Values.ToString("N0") ?? FeedText.Unavailable),
                ("Hash indexu", AuditDialog.Hash(current?.Identity.Hash)));
            AddValues(Fields(editor.Storage), ("Uchovávané generace", data.Storage.Generations.ToString("N0")),
                ("Dostupné snapshoty", data.Storage.Snapshots.ToString("N0")), ("Velikost dostupných XML", FeedText.Bytes(data.Storage.SnapshotBytes)),
                ("Snapshoty bez stavu", data.Storage.UnknownSnapshots.ToString("N0")), ("Připnuté generace", data.Storage.Pinned.ToString("N0")),
                ("Ochrana dat", "Aktivní a připnuté generace chrání katalog. Velikost XML může zahrnovat snapshoty sdílené s jinými feedy."));
            var cleanup = ExplorerUi.Button("Spustit retenční úklid", "RunMaintenance", 178);
            var fields = Fields(editor.Storage);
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
            AddSourceActions();
            AddUpdateStatus();
            tabs.TabPages.AddRange([editor.General, editor.Sources, editor.Updates, editor.Indexing, History(), editor.Storage]);
            dialog.Text="Detail XML feedu · "+feed.Name;
            ExplorerUi.Theme(dialog, dark);
            Enable();
        }

        void AddSourceActions()
        {
            var grid=editor.SourceGrid;
            var approve=ExplorerUi.Button("Schválit přístup","ApproveSource",144);
            var info=ExplorerUi.Button("Podrobnosti zdroje","SourceDetails",155);
            editor.SourceActions.Controls.AddRange([approve,info]);
            Source? SavedSource() => grid.SelectedItems.FirstOrDefault() is { } draft
                ? Feed().Sources.FirstOrDefault(source=>source.Id==draft.Source.Id) : null;
            void Selected()
            {
                var source=SavedSource();
                approve.Enabled=source?.ApprovalRequired==true;
                info.Enabled=source!=null;
            }
            grid.SelectionUpdated+=(_,_)=>Selected();
            Selected();
            static string YesNo(bool flag)=>flag?"Ano":"Ne";
            static string Addresses(string[]? items)=>items is {Length:>0}?string.Join(", ",items):"Žádné";
            info.Click+=(_,_)=>
            {
                if (SavedSource() is not { } source) return;
                var attempt=data.Attempts.FirstOrDefault(a=>a.Source==source.Id && a.Ended!=null);
                AuditDialog.Show(dialog,dark,"Přístup ke zdroji",new Dictionary<string,string?>
                {
                    ["Identifikátor zdroje"]=source.Id.ToString(),["Typ"]=FeedText.SourceType(source),
                    ["Čeká na schválení"]=YesNo(source.ApprovalRequired),["Ověřování"]=source.Auth.ToString(),
                    ["Soukromý dotaz"]=YesNo(source.PrivateQuery),["Povolená privátní síť"]=YesNo(source.TrustNetwork),
                    ["Povolený veřejný HTTP"]=YesNo(source.PublicHttp),
                    ["Počet cílů přesměrování"]=source.RedirectOrigins?.Length.ToString(),
                    ["Počet pevných IP adres"]=source.TrustedAddresses?.Length.ToString(),
                    ["Poslední výsledek"]=FeedText.Diagnostic(attempt?.Diagnostic)
                });
            };
            approve.Click+=async (_,_)=>
            {
                if (SavedSource() is not {ApprovalRequired:true} source) return;
                if (editor.Dirty()) { status.Text="Před schválením zdroje uložte změny konfigurace."; return; }
                Guid feed=Feed().Id;
                long revision=State().Revision;
                string intent=$"Schválit požadovanou konfiguraci pro {FeedText.Location(source)}?\n\n"+
                    $"Privátní síť: {YesNo(source.TrustNetwork)}\nVeřejný HTTP: {YesNo(source.PublicHttp)}\n"+
                    $"Přesměrování: {Addresses(source.RedirectOrigins)}\nPevné IP: {Addresses(source.TrustedAddresses)}\n"+
                    $"Ověřování: {source.Auth}, soukromý dotaz: {YesNo(source.PrivateQuery)}";
                if (!Confirm("Schválení zdroje",intent)) return;
                await Change(async ()=>
                {
                    await operations.Change("schválení zdroje",scheduler=>scheduler.Catalog.ApproveSource(feed,source.Id,revision));
                    return "Konfigurace zdroje byla schválena.";
                });
            };
        }

        void AddUpdateStatus()
        {
            var latest = data.Status.LastAttempt;
            // A later check can supersede the displayed status while its candidate is still current.
            var review = data.Attempts.FirstOrDefault(attempt => attempt.State == UpdateState.Review && attempt.Revision == State().Revision &&
                attempt.Acquisition == data.Status.LastAcquisition?.AcquisitionId && attempt.Previous == data.Status.ActiveGeneration);
            var fields=Fields(editor.Updates);
            int previousRows=fields.RowCount;
            AddValues(fields,("Poslední výsledek",latest is null?FeedText.Never:FeedText.AttemptState(latest)));
            if (latest?.Id != review?.Id && FeedText.Diagnostic(latest?.Diagnostic) is string diagnosis)
                ExplorerUi.Field(fields, "Diagnostika", ExplorerUi.Label(diagnosis));
            if (latest?.Overflow is {Length:>0} overflow)
                AddValues(fields,("Limity hodnot",string.Join(Environment.NewLine,overflow.Select(FeedText.Overflow))));
            else if (data.ActiveWarnings.Count>0)
                AddValues(fields,("Upozornění indexu",string.Join(Environment.NewLine,data.ActiveWarnings.Select(FeedText.Overflow))));
            if (latest?.Overflow is {Length:>0} || data.ActiveWarnings.Count>0)
            {
                // Keep the outcome visible when the work queue opens this tab above the automation settings.
                int statusRows=fields.RowCount-previousRows;
                fields.SuspendLayout();
                foreach (Control control in fields.Controls)
                {
                    int row=fields.GetRow(control);
                    fields.SetRow(control,row<previousRows?row+statusRows:row-previousRows);
                }
                fields.ResumeLayout();
            }
            if (review is null) return;
            var candidate = data.Generations.FirstOrDefault(generation => generation.Identity.GenerationId == review.Candidate);
            string GenerationInfo(GenerationStatus? generation) => generation is null ? FeedText.Unavailable
                : $"{generation.Identity.GenerationId} · {FeedText.GenerationState(generation)} · {generation.Records:N0} záznamů";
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
        }

        TabPage History()
        {
            var show = new FluentTabControl { Dock = DockStyle.Fill, Name = "FeedHistoryTabs", AccessibleName = "Druhy historie" };
            var attempts = new ExplorerGrid<UpdateAttempt>("AttemptHistory", "Pokusy o aktualizaci", attempt => attempt.Id,
            [
                new("Výsledek", 190, FeedText.AttemptState),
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
                new("Stav", 180, FeedText.GenerationState),
                new("Vytvořeno", 145, item => FeedText.Date(item.Created), item => item.Created),
                new("Režim", 90, item => FeedText.Index(item.Definition.Mode)),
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
                    attempt => AuditDialog.Attempt(dialog, dark, attempt)),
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
                    ["SHA-256"] = AuditDialog.Hash(item.Identity.Hash), ["Stav"] = FeedText.GenerationState(item), ["Záznamů"] = item.Records.ToString("N0"),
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
        dialog.ShowDialog(owner);
    }
}
