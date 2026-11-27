using System.Security.Cryptography;
using System.Text;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record SemanticCategory(string Key,string Name,string[] Aliases);
public sealed record FieldProposal(string Path,string Category,string Reason,double Confidence,string? Selector=null);
public sealed record SuggestedMapping(Dictionary<string,string> Namespaces,FieldProposal[] Fields);
public sealed record MappingRevision(Guid ProfileId,Guid RevisionId,Guid FeedId,int Number,DateTimeOffset Created,
    DateTimeOffset? Confirmed,MappingPlan Plan);
public sealed record StructureSnapshot(Guid Id,Guid FeedId,string Hash,int Algorithm,string Shape,DateTimeOffset At,
    bool Complete,PathStatistics[] Paths);
public enum Severity { Information, Warning, Review, Incompatible }
public sealed record SchemaChange(string Reason,Severity Severity,string? Before,string? After,Guid[] Fields,bool Uncertain);
public sealed record SchemaComparison(Guid Previous,Guid Current,Guid? RevisionId,SchemaChange[] Changes);
public sealed record CompatibilityIssue(string Reason,Severity Severity,Guid? FieldId,long Count);
public sealed record CompatibilityReport(Guid FeedId,string Hash,Guid RevisionId,bool Compatible,CompatibilityIssue[] Issues);

