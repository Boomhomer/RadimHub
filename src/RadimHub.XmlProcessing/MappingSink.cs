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
        internal readonly Dictionary<XName,SourceValue> Attributes=[];
        internal readonly List<(int Index,ValueCapture Value)> Captures=[];
        internal bool Started;
    }
    private sealed class ValueCapture
    {
        internal StringBuilder? Text=new();
        internal long Length;
        internal SourceValue Finish() => new(Text?.ToString(),Length);
    }
    private sealed record Token(NodeKind Kind,XName? Name,string? Value,bool Close=false);
    private readonly List<Token> tape=[];
    private readonly List<Element> stack=[];
    private readonly MappingRequest request;
    private readonly Action<MappedRecord> emit;
    private readonly MappingRules.Selector[] selectors;
    private readonly Dictionary<XName,int> attributeLimits=[];
    private readonly XmlNamespaceManager namespaces=new(new NameTable());
    private readonly Dictionary<(Guid,string),long> issues=[];
    private readonly Dictionary<(Guid,string),long> parameterIssues=[];
    private readonly Dictionary<Guid,ProductParameter> parameters;
    private readonly bool fallback;
    private readonly List<SourceValue>[] values;
    private readonly List<XObject>?[] unitNodes;
    private readonly XPathExpression?[] expressions;
    private readonly OverflowTotals overflow=new();
    private long records,emitted;
    private long subtreeTicks;
    public double SubtreeEvaluationMs=>subtreeTicks*1000d/Stopwatch.Frequency;
    private int budget,recordUnits;
    private NodeKind currentKind;
    private ValueCapture? attribute;
    private int attributeLimit;
    private bool active;

    public MappingSink(MappingRequest request,Action<MappedRecord> emit)
    {
        MappingRules.Validate(request);
        this.request=request;
        this.emit=emit;
        selectors=MappingRules.Compile(request.Plan!);
        parameters=request.Plan!.Fields.SelectMany(f=>f.Parameters??[]).ToDictionary(p=>p.Binding.FieldId);
        foreach (var (prefix,uri) in request.Plan!.Namespaces) namespaces.AddNamespace(prefix,uri);
        foreach (var selector in selectors)
        {
            foreach (var step in selector.Steps)
            {
                if (step.AttributeFilter && step.Filter is { } filter)
                    attributeLimits[filter]=Math.Max(attributeLimits.GetValueOrDefault(filter),step.Literal?.Length??0);
                if (step.Attribute)
                    attributeLimits[step.Name]=Math.Max(attributeLimits.GetValueOrDefault(step.Name),selector.Field.ValueLimit);
            }
        }
        expressions=selectors.Select(s=>s.Fallback?XPathExpression.Compile(s.Field.Selector,namespaces):null).ToArray();
        fallback=selectors.Any(s=>s.Fallback);
        values=selectors.Select(_=>new List<SourceValue>()).ToArray();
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
            if (fallback || attributeLimits.ContainsKey(name))
            {
                attribute=new();
                attributeLimit=fallback?65536:attributeLimits.GetValueOrDefault(name);
            }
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
                    (step.Filter!=null && (!element.Attributes.TryGetValue(step.Filter,out var value) || value.Text!=step.Literal)))
                {match=false;break;}
            }
            if (!match) continue;
            if (attr)
            {
                if (frame.Attributes.TryGetValue(steps[^1].Name,out var value)) Add(i,value);
            }
            else
            {
                MappingRules.Require(values[i].Count<selector.Field.CountLimit,"MappedFieldLimit");
                frame.Captures.Add((i,new()));
            }
        }
    }

    public void Characters(ReadOnlySpan<char> text)
    {
        if (!active) return;
        if (currentKind==NodeKind.Attribute && attribute!=null)
        {
            int length=ValueLength.OfChunk(text);
            if (fallback) Charge(2*length);
            attribute.Length+=length;
            MappingRules.Require(attribute.Length<=65536,"MappedAttributeLimit");
            if (attribute.Length>attributeLimit) attribute.Text=null;
            else attribute.Text?.Append(text);
        }
        if (currentKind is not (NodeKind.Text or NodeKind.Whitespace or NodeKind.CData)) return;
        if (fallback)
        {
            Charge(48+2*text.Length);
            tape.Add(new(currentKind,null,text.ToString()));
        }
        for (int i=0;i<stack.Count;i++)
            foreach (var (index,capture) in stack[i].Captures)
            {
                var field=selectors[index].Field;
                if (i!=stack.Count-1 && field.Text!=TextMode.StringValue) continue;
                Capture(index,capture,text);
            }
    }

    private void Capture(int index,ValueCapture capture,ReadOnlySpan<char> text)
    {
        int length=ValueLength.OfChunk(text);
        capture.Length+=length;
        if (capture.Text is not { } buffer) return;
        if (capture.Length>selectors[index].Field.ValueLimit)
        {
            CheckSourceLimit(index,capture.Length,partial:true);
            recordUnits-=buffer.Length;
            capture.Text=null;
            return;
        }
        Retain(length);
        buffer.Append(text);
    }

    private void CheckSourceLimit(int index,long length,bool partial=false)
    {
        var field=selectors[index].Field;
        if (length>field.ValueLimit && field.Overflow!=OverflowPolicy.Omit)
            throw new MappedValueOverflowException(new(field.FieldId,records,values[index].Count,OverflowStage.Source,length,partial));
    }

    private void Add(int index,SourceValue value,bool charged=false)
    {
        var f=selectors[index].Field;
        MappingRules.Require(values[index].Count<f.CountLimit,"MappedFieldLimit");
        CheckSourceLimit(index,value.Length);
        if (value.Length>f.ValueLimit) value=value with {Text=null};
        Retain(16+(charged?0:value.Text?.Length??0));
        values[index].Add(value);
    }

    public void End(NodeAddress node)
    {
        if (!active) return;
        if (node.Path.Kind==NodeKind.Attribute && attribute!=null)
        {
            var name=XName.Get(node.Path.LocalName,node.Path.NamespaceUri);
            var value=attribute.Finish();
            if (attributeLimits.ContainsKey(name)) stack[^1].Attributes.Add(name,value);
            if (fallback) tape.Add(new(NodeKind.Attribute,name,value.Text));
            attribute=null;
        }
        if (node.Path.Kind!=NodeKind.Element) return;
        Start();
        foreach (var (index,capture) in stack[^1].Captures) Add(index,capture.Finish(),true);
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
            fields[i]=MappingRules.Interpret(selectors[i],values[i],unitNodes[i],record,node.Occurrence,Retain);
            overflow.Add(fields[i]);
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
                MappingRules.Require(values[i].Count<selectors[i].Field.CountLimit,"MappedFieldLimit");
                var match=(XObject)nodes.Current!.UnderlyingObject!;
                if (match is XElement element)
                {
                    var capture=new ValueCapture();
                    var parts=selectors[i].Field.Text==TextMode.Direct?element.Nodes():element.DescendantNodes();
                    foreach (var part in parts.OfType<XText>()) Capture(i,capture,part.Value);
                    Add(i,capture.Finish(),true);
                }
                else
                {
                    string value=((XAttribute)match).Value;
                    Add(i,new(value,ValueLength.Of(value)));
                }
                unitNodes[i]?.Add(match);
            }
        }
        return root!;
    }

    public MappingCounts Counts => new(records,emitted,issues.Select(p=>new FieldIssue(p.Key.Item1,p.Key.Item2,p.Value)).ToArray())
    {
        ParameterIssues=parameterIssues.Count==0?null:parameterIssues.Select(p=>new FieldIssue(p.Key.Item1,p.Key.Item2,p.Value)).ToArray(),
        Overflow=overflow.Summarize()
    };
}
