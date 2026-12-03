using System.Globalization;
using System.Text;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record ProductImageEntry(Guid Id,string Url,string? Supplier,ImageRole SourceRole,DownloadProvenance Provenance,
    bool Selected,string Diagnostic)
{
    internal bool Use {get;set;}=Selected;
    internal bool CandidateApproved {get;set;}
    internal bool Main {get;set;}=Selected && SourceRole==ImageRole.Main;
    internal string Authority => Uri.TryCreate(Url,UriKind.Absolute,out var uri) && uri.Scheme is "https" or "http" && uri.UserInfo.Length==0
        ? uri.GetLeftPart(UriPartial.Authority) : "Nepovolená URL";
    internal string Label => Uri.TryCreate(Url,UriKind.Absolute,out var uri) && uri.Scheme is "https" or "http" && uri.UserInfo.Length==0
        ? ViewerPresentation.Short(uri.Segments.LastOrDefault()?.TrimEnd('/')??"",80) : "";
}

internal sealed record ProductImageProduct(Guid Id,string Label,ImageIdentifiers Keys,List<ProductImageEntry> Images,string Diagnostic)
{
    internal IEnumerable<ImageDownloadRequest> Requests(bool includeUnchecked=false)
    {
        bool hasMain=Images.Any(image=>image.Main && (image.Use || includeUnchecked));
        int ordinal=0;
        foreach(var image in Images)
        {
            if(!image.Use && !includeUnchecked) continue;
            int position=image.Main?1:++ordinal;
            yield return new(image.Id.ToString("N"),image.Url,Keys,image.Supplier,image.Main?ImageRole.Main:ImageRole.Gallery,
                position,image.Provenance){OutputGroup=Id.ToString("N"),GroupIncludesMain=hasMain};
        }
    }
}

internal sealed record ProductImageSnapshot(ProductImageProduct[] Products,string? Diagnostic);

internal static class ProductImageSnapshots
{
    internal const int MaximumProducts=1000,MaximumImages=3000;
    private const int SnapshotCharacters=4<<20;

    internal static ProductImageSnapshot FromEnrichment(EnrichmentSession session,SemanticSchema schema,
        IEnumerable<EnrichmentRow> rows,CancellationToken token)
    {
        var fields=schema.Fields.ToDictionary(field=>field.Key,field=>field.Id,StringComparer.Ordinal);
        var names=session.Sources.ToDictionary(source=>source.Feed,source=>source.Name);
        return Build(rows.Select(Read),null,token);

        ProductImageProduct Read(EnrichmentRow row)
        {
            token.ThrowIfCancellationRequested();
            var cells=row.Cells.ToDictionary(cell=>cell.Field);
            string? Value(string key)
            {
                Guid field=fields.GetValueOrDefault(key);
                var match=session.Preset.Keys.FirstOrDefault(entry=>entry.Field==field);
                if(match!=null && !string.IsNullOrEmpty(row.Input[match.Column])) return row.Input[match.Column];
                for(int i=0;i<row.Input.Length;i++) if (InputKey(session.Headers[i])==key && !string.IsNullOrEmpty(row.Input[i])) return row.Input[i];
                return cells.GetValueOrDefault(field)?.Values.FirstOrDefault();
            }
            string id=row.Position.ToString(CultureInfo.InvariantCulture);
            string? ean=Value("gtin"),internalId=Value("internal_id");
            var custom=row.Input.Select((value,i)=>(value,i)).Where(item=>item.value is {Length:<=2048})
                .ToDictionary(item=>"Column"+(item.i+1).ToString(CultureInfo.InvariantCulture),item=>item.value!);
            var identifiers=new ImageIdentifiers(id,ean,Value("mpn"),Value("sku"),internalId,custom);
            string diagnostic=(row.Complete?"":"Neúplný důkaz · ")+row.Status+(row.Conflicts>0?" · Konflikt":"")+
                (row.Input.Any(value=>value is {Length:>2048})?" · Nadlimitní vlastní sloupce":"");
            var images=new List<ProductImageEntry>();
            Add("image",ImageRole.Main);
            Add("gallery",ImageRole.Gallery);
            return new(Guid.NewGuid(),Value("name")??ean??internalId??("Vstup "+id),identifiers,images,diagnostic);

            void Add(string fieldKey,ImageRole role)
            {
                if(!fields.TryGetValue(fieldKey,out var field) || !cells.TryGetValue(field,out var cell)) return;
                foreach(string url in cell.Values)
                {
                    var proof=ProofFor(cell,url).ToArray();
                    images.Add(Entry(url,role,proof,true,cell.Rule,cell.Conflict,cell.Complete));
                }
                var strategy=session.Preset.Fields.Single(spec=>spec.Field==field).Strategy??session.Preset.Strategy;
                if((cell.Conflict || !cell.Complete || strategy==EnrichmentStrategy.ManualOnly) && strategy!=EnrichmentStrategy.SelectedSource)
                {
                    foreach(var candidate in session.Candidates(row.Key,field,size:16,cancellation:token).Where(candidate=>candidate.CanSelect))
                    foreach(string url in candidate.Interpreted)
                    {
                        if(images.Count>=128) break;
                        if(!images.Any(item=>item.SourceRole==role && item.Url.Equals(url,StringComparison.Ordinal)))
                            images.Add(Entry(url,role,[candidate],false,"Doložený kandidát · vyžaduje výběr",cell.Conflict,cell.Complete));
                    }
                }
            }

            ProductImageEntry Entry(string url,ImageRole role,EnrichmentCandidate[] proof,bool chosen,string rule,bool conflict,bool complete)
            {
                var links=proof.Select(p=>RecordKey(p.Record)).Distinct(StringComparer.Ordinal).ToArray();
                string? supplier=proof.Select(p=>names.GetValueOrDefault(p.Record.Identity.FeedId)).FirstOrDefault();
                var details=new Dictionary<string,string>{{"inputRow",id},{"sourceRole",role.ToString()},
                    {"rule",rule},{"conflict",conflict.ToString()},{"identityComplete",complete.ToString()}};
                for(int i=0;i<Math.Min(links.Length,48);i++) details.Add("record"+(i+1),links[i]);
                var item=new ProductImageEntry(Guid.NewGuid(),url,supplier,role,new("G4",id,details),chosen,rule);
                if(images.Any(existing=>existing.Main)) item.Main=false;
                return item;
            }
        }
    }

