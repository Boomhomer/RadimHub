using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record MappingMonitorContext(StructureEvent Event,Guid? Field,bool UseCurrent);

internal sealed partial class MappingEditor : Form
{
    private readonly ExplorerOperations _operations;
    private readonly CancellationToken _lifetime;
    private readonly MappingFeedSummary _feed;
    private readonly MappingRevision? _baseline;
    private readonly bool _readOnly, _dark;
    private readonly MappingMonitorContext? _monitor;
    private readonly Label _monitorHint=ExplorerUi.Label("");
    private SemanticSchema _schema;
    private MappingRevision? _revision;
    private readonly Dictionary<Guid, MappingField> _bindings = [];
    private readonly Dictionary<string, string> _namespaces = new(StringComparer.Ordinal);
    private Guid[] _keys;
    private string _recordPath;
    private readonly Label _status = ExplorerUi.Label("");
    private readonly Label _validation = ExplorerUi.Label("");
    private readonly Label _recordInfo = ExplorerUi.Label("");
    private readonly FluentComboBox _snapshots = ExplorerUi.Choice("MappingSnapshot", "Snapshot XML");
    private readonly FluentComboBox _recordOptions = ExplorerUi.Choice("MappingRecordCandidates", "Návrhy záznamové cesty");
    private readonly FluentComboBox _targetGroup = ExplorerUi.Choice("MappingTargetGroup", "Skupina cílových polí");
    // Analýza běží po výběru snapshotu sama; tlačítko se ukáže, jen když ji uživatel zrušil nebo selhala.
    private readonly FluentButton _analyze = MappingButton("Analyzovat znovu", "MappingAnalyze", 128);
    private readonly FluentButton _save = MappingButton("Uložit koncept", "MappingSaveDraft", 110);
    private readonly FluentButton _confirm = MappingButton("Ověřit mapování", "MappingConfirm", 135, primary: true);
    private readonly FluentButton _cancel = MappingButton("Zrušit práci", "MappingCancel", 97);
    private readonly FluentButton _close = MappingButton("Zavřít", "MappingCloseEditor", 75);
    private readonly ExplorerGrid<Target> _targets;
    private readonly FluentTabControl _results = MappingTabs("MappingResults", "Náhled a strukturální historie");
    private readonly Panel _workspace = new() { Dock = DockStyle.Fill, AutoScroll = true, Name = "MappingWorkspace" };
    private readonly ExplorerSplit _resultSplit = new(ExplorerWorkLayout.MappingResultsSplit, Orientation.Horizontal, 390, 240,
        ExplorerWorkLayout.MappingWorkAreaPercent);
    private StructureSnapshot? _structure;
    /// <summary>Naměřené délky hodnot vybraného snapshotu, nebo null, pokud ještě nebyly změřeny.</summary>
    private IReadOnlyDictionary<string, PathValueLength>? _lengths;
    private readonly Dictionary<string, PathStatistics> _paths = new(StringComparer.Ordinal);
    private readonly HashSet<Guid> _rejected = [];
    private Task _pending = Task.CompletedTask;
    private Task? _closingWork;
    private CancellationTokenSource? _work;
    private bool _allowClose, _stopping, _mutation, _fillingSnapshot, _dirty, _verified;
    private MappingPreviewProof? _previewProof;
    private const int SnapshotPage = 40;

    private sealed record Target(Guid Id, string Group, string Name, SemanticField? Field, MappingField? Binding, string Status);

