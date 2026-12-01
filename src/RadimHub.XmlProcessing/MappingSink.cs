using System.Text;
using System.Diagnostics;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;

namespace RadimHub.XmlProcessing;

/// <summary>Provisional records are delivered synchronously inside the isolated worker.</summary>
public sealed class MappingSink : IXmlEventSink
{
    private sealed class Element(NodeAddress address)
    {
        internal readonly NodeAddress Address=address;
        internal readonly Dictionary<XName,string> Attributes=[];
        internal readonly List<(int Index,StringBuilder Text)> Captures=[];
        internal bool Started;
    }
    private sealed record Token(NodeKind Kind,XName? Name,string? Value,bool Close=false);
    private readonly List<Token> tape=[];
    private readonly List<Element> stack=[];
    private readonly MappingRequest request;
    private readonly Action<MappedRecord> emit;
    private readonly MappingRules.Selector[] selectors;
    private readonly HashSet<XName> interesting=[];
    private readonly XmlNamespaceManager namespaces=new(new NameTable());
    private readonly Dictionary<(Guid,string),long> issues=[];
    private readonly Dictionary<(Guid,string),long> parameterIssues=[];
    private readonly Dictionary<Guid,ProductParameter> parameters;
    private readonly bool fallback;
    private readonly List<string>[] values;
    private readonly List<XObject>?[] unitNodes;
    private readonly XPathExpression?[] expressions;
    private long records,emitted;
    private long subtreeTicks;
    public double SubtreeEvaluationMs=>subtreeTicks*1000d/Stopwatch.Frequency;
    private int budget,recordUnits;
    private NodeKind currentKind;
    private StringBuilder? attribute;
    private bool active;

    public MappingSink(MappingRequest request,Action<MappedRecord> emit)
    {
        MappingRules.Validate(request);
        this.request=request;
        this.emit=emit;
        selectors=MappingRules.Compile(request.Plan!);
        parameters=request.Plan!.Fields.SelectMany(f=>f.Parameters??[]).ToDictionary(p=>p.Binding.FieldId);
        foreach (var (prefix,uri) in request.Plan!.Namespaces) namespaces.AddNamespace(prefix,uri);
        foreach (var step in selectors.SelectMany(s=>s.Steps))
        {
            if (step.Filter!=null) interesting.Add(step.Filter);
            if (step.Attribute) interesting.Add(step.Name);
        }
        expressions=selectors.Select(s=>s.Fallback?XPathExpression.Compile(s.Field.Selector,namespaces):null).ToArray();
        fallback=selectors.Any(s=>s.Fallback);
        values=selectors.Select(_=>new List<string>()).ToArray();
        unitNodes=selectors.Select(s=>s.Units!=null && s.Fallback?new List<XObject>():null).ToArray();
    }

    private void Charge(int bytes)
    {
        if (bytes>request.SubtreeBudget-budget) throw new XmlProcessingException("SubtreeBudget");
        budget+=bytes;
    }
    private void Retain(int units)
    {
        if (units>131072-recordUnits) throw new XmlProcessingException("MappedRecordLimit");
        recordUnits+=units;
    }
    public void Begin(NodeAddress node)
    {
        currentKind=node.Path.Kind;
        if (node.Path.Kind==NodeKind.Element && node.Path.Canonical==request.Plan!.RecordPath)
        {
            records++;
            active=request.Mode!=MappingMode.Preview || (emitted<request.PreviewCount &&
                (request.PreviewOccurrences==null || Array.BinarySearch(request.PreviewOccurrences,records)>=0));
        }
        if (!active) return;
        if (currentKind==NodeKind.Element)
        {
            if (stack.Count>0) Start();
            stack.Add(new(node));
            if (fallback)
            {
                Charge(160+2*(node.Path.NamespaceUri.Length+node.Path.LocalName.Length));
                tape.Add(new(NodeKind.Element,XName.Get(node.Path.LocalName,node.Path.NamespaceUri),null));
            }
        }
        else if (currentKind==NodeKind.Attribute)
        {
            var name=XName.Get(node.Path.LocalName,node.Path.NamespaceUri);
            if (fallback) Charge(96+2*(node.Path.LocalName.Length+node.Path.NamespaceUri.Length));
            if (fallback || interesting.Contains(name)) attribute=new();
        }
        else if (currentKind!=NodeKind.Namespace) Start();
    }
    private void Start()
    {
        var frame=stack[^1];
        if (frame.Started) return;
        frame.Started=true;
        for (int i=0;i<selectors.Length;i++)
        {
            var selector=selectors[i];
            if (selector.Fallback) continue;
            var steps=selector.Steps;
            bool attr=steps.Length>0 && steps[^1].Attribute;
            int elements=steps.Length-(attr?1:0);
            if (elements!=stack.Count-1) continue;
            bool match=true;
            for (int j=0;j<elements;j++)
            {
                var step=steps[j];
                var element=stack[j+1];
                if (element.Address.Path.LocalName!=step.Name.LocalName || element.Address.Path.NamespaceUri!=step.Name.NamespaceName ||
                    (step.Filter!=null && (!element.Attributes.TryGetValue(step.Filter,out var value) || value!=step.Literal)))
                {match=false;break;}
            }
            if (!match) continue;
            if (attr)
            {
                if (frame.Attributes.TryGetValue(steps[^1].Name,out var value)) Add(i,value);
            }
            else frame.Captures.Add((i,new()));
        }
    }