    internal static ProductImageSnapshot FromSearch(IndexSearch index,SemanticSchema schema,FeedLibrary library,
        IEnumerable<(SearchRecord Record,bool Partial)> records,string? diagnostic,CancellationToken token)
    {
        var fields=schema.Fields.ToDictionary(field=>field.Id,field=>field.Key);
        var names=library.Feeds.ToDictionary(feed=>feed.Id,feed=>feed.Name);
        return Build(Products(),diagnostic,token);

        IEnumerable<ProductImageProduct> Products()
        {
            foreach(var batch in records.DistinctBy(item=>item.Record).Take(MaximumProducts+1).Chunk(64))
            {
                var omissions=index.ValueOmissions(batch.Select(item=>item.Record).ToArray(),token).ToLookup(item=>item.Record);
                foreach(var (record,partial) in batch)
                    yield return Read(record,partial || omissions[record].Any(IsRelevant));
            }
        }

        bool IsRelevant(SearchFieldOmission item) => fields.GetValueOrDefault(item.Field) switch
        {
            "image" or "gallery"=>true,
            "gtin" or "sku" or "mpn" or "internal_id" or "name"=>item.Evidence.Any(e=>e.AppliesTo(raw:true)),
            _=>false
        };

        ProductImageProduct Read(SearchRecord record,bool partial)
        {
            var values=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            long after=0;
            for(int count=0;count<4;count++)
            {
                var page=index.RecordValues(record,after,256,token,includeOmissions:false);
                foreach(var cell in page.Rows)
                {
                    partial|=cell.Omitted;
                    if(cell.Omitted || cell.Field is not Guid field || !fields.TryGetValue(field,out string? key) || cell.Text is not string value ||
                        cell.Interpreted!=(key is "image" or "gallery")) continue;
                    if(!values.TryGetValue(key,out var entries)) values.Add(key,entries=[]);
                    entries.Add(value);
                }
                if(!page.More || page.Rows.Count==0) break;
                if(count==3) partial=true;
                after=page.Rows[^1].Id;
            }
            string? First(string key)=>values.GetValueOrDefault(key)?.FirstOrDefault();
            string id=RecordKey(record);
            string state=partial?"Neúplné indexové podklady":"Připnutý záznam";
            var images=new List<ProductImageEntry>();
            foreach(var (key,role) in new[]{("image",ImageRole.Main),("gallery",ImageRole.Gallery)})
            foreach(string url in values.GetValueOrDefault(key)??[])
            {
                var details=new Dictionary<string,string>{{"sourceRole",role.ToString()},{"identityComplete",(!partial).ToString()}};
                var item=new ProductImageEntry(Guid.NewGuid(),url,names.GetValueOrDefault(record.Identity.FeedId),role,new("Index",id,details),true,state);
                if(images.Any(existing=>existing.Main)) item.Main=false;
                images.Add(item);
            }
            return new(Guid.NewGuid(),First("name")??First("gtin")??record.Ordinal.ToString(CultureInfo.InvariantCulture),
                new(id,First("gtin"),First("mpn"),First("sku"),First("internal_id")),images,state);
        }
    }

