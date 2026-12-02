using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingEditor
{
    private Control? _indexOffer;
    private readonly Label _indexContext=ExplorerUi.Label("");
    private sealed record IndexContext(long FeedVersion,UpdatePolicy Policy,MappingRevision? Configured,GenerationStatus? Active,bool Snapshot);
    private IndexContext? _indexReview;

    private Control IndexOfferView()
    {
        _indexContext.Name="MappingIndexUsage";
        var choices=ExplorerUi.Actions();
        Action(choices,"Použít revizi a indexovat","MappingUseAndIndex",176,()=>Start(t=>UseRevision(true,t),mutation:true));
        Action(choices,"Použít bez indexace","MappingUseWithoutIndex",153,()=>Start(t=>UseRevision(false,t),mutation:true));
        Action(choices,"Ponechat nastavení","MappingKeepIndexPolicy",153,()=>_indexOffer!.Visible=false);
        _indexOffer=ExplorerUi.Rows((_indexContext,false),(choices,false));
        _indexOffer.Dock=DockStyle.Top;
        _indexOffer.AutoSize=true;
        _indexOffer.Visible=false;
        return _indexOffer;
    }

    private async Task ShowIndexOffer(CancellationToken token)
    {
        if (_readOnly || _dirty || _revision is not { Confirmed: not null } revision) return;
        var context=await _operations.Read(catalog =>
        {
            var state=catalog.Load(_feed.Id);
            var policy=catalog.GetUpdatePolicy(_feed.Id);
            var configured=policy.Definition.RevisionId is Guid id?catalog.LoadRevision(id):null;
            var active=catalog.ActiveGeneration(_feed.Id) is Guid generation?catalog.ReadGeneration(_feed.Id,generation):null;
            return new IndexContext(state.Revision,policy,configured,active,state.LastSuccess?.AcquisitionId!=null);
        }).WaitAsync(token);
        if (_stopping) return;
        _indexReview=context;
        string activeRevision=context.Active?.Identity.RevisionId is Guid used
            ? used==revision.RevisionId?$"r{revision.Number}":
                context.Configured is {} configured && used==configured.RevisionId?$"r{configured.Number}":used.ToString()[..8]
            : "bez mapovací revize";
        _indexContext.Text=$"Potvrzena r{revision.Number} · Nastaveno {context.Policy.Definition.Mode}"+
            (context.Configured==null?"":$" / r{context.Configured.Number}")+
            $" · Aktivní generace {(context.Active==null?"chybí":$"{context.Active.Definition.Mode} / {activeRevision}")}";
        _indexOffer!.Visible=context.Configured?.RevisionId!=revision.RevisionId ||
            context.Active?.Identity.RevisionId!=revision.RevisionId;
    }

    private async Task UseRevision(bool enqueue,CancellationToken token)
    {
        if (_revision is not {Confirmed:not null} revision || _indexReview is not { } context) return;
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
        _indexOffer!.Visible=false;
        _status.Text=$"Pro budoucí indexaci je nastavena revize r{revision.Number}.";
        if (!enqueue) return;
        await _operations.Queue(new([_feed.Id]),context.Snapshot?UpdateOperation.Reindex:UpdateOperation.IfChanged);
        _status.Text=$"Indexace revize r{revision.Number} byla přidána do fronty. Výsledek najdete v Úlohách.";
    }
}