    public void Characters(ReadOnlySpan<char> text)
    {
        if (!active) return;
        if (currentKind==NodeKind.Attribute && attribute!=null)
        {
            if (fallback) Charge(2*text.Length);
            MappingRules.Require(text.Length<=65536-attribute.Length,"MappedAttributeLimit");
            attribute.Append(text);
        }
        if (currentKind is not (NodeKind.Text or NodeKind.Whitespace or NodeKind.CData)) return;
        if (fallback)
        {
            Charge(48+2*text.Length);
            tape.Add(new(currentKind,null,text.ToString()));
        }
        for (int i=0;i<stack.Count;i++)
            foreach (var (index,buffer) in stack[i].Captures)
            {
                var field=selectors[index].Field;
                if (i!=stack.Count-1 && field.Text!=TextMode.StringValue) continue;
                MappingRules.Require(text.Length<=field.ValueLimit-buffer.Length,"MappedValueLimit");
                Retain(text.Length);
                buffer.Append(text);
            }
    }

    private void Add(int index,string value,bool charged=false)
    {
        var f=selectors[index].Field;
        MappingRules.Require(value.Length<=f.ValueLimit && values[index].Count<f.CountLimit,"MappedFieldLimit");
        Retain(16+(charged?0:value.Length));
        values[index].Add(value);
    }

    public void End(NodeAddress node)
    {
        if (!active) return;
        if (node.Path.Kind==NodeKind.Attribute && attribute!=null)
        {
            var name=XName.Get(node.Path.LocalName,node.Path.NamespaceUri);
            string value=attribute.ToString();
            if (interesting.Contains(name)) stack[^1].Attributes.Add(name,value);
            if (fallback) tape.Add(new(NodeKind.Attribute,name,value));
            attribute=null;
        }
        if (node.Path.Kind!=NodeKind.Element) return;
        Start();
        foreach (var (index,buffer) in stack[^1].Captures) Add(index,buffer.ToString(),true);
        stack.RemoveAt(stack.Count-1);
        if (fallback) {Charge(32); tape.Add(new(NodeKind.Element,null,null,true));}
        if (stack.Count!=0) return;
        XElement? record=null;
        if (fallback)
        {
            long started=Stopwatch.GetTimestamp();
            record=EvaluateSubtree();
            subtreeTicks+=Stopwatch.GetTimestamp()-started;
        }
        var fields=new FieldValues[selectors.Length];
        for (int i=0;i<fields.Length;i++)
        {
            fields[i]=selectors[i].Units!=null
                ?MappingRules.InterpretUnits(selectors[i],values[i],unitNodes[i],record)
                :MappingRules.Interpret(selectors[i].Field,values[i],selectors[i].SkipEmpty);
            foreach (var v in fields[i].Interpreted) Retain(v.Length);
            if(fields[i].UnitValues is { } proofs)
                foreach(var proof in proofs)
                    Retain(160+(proof.Component?.Length??0)+proof.Declared.Sum(s=>s.Length+8)+
                        (proof.InlineChange?.Original?.Length??0)+(proof.InlineChange?.Transformed?.Length??0));
            bool nested=parameters.TryGetValue(fields[i].FieldId,out var parameter);
            var totals=nested?parameterIssues:issues;
            foreach (var issue in parameter!=null?ProductParameterLimits.DiagnosticIssues(parameter,fields[i]):fields[i].Issues)
            {
                var key=(fields[i].FieldId,issue);
                totals[key]=totals.GetValueOrDefault(key)+1;
            }
            values[i].Clear();
            unitNodes[i]?.Clear();
        }
        if (request.Plan!.Fields.Length != fields.Length || request.Plan.Fields.Any(ProductParameterLimits.IsCollection))
        {
            int offset=0;
            fields=request.Plan.Fields.Select(f=>
            {
                if (f.Parameters is not { } parameters) return fields[offset++];
                var collection=fields.AsSpan(offset,parameters.Length).ToArray();
                offset+=parameters.Length;
                return new FieldValues(f.FieldId,[],[],[]) { Parameters=collection };
            }).ToArray();
        }
        emit(new(node.Occurrence,fields));
        emitted++;
        tape.Clear();
        recordUnits=budget=0;
        active=false;
    }

    private XElement EvaluateSubtree()
    {
        // The entire event tape has passed the byte and node charges before allocating the tree.
        XElement? current=null,root=null;
        foreach (var token in tape)
        {
            if (token.Close) current=current!.Parent;
            else if (token.Kind==NodeKind.Element)
            {
                var next=new XElement(token.Name!);
                current?.Add(next);
                root??=next;
                current=next;
            }
            else if (token.Kind==NodeKind.Attribute) current!.Add(new XAttribute(token.Name!,token.Value!));
            else current!.Add(new XText(token.Value!));
        }
        var nav=root!.CreateNavigator();
        for (int i=0;i<selectors.Length;i++)
        {
            if (expressions[i]==null) continue;
            var nodes=nav.Select(expressions[i]!);
            while (nodes.MoveNext())
            {
                string value=nodes.Current!.UnderlyingObject is XElement e && selectors[i].Field.Text==TextMode.Direct ?
                    string.Concat(e.Nodes().OfType<XText>().Select(t=>t.Value)) : nodes.Current.Value;
                Add(i,value);
                if(unitNodes[i] is { } contexts) contexts.Add((XObject)nodes.Current.UnderlyingObject!);
            }
        }
        return root!;
    }

    public MappingCounts Counts => new(records,emitted,issues.Select(p=>new FieldIssue(p.Key.Item1,p.Key.Item2,p.Value)).ToArray())
    {
        ParameterIssues=parameterIssues.Count==0?null:parameterIssues.Select(p=>new FieldIssue(p.Key.Item1,p.Key.Item2,p.Value)).ToArray()
    };
}