    private static ProductImageSnapshot Build(IEnumerable<ProductImageProduct> products,string? diagnostic,CancellationToken token)
    {
        var rows=new List<ProductImageProduct>();
        long characters=0;
        int images=0,visited=0;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        foreach(var row in products)
        {
            token.ThrowIfCancellationRequested();
            if(++visited>MaximumProducts || clock.Elapsed>TimeSpan.FromSeconds(30)) {AppendLimit();break;}
            if(row.Images.Count==0) continue;
            characters+=row.Keys.Custom?.Values.Sum(value=>(long)value.Length)??0;
            if(characters>SnapshotCharacters) {AppendLimit();break;}
            var kept=new List<ProductImageEntry>();
            foreach(var item in MergeDuplicates(row.Images))
            {
                characters+=item.Url.Length+(item.Provenance.Record?.Length??0);
                characters+=item.Provenance.Details?.Values.Sum(value=>(long)value.Length)??0;
                if(images==MaximumImages || characters>SnapshotCharacters) {AppendLimit();break;}
                kept.Add(item);
                images++;
            }
            if(kept.Count>0) rows.Add(row with {Images=kept});
            if(images==MaximumImages || characters>SnapshotCharacters) break;
        }
        return new(rows.ToArray(),diagnostic);
        void AppendLimit()=>diagnostic=(diagnostic==null?"":diagnostic+" · ")+"Dosažen rozpočet pracovního snapshotu.";
    }

    private static IEnumerable<ProductImageEntry> MergeDuplicates(IReadOnlyList<ProductImageEntry> images)
    {
        return images.Select((image,index)=>(image,index)).Where(item=>!string.IsNullOrWhiteSpace(item.image.Url))
            .GroupBy(item=>item.image.Url,StringComparer.Ordinal).Select(group=>
            {
                var winner=group.OrderByDescending(item=>item.image.Selected)
                    .ThenByDescending(item=>item.image.Main || item.image.SourceRole==ImageRole.Main).First();
                var others=group.Where(item=>item.index!=winner.index).Select(item=>item.image).ToArray();
                if(others.Length==0) return winner;
                var provenance=winner.image.Provenance;
                var details=new Dictionary<string,string>(provenance.Details??new Dictionary<string,string>());
                details["duplicateBindings"]=others.Length.ToString(CultureInfo.InvariantCulture);
                details["sourceRoles"]=string.Join(", ",group.Select(item=>item.image.SourceRole).Distinct());
                var links=others.SelectMany(image=>
                    (image.Provenance.Details??new Dictionary<string,string>())
                        .Where(pair=>pair.Key.StartsWith("record",StringComparison.Ordinal)).Select(pair=>pair.Value)
                        .Prepend(image.Provenance.Record??"")
                        .Select(record=>$"{image.SourceRole} · {image.Provenance.Source} · {record} · {(image.Selected?"vybráno":"kandidát")}"))
                    .Distinct(StringComparer.Ordinal).Take(48).ToArray();
                for(int i=0;i<links.Length;i++) details["duplicateOrigin"+(i+1).ToString(CultureInfo.InvariantCulture)]=links[i];
                return (image:winner.image with {Provenance=provenance with {Details=details}},winner.index);
            }).OrderBy(item=>item.index).Select(item=>item.image);
    }

    private static IEnumerable<EnrichmentCandidate> ProofFor(EnrichmentCell cell,string url) =>
        (cell.Contributors??(cell.Selected==null?[]:[cell.Selected])).Where(candidate=>
            candidate.Original.Contains(url,StringComparer.Ordinal) || candidate.Interpreted.Contains(url,StringComparer.Ordinal));

    private static string RecordKey(SearchRecord record) => $"{record.Identity.FeedId:D}/{record.Identity.GenerationId:D}/{record.Ordinal}";
    private static string InputKey(string name) => new string(name.Normalize(NormalizationForm.FormD).ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray()) switch
    {
        "ean" or "gtin" or "eangtin" or "barcode"=>"gtin", "pn" or "mpn" or "pnmpn"=>"mpn", "sku"=>"sku",
        "interniid" or "internikod" or "internikodsortimentu" or "interniidentifikator" or "internalid" or "internalcode"=>"internal_id",_=>""
    };
}