    public MappingEditor(Control parent, ExplorerOperations operations, CancellationToken lifetime, MappingFeedSummary feed,
        SemanticSchema schema, MappingRevision? revision, Guid[] keys, bool readOnly, MappingRevision? baseline,
        MappingConfiguration? starting, bool dark,MappingMonitorContext? monitor=null)
    {
        _operations = operations;
        _lifetime = lifetime;
        _feed = feed;
        _schema = schema;
        _revision = revision;
        _readOnly = readOnly;
        _baseline = baseline;
        _dark = dark;
        _monitor=monitor;
        _keys = starting?.Keys ?? keys;
        _dirty = starting != null;
        var plan = starting?.Plan ?? revision?.Plan;
        _recordPath = plan?.RecordPath ?? "";
        foreach (var (key, uri) in plan?.Namespaces ?? []) _namespaces.Add(key, uri);
        foreach (var binding in plan?.Fields ?? []) _bindings.Add(binding.FieldId, binding);

        Name = "MappingEditor";
        Text = "Mapování · " + feed.Name;
        AccessibleName = "Vizuální mapovací editor";
        Font = parent.Font;
        ClientSize = new(1340, 835);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Padding = new(10);
        ExplorerUi.FitDialog(this, parent, new Size(790, 630));
        void FitStatus()
        {
            var limit = new Size(Math.Max(275, ClientSize.Width - Padding.Horizontal - 8), 0);
            _status.MaximumSize = _monitorHint.MaximumSize = limit;
            _recordInfo.MaximumSize = new(limit.Width * 40 / 100, 0);
            _validation.MaximumSize = new(limit.Width * 60 / 100, 0);
        }
        ClientSizeChanged += (_, _) => FitStatus();
        FitStatus();

        _targets = new("MappingTargets", "Cílová pole a mapovací vazby", t => t.Id,
        [
            new("Stav", 138, t => t.Status), new("Pole", 184, t => t.Name),
            new("Skupina", 164, t => t.Group), new("Selektor", 255, t => t.Binding?.Parameters is { } p ?
                $"Kolekce · {p.Length} parametrů" : t.Binding?.Selector ?? "—"),
            new("Typ / hodnoty", 143, t => t.Field is { } f ? Type(f.Type) + (f.Multiple ? " · více" : " · jedna") : Type(t.Binding!.Type))
        ], (t, theme) =>
        {
            var colors = ControlTokens.For(theme);
            return t.Status is "Neplatný selektor" or MissingRequiredPath or "Povinné · chybí" or "Nesoulad definice" or "Konflikt počtu" ? colors.Error :
                t.Status == "Kontrola typu" ? RadimHub.VisualIdentity.ModuleIdentity.For(XmlFeedExplorerModule.Id).AccentFor(theme) : null;
        });
        _targets.MultiSelect = false;
        ExplorerUi.ColumnKeys(_targets,"state","field","group","selector","type");
        _targets.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && _targets.TryItemAt(e.RowIndex, out var target))
                e.ToolTipText = e.ColumnIndex == 3 ? target.Binding?.Selector ?? "" :
                    $"{target.Name} · {target.Status}" + (StatusHint(target.Status) is { } hint ? "\n" + hint : "");
        };
        _targets.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _xmlTree = new("Mapping", "MappingSourceTree", ViewerPresentation.ExpandedName,
            p => CanonicalDisplay(p.Canonical,namespaced:true), ExplorerUi.TextBox("MappingSelectedPath"), null, lifetime,
            mapping: true, tools: [_assignNode]);
        _search.Name = "MappingSourceSearch";
        _xmlTree.BusyChanged += (_, _) => UpdateCancel();
        var split = new ExplorerSplit("MappingEditorSources", Orientation.Vertical, 245, 330, 50);
        var source = new Panel { Dock = DockStyle.Fill };
        source.Controls.Add(SourceView());
        split.Panel1.Controls.Add(source);
        var targetViewport = new Panel { Dock = DockStyle.Fill, Margin = _targets.Margin };
        targetViewport.Controls.Add(_targets);
        split.Panel2.Controls.Add(TargetView(targetViewport));
        AlignMappingAreas(_xmlTree.Viewport, targetViewport);
        _resultSplit.Panel1.Controls.Add(split);
        var previewPage = ExplorerUi.Tab("Náhled hodnot", PreviewView());
        var historyPage = ExplorerUi.Tab("Strukturální změny", HistoryView());
        previewPage.Padding = historyPage.Padding = new(8, 4, 8, 4);
        _results.TabPages.AddRange([previewPage, historyPage]);
        var results = new Panel { Dock = DockStyle.Fill };
        results.Controls.Add(_results);
        _resultSplit.Panel2.Controls.Add(results);

        var snapshots = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        snapshots.ColumnStyles.Add(new(SizeType.Absolute, 88));
        snapshots.ColumnStyles.Add(new(SizeType.Percent, 100));
        snapshots.ColumnStyles.Add(new(SizeType.AutoSize));
        snapshots.Controls.Add(ExplorerUi.Label("Snapshot"), 0, 0);
        snapshots.Controls.Add(_snapshots, 1, 0);
        snapshots.Controls.Add(_analyze, 2, 0);
        var actions = ExplorerUi.Actions();
        actions.Controls.AddRange([_close, _save, _saveOnly, _confirm, _cancel]);
        var updateSourceToggle = PaneToggle(split, 1, source, split.Panel2, "Zdroj", "MappingToggleSource");
        var updatePreviewToggle = PaneToggle(_resultSplit, 2, results, _resultSplit.Panel1, "Náhled", "MappingTogglePreview");
        _monitorHint.Name="MappingMonitorHint";
        _monitorHint.Visible=monitor!=null;
        if(monitor!=null)
            _monitorHint.Text=$"Strukturální změna · {StructurePresentation.Kind(monitor.Event.Kind)} · {StructurePresentation.Path(monitor.Event)}"+
                (monitor.UseCurrent?" · Historický snapshot chybí, otevřen aktuální dostupný kontext.":"");
        // Počet záznamů ukazuje přímo výběr záznamové cesty; vlevo zůstává jen upozornění na neplatnou cestu.
        var summary = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = Padding.Empty };
        _recordInfo.Margin = new(0, 4, 18, 5);
        summary.Controls.AddRange([_recordInfo, _validation]);
        var header=ExplorerUi.Rows((_monitorHint,false), (snapshots,false), (RecordView(),false), (summary,false));
        header.AutoSize=true;
        var work=ExplorerUi.Rows((header,false), (_resultSplit,false));
        work.Dock=DockStyle.Top;
        work.AutoSize=true;
        work.AutoSizeMode=AutoSizeMode.GrowAndShrink;
        work.RowStyles[1].SizeType=SizeType.Absolute;
        _workspace.Controls.Add(work);
        Controls.Add(ExplorerUi.Rows((_workspace,true), (_status,false), (IndexView(),false), (actions,false)));
        void FitWork()
        {
            int minimum=LogicalToDeviceUnits(_resultSplit.Panel2Collapsed?420:701);
            int height=Math.Max(minimum,_workspace.ClientSize.Height-header.Height);
            if(work.RowStyles[1].Height!=height) work.RowStyles[1].Height=height;
        }
        _workspace.ClientSizeChanged += (_, _) => FitWork();
        header.SizeChanged += (_, _) => FitWork();
        _resultSplit.PreferenceChanged += (_, _) => FitWork();
        DpiChanged += (_, _) => BeginInvoke(FitWork);
        _snapshots.SelectedIndexChanged += (_, _) =>
        {
            if (_fillingSnapshot) return;
            if (_snapshots.SelectedItem is SnapshotPageChoice page) Start(t => LoadSnapshots(page.Offset, t));
            else Start(SelectSnapshot);
        };
        _analyze.Click += (_, _) => Start(Analyze);
        _save.Click += (_, _) => Start(Save, mutation: true);
        _confirm.Click += (_, _) => RunPrimary();
        _cancel.Click += (_, _) => { _work?.Cancel(); _xmlTree.Cancel(); };
        _close.Click += (_, _) => Close();
        ReloadTargetGroups();
        UpdateTargets();
        ExplorerUi.Theme(this, dark);
        _targets.UseTheme(dark);
        ThemeSourceAndResults(dark);
        Shown += (_, _) =>
        {
            updateSourceToggle();
            updatePreviewToggle();
            FitWork();
            Start(async token =>
            {
                await LoadSnapshots(0,token);
                await ShowIndexState(token);
            });
        };
        FormClosing += BeforeClose;
        UpdateControls();
    }

    private Action PaneToggle(ExplorerSplit split,int pane,Panel expanded,Panel opposite,string name,string controlName)
    {
        var collapsed=new Panel { Dock=pane==1?DockStyle.Top:DockStyle.Bottom, Height=37, Visible=false };
        opposite.Controls.Add(collapsed);
        var button=ExplorerUi.Button("",controlName,34);
        button.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        var tip=new ToolTip();
        Disposed += (_, _) => tip.Dispose();
        button.Click += (_, _) =>
        {
            bool hidden=pane==1?split.Panel1Collapsed:split.Panel2Collapsed;
            split.HidePane(pane,!hidden);
            if (hidden && pane==2) ShowPreview();
        };
        split.PreferenceChanged += (_, _) => Place();
        expanded.SizeChanged += (_, _) => Place();
        collapsed.SizeChanged += (_, _) => Place();
        return Place;

        void Place()
        {
            bool hidden=pane==1?split.Panel1Collapsed:split.Panel2Collapsed;
            var parent=hidden?collapsed:expanded;
            if(button.Parent!=parent)
            {
                parent.Controls.Add(button);
                button.BringToFront();
            }
            collapsed.Visible=hidden;
            button.Width=LogicalToDeviceUnits(hidden?128:34);
            button.Text=hidden?$"Zobrazit {name.ToLowerInvariant()}":"−";
            button.AccessibleName=$"{(hidden?"Zobrazit":"Skrýt")} {name.ToLowerInvariant()}";
            tip.SetToolTip(button,button.AccessibleName);
            button.Location=new(Math.Max(0,parent.ClientSize.Width-button.Width-LogicalToDeviceUnits(6)),0);
        }
    }

    private void ShowPreview()
    {
        if (_resultSplit.Panel2Collapsed) _resultSplit.HidePane(2,false);
        _results.SelectedIndex=0;
        if (IsHandleCreated) BeginInvoke(() =>
        {
            if (!IsDisposed) _workspace.ScrollControlIntoView(_results);
        });
    }

    private void UpdateCancel()
    {
        _cancel.Enabled = _cancel.Visible = _work != null || _xmlTree.Busy;
    }

    private void AlignMappingAreas(Panel source, Panel targets)
    {
        bool queued = false, applying = false;
        foreach (var panel in new[] { source, targets })
        {
            panel.SizeChanged += QueueAlignment;
            panel.LocationChanged += QueueAlignment;
            panel.VisibleChanged += QueueAlignment;
        }
        Shown += QueueAlignment;
        DpiChanged += (_, e) => QueueAlignment(this, e);

        void QueueAlignment(object? sender, EventArgs e)
        {
            if (queued || applying || !IsHandleCreated || IsDisposed) return;
            queued = true;
            BeginInvoke(() =>
            {
                queued = false;
                if (IsDisposed) return;
                applying = true;
                try
                {
                    if (source.Visible && targets.Visible)
                    {
                        var left = source.RectangleToScreen(source.ClientRectangle);
                        var right = targets.RectangleToScreen(targets.ClientRectangle);
                        int top = Math.Max(left.Top, right.Top);
                        int bottom = Math.Min(left.Bottom, right.Bottom);
                        if (bottom > top)
                        {
                            source.Padding = new(0, top-left.Top, 0, left.Bottom-bottom);
                            targets.Padding = new(0, top-right.Top, 0, right.Bottom-bottom);
                            return;
                        }
                    }
                    source.Padding = targets.Padding = Padding.Empty;
                }
                finally { applying = false; }
            });
        }
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key == (Keys.Control | Keys.F) && _search.Visible) { _search.Focus(); return true; }
        if (key == Keys.Escape)
        {
            if (_work is not null && !_mutation) _work.Cancel();
            else if (_xmlTree.Busy) _xmlTree.Cancel();
            else Close();
            return true;
        }
        return base.ProcessCmdKey(ref message, key);
    }

    private FeedAcquisitionEntry? SelectedSnapshot => (_snapshots.SelectedItem as Option<FeedAcquisitionEntry>)?.Value;

    private void Start(Func<CancellationToken, Task> work, bool mutation = false)
    {
        if (_stopping || _mutation || _lifetime.IsCancellationRequested) return;
        var previous = _pending;
        _work?.Cancel();
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _work = request;
        _mutation = mutation;
        UpdateControls();
        _pending = Execute(previous, work, request);
    }

    private async Task Execute(Task previous, Func<CancellationToken, Task> work, CancellationTokenSource request)
    {
        try
        {
            await previous;
            request.Token.ThrowIfCancellationRequested();
            await work(request.Token);
        }
        catch (OperationCanceledException) { if (!_stopping && ReferenceEquals(_work, request)) _status.Text = "Práce byla zrušena."; }
        catch (Exception error) { if (!_stopping && ReferenceEquals(_work, request)) _status.Text = Error(error); }
        finally
        {
            if (ReferenceEquals(_work, request))
            {
                _work = null;
                _mutation = false;
                if (!_stopping) UpdateControls();
            }
            request.Dispose();
        }
    }

    private async Task<T> Run<T>(string name, Func<UpdateScheduler, CancellationToken, Task<T>> action, CancellationToken request)
    {
        try { return await _operations.Run(name, action, request, Error); }
        catch (InvalidOperationException e) { throw new MappingUiException(e.Message); }
    }

    private async Task LoadSnapshots(int offset, CancellationToken token)
    {
        _status.Text = "Načítám snapshoty a historii…";
        bool exact=offset==0 && _monitor is {UseCurrent:false,Event.Acquisition:not null};
        var data = await _operations.Read(c => (c.ViewerSnapshots(_feed.Id, offset, SnapshotPage + 1),
            c.MappingStructures(_feed.Id, limit: 100),exact?c.AvailableMappingSnapshot(_feed.Id,_monitor!.Event.Acquisition!.Value):null));
        token.ThrowIfCancellationRequested();
        _fillingSnapshot = true;
        var choices=data.Item1.Take(SnapshotPage).ToList();
        if(data.Item3 is {} requested && choices.All(x=>x.Id!=requested.Id)) choices.Insert(0,requested);
        var newest = offset == 0 ? data.Item1.FirstOrDefault()?.Id : null;
        var items = choices.Select(e => new Option<FeedAcquisitionEntry>(e,
            (e.Id == newest ? "Nejnovější · " : "") + $"{FeedText.Date(e.Acquired)} · {FeedText.Bytes(e.Bytes)}")).ToArray();
        _snapshots.Items.Clear();
        // Stránkování je součástí seznamu, takže řádek snapshotu nepotřebuje vlastní tlačítka.
        int first = offset > 0 ? 1 : 0;
        if (offset > 0) _snapshots.Items.Add(new SnapshotPageChoice(Math.Max(0, offset - SnapshotPage), "↑ Novější snapshoty…"));
        _snapshots.Items.AddRange(items);
        if (data.Item1.Count > SnapshotPage) _snapshots.Items.Add(new SnapshotPageChoice(offset + SnapshotPage, "↓ Starší snapshoty…"));
        if (items.Length > 0)
        {
            int match = exact ? Array.FindIndex(items,e=>e.Value.Id==data.Item3?.Id) :
                _readOnly && offset == 0 ? Array.FindIndex(items, e => e.Value.Hash == _revision?.Evidence?.Hash) : -1;
            _snapshots.SelectedIndex = exact ? (match < 0 ? -1 : first + match) : first + Math.Max(0, match);
        }
        _fillingSnapshot = false;
        SetHistory(data.Item2);
        await SelectSnapshot(token);
        if(exact && data.Item3==null)
            _monitorHint.Text="Snapshot pozorování mezitím přestal být dostupný. V seznamu můžete vybrat jiný snapshot.";
        if(offset==0 && _monitor is {} context)
        {
            if(context.Field is Guid field && field!=Guid.Empty) _targets.SelectId(field);
            var selector=context.Event.After??context.Event.Before;
            if(selector!=null && _paths.ContainsKey(selector)) _search.Text=DisplayPath(selector);
            _results.SelectedIndex=1;
            for(int i=0;i<_comparisonSource.Items.Count;i++)
                if(_comparisonSource.Items[i] is Option<MappingStructureEntry> item && item.Value.Id==context.Event.Previous)
                {_comparisonSource.SelectedIndex=i;break;}
        }
    }

    private async Task SelectSnapshot(CancellationToken token)
    {
        ResetPreview();
        SetStructure(null, null);
        var snapshot = SelectedSnapshot;
        UpdateControls();
        if (snapshot == null) { _status.Text = "Pořiďte nejdřív snapshot aktualizací feedu v Knihovně."; return; }
        _status.Text = "Načítám dostupnou strukturu…";
        var (structure, lengths) = await _operations.Read(c => (c.MappingStructure(_feed.Id, snapshot.Hash),
            c.ReadValueLengths(snapshot.Hash)));
        token.ThrowIfCancellationRequested();
        SetStructure(structure, lengths);
        if (structure == null) await Analyze(token);
        else _status.Text = "Struktura vybraného snapshotu je dostupná.";
    }

    /// <summary>Položka seznamu snapshotů, která načte další stránku.</summary>
    private sealed record SnapshotPageChoice(int Offset, string Caption)
    {
        public override string ToString() => Caption;
    }

    private async Task Analyze(CancellationToken token)
    {
        if (SelectedSnapshot is not { } snapshot) return;
        _status.Text = "Analyzuji strukturu vybraného snapshotu…";
        var profile = await Run("analýza struktury pro mapování",
            (scheduler, ct) => scheduler.CreateMapping().ProfileSnapshotAsync(_feed.Id, snapshot.Id, ct), token);
        token.ThrowIfCancellationRequested();
        var lengths = await _operations.Read(c => c.ReadValueLengths(snapshot.Hash));
        token.ThrowIfCancellationRequested();
        SetStructure(profile, lengths);
        var history = await _operations.Read(c => c.MappingStructures(_feed.Id, limit: 100));
        token.ThrowIfCancellationRequested();
        SetHistory(history);
        _status.Text = $"Analyzováno {profile.Paths.Length:N0} strukturálních cest.";
    }

    private void SetStructure(StructureSnapshot? structure, IReadOnlyDictionary<string, PathValueLength>? lengths)
    {
        _structure = structure;
        _lengths = structure == null ? null : lengths;
        _paths.Clear();
        foreach (var path in structure?.Paths ?? [])
            if (path.Path.Kind is NodeKind.Element or NodeKind.Attribute) _paths.Add(path.Path.Canonical, path);
        RefreshMappedSources();
        FillTreeAndCandidates();
        ClearChanges();
        UpdateTargets();
        UpdateControls();
    }

    private MappingPlan Plan() => new(_recordPath, new(_namespaces, StringComparer.Ordinal), _bindings.Values.ToArray());

    private void Changed()
    {
        _dirty = true;
        ResetPreview();
        _status.Text = "Neuložené změny konceptu.";
        RefreshMappedSources();
        UpdateTargets();
        UpdateControls();
    }

    private async Task Save(CancellationToken token)
    {
        var plan = Plan();
        _ = MappingRules.FieldPaths(plan);
        Guid[] keys = _keys;
        var prior = _revision?.RevisionId;
        _status.Text = "Ukládám koncept…";
        var saved = await Run("uložení mapovacího konceptu",
            (scheduler, _) => Task.FromResult(scheduler.Catalog.SaveEditorDraft(_feed.Id, prior, plan, keys)), token);
        _revision = saved;
        _dirty = false;
        if (!_stopping) _status.Text = $"Koncept r{saved.Number} je uložen.";
    }

    /// <summary>
    /// Uloží ověřený koncept jako potvrzenou revizi. Samostatný dotaz už není potřeba: ověření náhledu
    /// je potvrzením a dosavadní aktivní index zůstává k dispozici, dokud ho nová indexace nenahradí.
    /// </summary>
    private async Task<bool> ConfirmRevision(CancellationToken token)
    {
        if (_structure is not { } profile || SelectedSnapshot is not { } snapshot ||
            _previewProof is not { } proof || ValidationErrors().Count != 0) return false;
        if (_revision?.Confirmed != null || _revision == null || _dirty) await Save(token);
        if (_stopping) return false;
        token.ThrowIfCancellationRequested();
        Guid revision = _revision!.RevisionId;
        try
        {
            _revision = await Run("potvrzení mapovací revize", (scheduler, ct) =>
                Task.FromResult(scheduler.Catalog.ConfirmEditorDraft(revision, snapshot.Id, profile.Id, proof, ct)), token);
        }
        catch (MappingUiException error) when (error.Message == StalePreview)
        {
            ResetPreview();
            throw;
        }
        if (!_stopping) _status.Text = $"Revize r{_revision.Number} byla potvrzena.";
        return !_stopping;
    }

    private void UpdateControls()
    {
        bool canEdit = !_readOnly && !_mutation && !_stopping;
        _snapshots.Enabled = !_mutation;
        _analyze.Visible = _analyze.Enabled = _work == null && SelectedSnapshot != null && _structure == null;
        _recordOptions.Enabled = canEdit;
        _recordMore.Enabled = canEdit;
        _targetGroup.Enabled = !_mutation;
        _targets.AllowDrop = canEdit;
        _dropHint.AllowDrop = canEdit;
        _preview.Enabled = !_mutation && _structure != null && _paths.ContainsKey(_recordPath) && _bindings.Count > 0;
        _firstRecord.Enabled = _recordCount.Enabled = !_mutation;
        _save.Enabled = canEdit && _dirty && _recordPath.Length > 0;
        var problems = ValidationErrors();
        var step = NextStep;
        _confirm.Text = _indexing ? "Indexuji…" : PrimaryText(step);
        _confirm.AccessibleName = _confirm.Text;
        _confirm.Visible = !_readOnly;
        _confirm.Enabled = canEdit && step switch
        {
            MappingStep.Verify or MappingStep.SaveAndIndex => _preview.Enabled && problems.Count == 0,
            MappingStep.Index => !_indexing && problems.Count == 0,
            _ => false
        };
        UpdateIndexControls(canEdit);
        UpdateCancel();
        UpdateSourceActions();
        var label = _dirty ? "Neuložený koncept" : _revision is { Confirmed: not null } r ? $"Potvrzená r{r.Number}" :
            _revision is { } d ? $"Uložený koncept r{d.Number}" : "Nové mapování";
        if (_readOnly) label += " · Jen pro čtení";
        string preview = _verified ? (_previewProof != null ? "Náhled ověřen" : "Náhled s diagnostikou") : "Náhled neověřen";
        _validation.Text = $"{label}   ·   {_bindings.Count}/{MappingRules.MaxFields} vazeb   ·   {preview}" +
            (problems.Count == 0 ? "" : $"   ·   {string.Join(" · ", problems)}");
    }

    private void BeforeClose(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose) return;
        if (!_stopping && !_mutation && _dirty &&
            !Confirm(this, "Zahodit neuložené změny konceptu?", "Zavřít editor"))
        {
            e.Cancel = true;
            return;
        }
        e.Cancel = true;
        _ = StopAsync();
    }

    internal Task StopAsync() => _closingWork ??= Finish();

    private async Task Finish()
    {
        _stopping = true;
        _work?.Cancel();
        await Task.WhenAll(_pending, _xmlTree.StopAsync(), StopIndexWatch());
        _sampleDocument?.Dispose();
        await Task.Yield();
        if (IsDisposed) return;
        _allowClose = true;
        Close();
    }
}