public static class SchemaDiff
{
    public const int Algorithm=1;
    public static string Fingerprint(IEnumerable<PathStatistics> paths)
    {
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string key in paths.Where(p=>p.Path.Kind is not (NodeKind.Namespace or NodeKind.Declaration))
            .Select(p=>p.Path.Canonical).Order(StringComparer.Ordinal))
        {
            digest.AppendData(Encoding.UTF8.GetBytes(key));
            digest.AppendData([0]); // U+0000 is forbidden in XML names and namespace URIs.
        }
        return Convert.ToHexString(digest.GetHashAndReset());
    }
    public static SchemaComparison Compare(StructureSnapshot previous,StructureSnapshot current,MappingRevision? revision=null)
    {
        if(previous.FeedId!=current.FeedId || previous.Algorithm!=current.Algorithm ||
            (revision!=null && revision.FeedId!=current.FeedId)) throw new ArgumentException("IncomparableProfiles");
        var before=previous.Paths.ToDictionary(p=>p.Path.Canonical);
        var after=current.Paths.ToDictionary(p=>p.Path.Canonical);
        var fields=revision==null?new Dictionary<Guid,string>():MappingRules.FieldPaths(revision.Plan);
        var dependencies=revision==null?new Dictionary<Guid,string[]>():MappingRules.Dependencies(revision.Plan);
        var changes=new List<SchemaChange>();
        string? recordPath=revision?.Plan.RecordPath;
        bool sparse=!previous.Complete || !current.Complete ||
            (recordPath!=null && (before.GetValueOrDefault(recordPath)?.Occurrences<8 || after.GetValueOrDefault(recordPath)?.Occurrences<8));
        void Note(string reason,Severity severity,PathStatistics? left,PathStatistics? right)
        {
            string path=(left??right)!.Path.Canonical;
            Guid[] affected=dependencies.Where(f=>f.Value.Any(target=>target==path || target.StartsWith(path+"/",StringComparison.Ordinal)))
                .Select(f=>f.Key).ToArray();
            changes.Add(new(reason,severity,left?.Path.Canonical,right?.Path.Canonical,affected,
                sparse || left?.ParentCount<8 || right?.ParentCount<8));
        }
        var added=after.Values.Where(p=>!before.ContainsKey(p.Path.Canonical)).ToArray();
        foreach(var p in added) Note("NewPath",Severity.Information,null,p);
        var siblings=added.ToLookup(p=>(MappingRules.ParentPath(p.Path),p.Path.LocalName));
        var similar=added.ToLookup(p=>(MappingRules.ParentPath(p.Path),p.Path.Kind,p.EstimatedType,p.Path.NamespaceUri));
        var sameName=added.ToLookup(p=>(p.Path.Kind,p.Path.LocalName,p.Path.NamespaceUri));
        foreach(var a in before.Values)
        {
            string key=a.Path.Canonical;
            if (!after.TryGetValue(key,out var b))
            {
                var required=revision?.Plan.Fields.Any(f=>f.Required && fields[f.FieldId]==key)==true;
                var severity=key==recordPath || required ? (current.Complete?Severity.Incompatible:Severity.Review) : Severity.Information;
                Note(key==recordPath?"RecordPathAbsent":"ObservedAbsent",severity,a,null);
                // Hints only for an unambiguous nearby candidate. Never rewrite selectors.
                string parent=MappingRules.ParentPath(a.Path);
                var alternatives=siblings[(parent,a.Path.LocalName)].Take(2).ToArray();
                if (alternatives.Length==1)
                {
                    var candidate=alternatives[0];
                    if (candidate.Path.Kind!=a.Path.Kind) Note("NodeKindChanged",Severity.Review,a,candidate);
                    if (candidate.Path.NamespaceUri!=a.Path.NamespaceUri) Note("NamespaceChanged",Severity.Review,a,candidate);
                }
                else
                {
                    var moves=sameName[(a.Path.Kind,a.Path.LocalName,a.Path.NamespaceUri)].Take(2).ToArray();
                    if (moves.Length==1) Note("PossibleMove",Severity.Review,a,moves[0]);
                    else if(a.Path.Kind is NodeKind.Element or NodeKind.Attribute)
                    {
                        var renames=similar[(parent,a.Path.Kind,a.EstimatedType,a.Path.NamespaceUri)].Take(2).ToArray();
                        if (renames.Length==1) Note("PossibleRename",Severity.Review,a,renames[0]);
                    }
                }
                continue;
            }
            if ((key!=recordPath && (a.Maximum>1)!=(b.Maximum>1)) || (a.Minimum==0)!=(b.Minimum==0))
                Note("CardinalityClass",Severity.Review,a,b);
            double delta=Math.Abs((double)a.ParentsContaining/a.ParentCount-(double)b.ParentsContaining/b.ParentCount);
            if(delta>=.20) Note("PresenceFrequency",Severity.Warning,a,b);
            if(a.EstimatedType!=b.EstimatedType) Note("EstimatedType",Severity.Warning,a,b);
        }
        if (revision==null && previous.Shape!=current.Shape)
        {
            var old=MappingRules.Propose(previous.Paths).FirstOrDefault();
            var next=MappingRules.Propose(current.Paths).FirstOrDefault();
            if(old!=null && next!=null && old.Path!=next.Path && !after.ContainsKey(old.Path))
                Note("RecordCandidateChanged",Severity.Review,before[old.Path],after[next.Path]);
        }
        return new(previous.Id,current.Id,revision?.RevisionId,changes.ToArray());
    }

    public static IEnumerable<FieldProposal> Suggest(IEnumerable<PathStatistics> paths,IEnumerable<SemanticCategory> categories)
    {
        var known=categories.ToArray();
        var lookup=known.SelectMany(c=>c.Aliases.Append(c.Name).Append(c.Key).Select(a=>(Alias:a,Category:c)))
            .ToLookup(x=>x.Alias,StringComparer.OrdinalIgnoreCase);
        foreach(var p in paths.Where(p=>p.Path.Kind is NodeKind.Element or NodeKind.Attribute && p.EstimatedType!="container"))
        {
            bool barcode=p.Samples.Count>0 && p.Samples.All(v=>v.Length is 8 or 12 or 13 or 14 && v.All(char.IsAsciiDigit));
            foreach(var group in lookup[p.Path.LocalName].DistinctBy(x=>x.Category.Key))
            {
                bool supported=group.Category.Key=="gtin" && barcode;
                yield return new(p.Path.Canonical,group.Category.Key,supported?"Alias, scalar path and barcode-shaped sample":"Alias and scalar path",
                    supported ? .95 : .75);
            }
            if (barcode && p.Samples.Count>=2 && !lookup.Contains(p.Path.LocalName) && known.Any(c=>c.Key=="gtin"))
                yield return new(p.Path.Canonical,"gtin","Multiple fixed-length digit samples on a scalar path",.45);
        }
    }

    public static SuggestedMapping SuggestFields(StructureSnapshot profile,string recordPath,IEnumerable<SemanticCategory> categories)
    {
        var paths=profile.Paths.ToDictionary(p=>p.Path.Canonical,p=>p.Path);
        if(!paths.TryGetValue(recordPath,out var record) || record.Kind!=NodeKind.Element) throw new ArgumentException("RecordPath");
        var bindings=new Dictionary<string,string>();
        var fields=new List<FieldProposal>();
        foreach(var idea in Suggest(profile.Paths,categories).OrderBy(i=>i.Path,StringComparer.Ordinal))
        {
            if(idea.Path!=recordPath && !idea.Path.StartsWith(recordPath+"/",StringComparison.Ordinal)) continue;
            var parts=new Stack<string>();
            for(string path=idea.Path;path!=recordPath;)
            {
                var node=paths[path];
                string prefix="";
                if(node.NamespaceUri.Length>0)
                {
                    var key=bindings.FirstOrDefault(kv=>kv.Value==node.NamespaceUri).Key ??
                        (node.NamespaceUri=="http://www.w3.org/XML/1998/namespace"?"xml":"ns"+(bindings.Count+1));
                    if(!bindings.ContainsKey(key) && bindings.Count==32) {parts.Clear();break;}
                    bindings[key]=node.NamespaceUri;
                    prefix=key+":";
                }
                parts.Push((node.Kind==NodeKind.Attribute?"@":"")+prefix+node.LocalName);
                path=MappingRules.ParentPath(node);
            }
            if(parts.Count==0 && idea.Path!=recordPath) continue;
            string selector=parts.Count==0?".":string.Join('/',parts);
            try { _=MappingRules.FieldPaths(new(recordPath,bindings,[new(Guid.NewGuid(),"proposal",selector)])); }
            catch(XmlProcessingException) {continue;}
            fields.Add(idea with {Selector=selector});
        }
        return new(bindings,fields.ToArray());
    }
}
