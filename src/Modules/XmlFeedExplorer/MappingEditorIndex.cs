using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Předání ověřeného mapování do indexace: jediná akce „Uložit a indexovat“ potvrdí revizi,
/// nastaví ji pro indexaci feedu a zařadí indexaci, jejíž průběh a výsledek editor ukazuje.
/// </summary>
internal sealed partial class MappingEditor
{
    private enum MappingStep { Verify, SaveAndIndex, Index, Done }

    private readonly Label _indexContext=ExplorerUi.Label("");
    private readonly ProgressBar _indexProgress=new()
    {
        Name="MappingIndexProgress", Style=ProgressBarStyle.Marquee, Width=140, Height=13, Margin=new(0,5,10,0), Visible=false,
        AccessibleName="Průběh indexace mapování"
    };
    private readonly FluentButton _saveOnly=MappingPresentation.MappingButton("Uložit bez indexace","MappingUseWithoutIndex",150);
    private Control? _indexPanel;
    private sealed record IndexContext(long FeedVersion,UpdatePolicy Policy,MappingRevision? Configured,GenerationStatus? Active,bool Snapshot);
    private IndexContext? _indexReview;
    private Task _indexWatch=Task.CompletedTask;
    private readonly CancellationTokenSource _watchStop=new();
    private bool _indexing;
    private Color? _contextInk;

    private Control IndexView()
    {
        _indexContext.Name="MappingIndexUsage";
        _indexContext.Margin=new(0,3,0,0);
        var row=new FlowLayoutPanel { AutoSize=true, Dock=DockStyle.Top, WrapContents=false, Margin=new(0,2,0,4), Padding=Padding.Empty };
        row.Controls.AddRange([_indexProgress,_indexContext]);
        _indexPanel=row;
        _indexPanel.Visible=false;
        _saveOnly.Click+=(_,_)=>Start(t=>Publish(index:false,t),mutation:true);
        Disposed+=(_,_)=>_watchStop.Dispose();
        return row;
    }

    private MappingStep NextStep =>
        _readOnly ? MappingStep.Done :
        _dirty || _revision?.Confirmed==null ? (_previewProof==null ? MappingStep.Verify : MappingStep.SaveAndIndex) :
        _indexReview is { } context && (context.Configured?.RevisionId!=_revision.RevisionId ||
            context.Active?.Identity.RevisionId!=_revision.RevisionId) ? MappingStep.Index : MappingStep.Done;

    private void RunPrimary()
    {
        switch (NextStep)
        {
            case MappingStep.Verify:
                ShowPreview();
                Start(Preview);
                break;
            case MappingStep.SaveAndIndex or MappingStep.Index:
                Start(t=>Publish(index:true,t),mutation:true);
                break;
        }
    }

    private static string PrimaryText(MappingStep step) => step switch
    {
        MappingStep.SaveAndIndex => "Uložit a indexovat",
        MappingStep.Index => "Indexovat",
        _ => "Ověřit mapování"
    };

    /// <summary>Potvrdí ověřený koncept (pokud je potřeba) a nastaví revizi pro indexaci feedu.</summary>
    private async Task Publish(bool index,CancellationToken token)
    {
        if (NextStep==MappingStep.SaveAndIndex && !await ConfirmRevision(token)) return;
        if (_stopping || _revision is not { Confirmed: not null } revision) return;
        await LoadIndexContext(token);
        if (_stopping || _indexReview is not { } context) return;
        if (context.Configured?.RevisionId!=revision.RevisionId)
        {
            await Run("použití potvrzené revize",(scheduler,ct)=>
            {
                ct.ThrowIfCancellationRequested();
                var old=context.Policy.Definition;
                var fields=old.Mode==IndexMode.Semantic?old.Fields:null;
                var keys=scheduler.Catalog.ReadMappingKeys(revision.RevisionId);
                var definition=new IndexDefinition(IndexMode.Semantic,RevisionId:revision.RevisionId,Trigram:old.Trigram,
                    Fields:fields,KeyFields:keys.Length==0?old.KeyFields:keys);
                scheduler.Catalog.SaveUpdatePolicy(_feed.Id,context.Policy with {Definition=definition},context.FeedVersion);
                return Task.FromResult(true);
            },token);
            await LoadIndexContext(token);
        }
        if (_stopping) return;
        if (!index)
        {
            ShowContext($"Revize r{revision.Number} je nastavená pro indexaci. Použije se při příští aktualizaci feedu.",null);
            _status.Text=$"Revize r{revision.Number} je uložená.";
            return;
        }
        var (accepted,finished)=_operations.Enqueue(new([_feed.Id]),context.Snapshot?UpdateOperation.Reindex:UpdateOperation.IfChanged);
        await accepted;
        if (_stopping) return;
        _status.Text=$"Revize r{revision.Number} je uložená.";
        _indexWatch=WatchIndexing(finished,revision);
    }

