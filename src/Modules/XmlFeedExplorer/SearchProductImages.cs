using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class SearchSection
{
    private async Task ShowProductImages(CancellationToken token)
    {
        if(_run is not {} run) return;
        var selected=SelectedResults();
        var current=_rows;
        var bulk=run.Bulk;
        string[] scopes=run.Request.Bulk?
            ["Aktuální stránka shod","Vybrané záznamy","Všechny dostupné výsledky hromadného hledání"]:
            ["Aktuální stránka","Vybrané záznamy","Všechny dostupné shody dotazu"];
        int scope=ProductImageManager.Scope(this,_dark,scopes);if(scope<0)return;
        var definitions=_schema;var library=_library;
        string? note=run.Diagnostic;
        if(run.Session.MissingIndexes.Count>0)note="Výběr zahrnuje nepokryté zdroje.";
        var snapshot=await Task.Run(()=>ProductImageSnapshots.FromSearch(run.Session,definitions,library,Records(),note,token),token);
        await ProductImageManager.Show(this,_operations,snapshot,_dark,token);

        IEnumerable<(SearchRecord Record,bool Partial)> Records()
        {
            if(scope is 0 or 1)
            {
                foreach(var row in scope==0?current:selected) yield return (row.Record,row.Partial);
                yield break;
            }
            if(!run.Request.Bulk)
            {
                foreach(var record in Hits(run.Request.Input,run.Request.Mode,false))yield return record;
                yield break;
            }
            foreach(var value in bulk.Where(row=>row.Input!=null && row.Match is {Evaluated:true,UniqueRecords:>0}).DistinctBy(row=>row.Input))
                foreach(var record in Hits(value.Input!,MatchMode.Exact,value.Match?.ScopeComplete==false))yield return record;
        }
        IEnumerable<(SearchRecord Record,bool Partial)> Hits(string value,MatchMode mode,bool partial)
        {
            var cursor=run.Session.Query(value,new(mode,run.Request.Case,PageSize:100,Maximum:10_000));
            do
            {
                foreach(var hit in cursor.Next(token)) yield return (new(hit.Identity,hit.Ordinal),partial || hit.ValueOmitted || hit.PathOmitted);
            }while(cursor.End==SearchEnd.More);
        }
    }
}