    private async Task WatchIndexing(Task<UpdateAttempt[]> finished,MappingRevision revision)
    {
        _indexing=true;
        ShowContext($"Indexuji revizi r{revision.Number} · {FeedText.Stage(null)}…",null);
        _indexProgress.Visible=true;
        UpdateControls();
        var scheduler=_operations.Scheduler;
        void OnProgress(UpdateProgress progress)
        {
            if (progress.Feed!=_feed.Id) return;
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(()=>
                {
                    if (_indexing && !_stopping) _indexContext.Text=$"Indexuji revizi r{revision.Number} · {FeedText.Stage(progress.Stage)}…";
                });
            }
            catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException) { }
        }
        if (scheduler!=null) scheduler.Progress+=OnProgress;
        string text;
        UpdateState? state;
        try
        {
            var attempt=(await finished.WaitAsync(_watchStop.Token)).FirstOrDefault(a=>a.Feed==_feed.Id);
            state=attempt?.State;
            text=attempt switch
            {
                null => "Indexace neproběhla.",
                { State: UpdateState.Current, Overflow.Length: > 0 } => $"Indexace dokončena s upozorněním · revize r{revision.Number} je aktivní.",
                { State: UpdateState.Current } => $"Indexace dokončena · revize r{revision.Number} je aktivní.",
                { State: UpdateState.Unchanged } => "Indexace dokončena · index se nezměnil.",
                { Overflow: [{ Policy: OverflowPolicy.Stop } failure, ..] } => $"Indexace zastavena · {FeedText.Overflow(failure)}",
                _ => $"Indexace: {FeedText.State(attempt.State)}"+(FeedText.Diagnostic(attempt.Diagnostic) is { } why ? " · "+why : "")
            };
        }
        catch (OperationCanceledException) when (_stopping) { return; }
        catch (OperationCanceledException) { (text,state)=("Indexace byla zrušena.",UpdateState.Canceled); }
        catch (InvalidOperationException error) { (text,state)=("Indexace selhala · "+error.Message,UpdateState.Failed); }
        finally
        {
            if (scheduler!=null) scheduler.Progress-=OnProgress;
        }
        if (_stopping || IsDisposed) return;
        _indexing=false;
        _indexProgress.Visible=false;
        try { await LoadIndexContext(_watchStop.Token); }
        catch (OperationCanceledException) when (_stopping) { return; }
        catch (InvalidOperationException) { }
        if (_stopping || IsDisposed) return;
        ShowContext(text,FeedText.StateInk(state,_dark));
        UpdateControls();
    }

    private async Task LoadIndexContext(CancellationToken token)
    {
        _indexReview=await _operations.Read(catalog =>
        {
            var state=catalog.Load(_feed.Id);
            var policy=catalog.GetUpdatePolicy(_feed.Id);
            var configured=policy.Definition.RevisionId is Guid id?catalog.LoadRevision(id):null;
            var active=catalog.ActiveGeneration(_feed.Id) is Guid generation?catalog.ReadGeneration(_feed.Id,generation):null;
            return new IndexContext(state.Revision,policy,configured,active,state.LastSuccess?.AcquisitionId!=null);
        }).WaitAsync(token);
    }

    /// <summary>Po otevření potvrzené revize řekne lidsky, zda ji indexace používá.</summary>
    private async Task ShowIndexState(CancellationToken token)
    {
        if (_readOnly || _dirty || _revision is not { Confirmed: not null } revision) return;
        await LoadIndexContext(token);
        if (_stopping || _indexing || _indexReview is not { } context) return;
        bool configured=context.Configured?.RevisionId==revision.RevisionId;
        bool active=context.Active?.Identity.RevisionId==revision.RevisionId;
        ShowContext(configured && active ? $"Revize r{revision.Number} je aktivní v indexu." :
            configured ? $"Revize r{revision.Number} je nastavená pro indexaci, aktivní index ji zatím nepoužívá." :
            $"Revize r{revision.Number} je potvrzená. Indexace nyní používá "+
                (context.Configured is { } other ? $"revizi r{other.Number}." : ModeText(context.Policy.Definition.Mode)+"."),null);
        UpdateControls();
    }

    private static string ModeText(IndexMode mode) => mode switch
    {
        IndexMode.Structural => "jen strukturální index",
        IndexMode.Selective => "výběrovou indexaci cest",
        IndexMode.Full => "úplnou indexaci",
        _ => "jiné nastavení"
    };

    private void ShowContext(string text,Color? ink)
    {
        _contextInk??=_indexContext.ForeColor;
        _indexContext.Text=text;
        _indexContext.ForeColor=ink??_contextInk.Value;
        _indexPanel!.Visible=true;
    }

    private void UpdateIndexControls(bool canEdit)
    {
        var step=NextStep;
        _saveOnly.Visible=step is MappingStep.SaveAndIndex || step==MappingStep.Index && _indexReview?.Configured?.RevisionId!=_revision?.RevisionId;
        _saveOnly.Enabled=canEdit && !_indexing;
        if (_dirty && !_indexing && _indexPanel!=null) _indexPanel.Visible=false;
    }

    private Task StopIndexWatch()
    {
        _watchStop.Cancel();
        return _indexWatch;
    }
}
